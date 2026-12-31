using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using ImprovedBots.AutoBuild;
using ImprovedBots.AwayTeam;
using ImprovedBots.Common;
using ImprovedBots.Core.AutoRefillReactor;
using ImprovedBots.Core.Common;
using ImprovedBots.Loadout;
using ImprovedBots.Scheduling;
using Microsoft.Xna.Framework;

namespace ImprovedBots.AutoRefillReactor;

/// <summary>
/// Periodically polls powered-on reactors every 2 seconds and assigns an idle, unassigned bot
/// to refill any reactor that is out of or critically low on fuel, holding TTL-backed
/// reservations for both the reactor and the selected fuel rod.
/// </summary>
public static class AutoRefillReactorCoordinator
{
    public const string TickTaskId = "autorefillreactor.tick";

    public static readonly EntityReservationManager ReactorReservations = new(AutoRefillReactorConfig.ReservationTtlSeconds);

    private static readonly object StateLock = new();
    private static readonly Dictionary<ushort, AutoRefillReactorObjective> ObjectivesByBotId = new();
    private static readonly HashSet<Submarine> AllowedSubsBuffer = new();
    private static readonly List<ReactorRefillBotCandidate> BotCandidatesBuffer = new();
    private static readonly Dictionary<ushort, Character> CandidateBotMapBuffer = new();
    private static readonly List<FuelRodCandidate> RodCandidatesBuffer = new();
    private static readonly Dictionary<ushort, Item> CandidateRodMapBuffer = new();
    private static readonly List<ushort> PruneBotIdsBuffer = new();
    private static readonly HashSet<Identifier> ExistingReactorRodPrefabsBuffer = new();

    private static IDisposable? _tickHandle;
    private static bool _initialized;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        VanillaBotHooks.BotDiedOrRemoved += OnBotDiedOrRemoved;
        VanillaBotHooks.CharacterInfoRemoved += OnCharacterInfoRemoved;

        _tickHandle = UpdateScheduler.Register(new ScheduledTask
        {
            Id = TickTaskId,
            Interval = AutoRefillReactorConfig.ScanIntervalSeconds,
            Scope = TaskScope.InRound | TaskScope.Authority,
            Run = _ => Tick()
        });

        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

        _tickHandle?.Dispose();
        _tickHandle = null;

        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }

        ClearAll();
        VanillaBotHooks.BotDiedOrRemoved -= OnBotDiedOrRemoved;
        VanillaBotHooks.CharacterInfoRemoved -= OnCharacterInfoRemoved;
    }

    private static void OnRoundEnded(GameSession _) => ClearAll();

    public static void ClearAll()
    {
        lock (StateLock)
        {
            foreach (var obj in ObjectivesByBotId.Values)
            {
                obj.CancelAndRelease();
            }
            ObjectivesByBotId.Clear();
        }
        ReactorReservations.Clear();
    }

    public static void OnBotDiedOrRemoved(Character bot)
    {
        if (bot == null) { return; }
        CancelAndReleaseBot(bot.ID);
    }

    public static void OnCharacterInfoRemoved(CharacterInfo info)
    {
        if (info == null) { return; }
        var characters = Character.CharacterList;
        for (int i = 0; i < characters.Count; i++)
        {
            var c = characters[i];
            if (c != null && c.Info == info)
            {
                CancelAndReleaseBot(c.ID);
            }
        }
    }

    public static bool HasActiveObjective(ushort botId)
    {
        lock (StateLock)
        {
            return ObjectivesByBotId.TryGetValue(botId, out var obj) && !obj.IsCompleted && !obj.Abandon;
        }
    }

    public static bool DoesReactorNeedRefill(ReactorBase reactor)
    {
        var item = reactor?.Item;
        if (item == null || item.Removed) { return false; }

        var container = item.GetComponent<ItemContainer>();
        var inv = container?.Inventory;
        if (inv == null) { return false; }

        float totalConditionPct = 0f;
        int emptyRodCount = 0;
        int occupiedSlots = 0;

        foreach (var contained in inv.AllItems)
        {
            if (contained == null || contained.Removed) { continue; }
            occupiedSlots++;
            if (contained.Condition <= 0f)
            {
                emptyRodCount++;
            }
            else
            {
                totalConditionPct += contained.ConditionPercentage;
            }
        }

        bool hasFreeSlot = occupiedSlots < inv.Capacity;
        var state = new ReactorFuelState(
            PowerOn: reactor!.PowerOn,
            IsBroken: item.Condition <= 0f,
            TotalRemainingConditionPercent: totalConditionPct,
            HasFreeSlot: hasFreeSlot,
            EmptyRodCount: emptyRodCount);

        return AutoRefillReactorPlanner.NeedsRefill(in state);
    }

    public static bool TryAcquireFuelRodForBot(Character bot, ReactorBase reactor, out Item? reservedRod)
    {
        reservedRod = null;
        if (bot == null || bot.Removed || reactor?.Item == null) { return false; }

        double now = Timing.TotalTimeUnpaused;
        CollectExistingReactorRodPrefabs(reactor, ExistingReactorRodPrefabsBuffer);

        RodCandidatesBuffer.Clear();
        CandidateRodMapBuffer.Clear();

        // 1. Check bot's own inventory first (skipping fuel rods equipped inside a diving suit / exosuit).
        if (bot.Inventory != null)
        {
            foreach (var item in bot.Inventory.AllItems)
            {
                if (!IsUsableFuelRod(item)) { continue; }
                if (IsInsideDivingSuit(item)) { continue; }
                if (LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now)) { continue; }
                if (AutoBuildCoordinator.IsItemReservedByAnyJob(item.ID, now)) { continue; }
                if (CandidateRodMapBuffer.ContainsKey(item.ID)) { continue; }

                CandidateRodMapBuffer[item.ID] = item;
                RodCandidatesBuffer.Add(new FuelRodCandidate(
                    ItemId: item.ID,
                    MatchesExistingReactorRodPrefab: MatchesPreferredPrefab(item, ExistingReactorRodPrefabsBuffer),
                    ConditionPercentage: item.ConditionPercentage,
                    DistanceSqToBot: 0f));
            }
        }

        // 2. If bot doesn't already carry a usable rod, search indexed reactor fuel aboard allowed subs.
        if (RodCandidatesBuffer.Count == 0)
        {
            FillAllowedSubs(AllowedSubsBuffer);
            var indexedRods = ItemIndex.FindByTag(Tags.ReactorFuel);
            for (int i = 0; i < indexedRods.Count; i++)
            {
                var entry = indexedRods[i];
                if (!AllowedSubsBuffer.Contains(entry.Submarine)) { continue; }
                var item = entry.Item;
                if (!IsUsableFuelRod(item)) { continue; }
                if (entry.RootOwner is Character) { continue; }
                if (entry.Container != null &&
                    (entry.Container.GetComponent<ReactorBase>() != null ||
                     entry.Container.GetComponent<Fabricator>() != null ||
                     entry.Container.GetComponent<Deconstructor>() != null))
                {
                    continue;
                }
                if (IsHullUnsafe(entry.Hull)) { continue; }
                if (LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now)) { continue; }
                if (AutoBuildCoordinator.IsItemReservedByAnyJob(item.ID, now)) { continue; }
                if (CandidateRodMapBuffer.ContainsKey(item.ID)) { continue; }

                float distSq = Vector2.DistanceSquared(entry.WorldPosition, bot.WorldPosition);
                CandidateRodMapBuffer[item.ID] = item;
                RodCandidatesBuffer.Add(new FuelRodCandidate(
                    ItemId: item.ID,
                    MatchesExistingReactorRodPrefab: MatchesPreferredPrefab(item, ExistingReactorRodPrefabsBuffer),
                    ConditionPercentage: item.ConditionPercentage,
                    DistanceSqToBot: distSq));
            }
        }

        // Try reserving candidates in planner preference order until one succeeds.
        while (RodCandidatesBuffer.Count > 0)
        {
            ushort? bestId = AutoRefillReactorPlanner.SelectBestFuelRod(RodCandidatesBuffer);
            if (!bestId.HasValue) { break; }

            if (CandidateRodMapBuffer.TryGetValue(bestId.Value, out var rod) &&
                LoadoutCoordinator.Reservations.TryReserve(
                    rod.ID,
                    bot.ID,
                    now,
                    AutoRefillReactorConfig.ReservationTtlSeconds))
            {
                reservedRod = rod;
                return true;
            }

            for (int i = RodCandidatesBuffer.Count - 1; i >= 0; i--)
            {
                if (RodCandidatesBuffer[i].ItemId == bestId.Value)
                {
                    RodCandidatesBuffer.RemoveAt(i);
                    break;
                }
            }
        }

        return false;
    }

    private static void Tick()
    {
#if CLIENT
        if (!GameMain.IsSingleplayer) { return; }
#endif

        if (Level.Loaded == null || Submarine.MainSub == null)
        {
            ClearAll();
            return;
        }

        double now = Timing.TotalTimeUnpaused;
        ReactorReservations.PruneExpired(now);
        LoadoutCoordinator.Reservations.PruneExpired(now);

        if (!AutoRefillReactorSettings.Enabled)
        {
            ClearAll();
            return;
        }

        FillAllowedSubs(AllowedSubsBuffer);
        if (AllowedSubsBuffer.Count == 0) { return; }

        PruneObjectives(AllowedSubsBuffer);

        ItemIndex.EnsureFresh(AutoRefillReactorConfig.ScanIntervalSeconds * 0.75);
        var reactors = ItemIndex.FindReactors();
        if (reactors.Count == 0) { return; }

        for (int i = 0; i < reactors.Count; i++)
        {
            var reactorItem = reactors[i];
            if (reactorItem == null || reactorItem.Removed) { continue; }
            if (reactorItem.Submarine == null || !AllowedSubsBuffer.Contains(reactorItem.Submarine)) { continue; }
            if (reactorItem.NonInteractable || reactorItem.NonPlayerTeamInteractable || reactorItem.IsHidden) { continue; }
            if (IsHullUnsafe(reactorItem.CurrentHull)) { continue; }

            var reactor = reactorItem.GetComponent<ReactorBase>();
            var container = reactorItem.GetComponent<ItemContainer>();
            if (reactor == null || container?.Inventory == null) { continue; }
            if (ReactorReservations.IsReserved(reactorItem.ID, now)) { continue; }
            if (IsReactorActivelyOperatedOrSelected(reactorItem)) { continue; }
            if (!DoesReactorNeedRefill(reactor)) { continue; }

            AssignBestBotToReactor(reactor, container, AllowedSubsBuffer, now);
        }
    }

    private static void AssignBestBotToReactor(
        ReactorBase reactor,
        ItemContainer container,
        HashSet<Submarine> allowedSubs,
        double now)
    {
        BotCandidatesBuffer.Clear();
        CandidateBotMapBuffer.Clear();

        var characters = Character.CharacterList;
        for (int i = 0; i < characters.Count; i++)
        {
            var c = characters[i];
            if (!IsEligibleBot(c, allowedSubs)) { continue; }
            if (c.AIController is not HumanAIController hai) { continue; }

            bool hasRod = HasUsableFuelRodInInventory(c, now);
            float currentPrio = hai.ObjectiveManager.CurrentObjective?.Priority ?? 0f;
            if (currentPrio >= AutoRefillReactorObjective.RefillPriority) { continue; }

            bool busyWithOtherMod = currentPrio >= AutoBuild.AutoBuildObjective.DefaultBasePriority;
            float distSq = Vector2.DistanceSquared(c.WorldPosition, reactor.Item.WorldPosition);

            CandidateBotMapBuffer[c.ID] = c;
            BotCandidatesBuffer.Add(new ReactorRefillBotCandidate(
                BotId: c.ID,
                HasUsableFuelRodInInventory: hasRod,
                BusyWithOtherModObjective: busyWithOtherMod,
                DistanceSqToReactor: distSq));
        }

        ushort? bestBotId = AutoRefillReactorPlanner.SelectBestBot(BotCandidatesBuffer);
        if (!bestBotId.HasValue || !CandidateBotMapBuffer.TryGetValue(bestBotId.Value, out var bot))
        {
            return;
        }

        if (bot.AIController is not HumanAIController botHai) { return; }

        if (!ReactorReservations.TryReserve(
                reactor.Item.ID,
                bot.ID,
                now,
                AutoRefillReactorConfig.ReservationTtlSeconds))
        {
            return;
        }

        if (!TryAcquireFuelRodForBot(bot, reactor, out var fuelRod) || fuelRod == null)
        {
            ReactorReservations.Release(reactor.Item.ID, bot.ID);
            return;
        }

        var objective = new AutoRefillReactorObjective(
            bot,
            botHai.ObjectiveManager,
            reactor,
            container,
            fuelRod,
            holdingReactorReservation: true,
            holdingFuelRodReservation: true);

        lock (StateLock)
        {
            ObjectivesByBotId[bot.ID] = objective;
        }

        botHai.ObjectiveManager.AddObjective(objective);
    }

    private static bool IsEligibleBot(Character? c, HashSet<Submarine> allowedSubs)
    {
        if (c == null || c.Removed || c.IsDead || !c.IsBot) { return false; }
        if (c.TeamID != CharacterTeamType.Team1 || c.IsEscorted) { return false; }
        if (c.IsUnconscious || c.BothHandsDisabled) { return false; }
        if (c.Submarine == null || !allowedSubs.Contains(c.Submarine)) { return false; }
        if (AwayTeamCoordinator.IsMember(c)) { return false; }
        if (HasActiveObjective(c.ID)) { return false; }
        return true;
    }

    private static bool HasUsableFuelRodInInventory(Character bot, double now)
    {
        if (bot.Inventory == null) { return false; }
        foreach (var item in bot.Inventory.AllItems)
        {
            if (!IsUsableFuelRod(item)) { continue; }
            if (IsInsideDivingSuit(item)) { continue; }
            if (LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now)) { continue; }
            if (AutoBuildCoordinator.IsItemReservedByAnyJob(item.ID, now)) { continue; }
            return true;
        }
        return false;
    }

    private static bool IsReactorActivelyOperatedOrSelected(Item reactorItem)
    {
        var characters = Character.CharacterList;
        for (int i = 0; i < characters.Count; i++)
        {
            var c = characters[i];
            if (c == null || c.Removed || c.IsDead) { continue; }

            if (!c.IsBot && c.SelectedItem == reactorItem)
            {
                return true;
            }

            if (c.IsBot && c.AIController is HumanAIController hai &&
                hai.ObjectiveManager.CurrentObjective is AIObjectiveOperateItem operate &&
                operate.GetTarget()?.Item == reactorItem)
            {
                return true;
            }
        }
        return false;
    }

    private static void PruneObjectives(HashSet<Submarine> allowedSubs)
    {
        lock (StateLock)
        {
            if (ObjectivesByBotId.Count == 0) { return; }
            PruneBotIdsBuffer.Clear();
            foreach (var kvp in ObjectivesByBotId)
            {
                var obj = kvp.Value;
                var bot = obj.character;
                bool invalid = obj.IsCompleted ||
                               obj.Abandon ||
                               bot == null ||
                               bot.Removed ||
                               bot.IsDead ||
                               !bot.IsBot ||
                               bot.Submarine == null ||
                               !allowedSubs.Contains(bot.Submarine) ||
                               AwayTeamCoordinator.IsMember(bot);
                if (invalid)
                {
                    if (!obj.IsCompleted && !obj.Abandon)
                    {
                        obj.CancelAndRelease();
                    }
                    PruneBotIdsBuffer.Add(kvp.Key);
                }
            }
            for (int i = 0; i < PruneBotIdsBuffer.Count; i++)
            {
                ObjectivesByBotId.Remove(PruneBotIdsBuffer[i]);
            }
        }
    }

    private static void CancelAndReleaseBot(ushort botId)
    {
        AutoRefillReactorObjective? obj = null;
        lock (StateLock)
        {
            if (ObjectivesByBotId.TryGetValue(botId, out obj))
            {
                ObjectivesByBotId.Remove(botId);
            }
        }
        obj?.CancelAndRelease();
        ReactorReservations.ReleaseAllForBot(botId);
    }

    private static void FillAllowedSubs(HashSet<Submarine> destination)
    {
        destination.Clear();
        var mainSub = Submarine.MainSub;
        if (mainSub == null) { return; }

        destination.Add(mainSub);
        foreach (var connected in mainSub.GetConnectedSubs())
        {
            if (connected != null && connected.TeamID == mainSub.TeamID && !connected.Info.IsOutpost)
            {
                destination.Add(connected);
            }
        }
    }

    private static void CollectExistingReactorRodPrefabs(ReactorBase reactor, HashSet<Identifier> destination)
    {
        destination.Clear();
        var inv = reactor.Item.GetComponent<ItemContainer>()?.Inventory;
        if (inv == null) { return; }
        foreach (var item in inv.AllItems)
        {
            if (item?.Prefab != null && !item.Prefab.Identifier.IsEmpty)
            {
                destination.Add(item.Prefab.Identifier);
            }
        }
    }

    private static bool MatchesPreferredPrefab(Item item, HashSet<Identifier> preferred) =>
        preferred.Count > 0 && item.Prefab != null && preferred.Contains(item.Prefab.Identifier);

    private static bool IsUsableFuelRod(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.ReactorFuel) &&
        item.ConditionPercentage >= AutoRefillReactorConfig.MinReplacementRodConditionPercent &&
        !item.OrderedToBeIgnored &&
        !item.NonInteractable &&
        !item.NonPlayerTeamInteractable &&
        !item.IsHidden;

    private static bool IsInsideDivingSuit(Item item)
    {
        Item? parent = item.Container;
        while (parent != null)
        {
            if (parent.HasTag(Tags.DivingGear) ||
                parent.HasTag(Tags.HeavyDivingGear) ||
                parent.HasTag(Tags.LightDivingGear) ||
                parent.GetComponent<Wearable>() != null)
            {
                return true;
            }
            parent = parent.Container;
        }
        return false;
    }

    private static bool IsHullUnsafe(Hull? hull)
    {
        if (hull == null) { return false; }
        if (hull.FireSources.Count > 0) { return true; }

        var characters = Character.CharacterList;
        for (int i = 0; i < characters.Count; i++)
        {
            var c = characters[i];
            if (c != null && !c.Removed && !c.IsDead && !c.IsUnconscious && c.CurrentHull == hull &&
                c.TeamID != CharacterTeamType.Team1 && !Character.IsOnFriendlyTeam(CharacterTeamType.Team1, c.TeamID))
            {
                return true;
            }
        }
        return false;
    }
}
