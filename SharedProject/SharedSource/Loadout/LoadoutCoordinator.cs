using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.AutoBuild;
using ImprovedBots.AutoDeconstruct;
using ImprovedBots.Common;
using ImprovedBots.Core.Loadout;
using ImprovedBots.Core.Settings;
using ImprovedBots.Loot;
using ImprovedBots.LootCorpses;
using ImprovedBots.Scheduling;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Loadout;

/// <summary>
/// Orchestrates loadout item indexing, staggered per-bot scans, reservations, missing-item backoff,
/// chat feedback, and "Gear up" player order activation.
/// </summary>
public static class LoadoutCoordinator
{
    public const string IndexTaskId = "loadout.index";
    public const string ScanTaskId = "loadout.scan";
    public const float ScanIntervalSeconds = 2f;

    public static readonly ItemReservationManager Reservations = new();
    public static readonly MissingItemBackoffTracker Backoff = new();

    private static readonly object DesiredCacheLock = new();
    private static readonly Dictionary<ushort, HashSet<ushort>> DesiredCache = new();
    private static readonly Dictionary<ushort, double> LastInventoryWakeTime = new();
    private static readonly List<string> NewPrefabsBuffer = new();
    private static readonly HashSet<Hull> EnemyHullsBuffer = new();

    private static IDisposable? _indexHandle;
    private static ScheduledTask? _indexTask;
    private static IDisposable? _scanHandle;
    private static CharacterTask? _scanTask;
    private static bool _initialized;
#if SERVER
    private static string _lastBroadcastGearUpCsv = string.Empty;
#endif

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        BotActivityHub.Register(new BotActivityRegistration
        {
            Id = "loadout.gearup",
            Category = BotActivityCategory.GearUp,
            IsActive = IsBotGearingUp,
            Cancel = OnBotDiedOrRemoved
        });
        LoadoutVanillaPatches.Apply();

        _indexTask = new ScheduledTask
        {
            Id = IndexTaskId,
            Interval = ScanIntervalSeconds,
            Scope = TaskScope.InRound | TaskScope.Authority,
            Run = _ => OnRebuildItemIndex()
        };
        _indexHandle = UpdateScheduler.Register(_indexTask);

        _scanTask = new CharacterTask
        {
            Id = ScanTaskId,
            Interval = ScanIntervalSeconds,
            Scope = TaskScope.InRound | TaskScope.Authority,
            Filter = c => FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled) && !c.Removed && !c.IsDead && (c.IsBot || IsBotGearingUp(c)) && LoadoutAssignments.Has(c),
            Run = (character, _) => EvaluateBot(character, isGearUp: false)
        };
        _scanHandle = UpdateScheduler.RegisterPerCharacter(_scanTask);

        LoadoutNetworking.GearUpRequested += TriggerGearUp;
        LoadoutNetworking.GearUpCancelRequested += CancelGearUp;
        LoadoutNetworking.AuthorityStateChanged += OnAuthorityStateChanged;
        Plugin.HookService.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

        _indexHandle?.Dispose();
        _indexHandle = null;
        _indexTask = null;
        _scanHandle?.Dispose();
        _scanHandle = null;
        _scanTask = null;

        LoadoutNetworking.GearUpRequested -= TriggerGearUp;
        LoadoutNetworking.GearUpCancelRequested -= CancelGearUp;
        LoadoutNetworking.AuthorityStateChanged -= OnAuthorityStateChanged;

        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }

        BotActivityHub.Unregister("loadout.gearup");
        LoadoutVanillaPatches.Remove();
        Reservations.Clear();
        Backoff.ResetRound();
        ClearDesiredCache();
        LoadoutHelpers.ClearCaches();
    }

    public static void TriggerGearUp(Character bot)
    {
        if (!FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled)) { return; }
        if (!UpdateScheduler.IsScopeActive(TaskScope.InRound | TaskScope.Authority)) { return; }
        if (bot == null || bot.Removed || bot.IsDead || !bot.IsBot) { return; }
        if (!LoadoutAssignments.Has(bot)) { return; }
        if (bot.AIController is not HumanAIController hai) { return; }

        Backoff.ClearBot(bot.ID);
        ItemIndex.Rebuild();
        var objective = EnsureObjective(bot, hai, isGearUp: true);
        objective.IsGearUp = true;
        EvaluateBot(bot, isGearUp: true);
        SyncGearUpActiveIfChanged();
    }

    public static List<ushort> GetActiveGearUpBotIds()
    {
        var result = new List<ushort>();
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c == null || c.Removed || c.IsDead || c.AIController is not HumanAIController hai)
            {
                continue;
            }
            var obj = FindLoadoutObjective(hai.ObjectiveManager);
            if (obj != null && obj.IsGearUp && !obj.Abandon)
            {
                result.Add(c.ID);
            }
        }
        return result;
    }

    /// <summary>
    /// True while this bot is actively fulfilling a Gear Up order (high-priority loadout fetch).
    /// On multiplayer clients, reflects the server-synced active Gear Up set.
    /// </summary>
    public static bool IsBotGearingUp(Character? bot)
    {
        if (bot == null || bot.Removed || bot.IsDead) { return false; }
#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return LoadoutNetworking.IsClientBotGearingUp(bot.ID);
        }
#endif
        if (bot.AIController is not HumanAIController hai) { return false; }

        var obj = FindLoadoutObjective(hai.ObjectiveManager);
        return obj != null && obj.IsGearUp && !obj.Abandon;
    }

    /// <summary>
    /// Cancels an in-progress Gear Up order so the bot returns to normal duties.
    /// </summary>
    public static void CancelGearUp(Character? bot)
    {
        if (bot == null || bot.Removed) { return; }
        if (!UpdateScheduler.IsInRoundAuthority(allowPaused: true)) { return; }
        if (bot.AIController is not HumanAIController hai) { return; }

        var obj = hai.ObjectiveManager.Objectives.OfType<LoadoutObjective>().FirstOrDefault();
        if (obj == null || !obj.IsGearUp) { return; }

        obj.ClearTask();
        obj.IsGearUp = false;
        Reservations.ReleaseAllForBot(bot.ID);
        SyncGearUpActiveIfChanged();
    }

    public static void EvaluateBot(Character bot, bool isGearUp)
    {
        if (!FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled)) { return; }
        if (bot == null || bot.Removed || bot.AIController is not HumanAIController hai) { return; }

        var existingObj = FindLoadoutObjective(hai.ObjectiveManager);
        bool effectiveGearUp = isGearUp || (existingObj?.IsGearUp == true);

        if (!effectiveGearUp && BotActivityHub.HasAny(bot, BotActivityCategory.OutsideMission))
        {
            return;
        }

        if (LoadoutHelpers.ShouldSkipBot(bot, effectiveGearUp, out var allowedSubs))
        {
            bool shouldClear = !bot.IsBot || bot.IsPlayer || bot.Submarine == null || !allowedSubs.Contains(bot.Submarine);
#if CLIENT
            shouldClear |= Character.Controlled == bot;
#endif
            if (shouldClear)
            {
                existingObj?.ClearTask();
                if (existingObj != null) { existingObj.IsGearUp = false; }
                Reservations.ReleaseAllForBot(bot.ID);
            }
            return;
        }

        var effective = LoadoutAssignments.ResolveFor(bot);
        if (effective.IsEmpty)
        {
            if (existingObj != null)
            {
                existingObj.ClearTask();
                existingObj.IsGearUp = false;
                existingObj.Abandon = true;
            }
            return;
        }

        if (ItemIndex.Version == 0)
        {
            ItemIndex.Rebuild();
        }

        double now = Timing.TotalTimeUnpaused;
        Reservations.PruneExpired(now);
        HullSafetyHelpers.CollectEnemyHulls(bot, EnemyHullsBuffer);

        var ownedSnapshots = LoadoutHelpers.BuildInventorySnapshots(bot);

        var plan = LoadoutPlanner.Plan(
            effective,
            ownedSnapshots,
            prefabId => GatherCandidates(bot, prefabId, allowedSubs, EnemyHullsBuffer, now),
            prefabId => Backoff.IsInBackoff(bot.ID, prefabId, now));

        lock (DesiredCacheLock)
        {
            DesiredCache[bot.ID] = plan.DesiredOwnedItemIds;
        }

        for (int i = 0; i < plan.SatisfiedEntryIds.Count; i++)
        {
            Backoff.MarkSatisfied(bot.ID, plan.SatisfiedEntryIds[i]);
        }

        if (plan.NextTask != null)
        {
            float desiredPriority = effectiveGearUp
                ? AIObjectiveManager.LowestOrderPriority
                : LoadoutObjective.BackgroundPriority;
            var currentObj = hai.ObjectiveManager.CurrentObjective;
            bool canRunNow = currentObj == null ||
                             currentObj == existingObj ||
                             currentObj is AIObjectiveIdle ||
                             currentObj.Priority < desiredPriority;

            Item? targetItem = ResolveTargetItem(bot, plan.NextTask);
            if (targetItem == null)
            {
                existingObj?.ClearTask();
                if (existingObj != null && existingObj.IsGearUp)
                {
                    existingObj.IsGearUp = false;
                }
            }
            else if (!canRunNow)
            {
                Reservations.ReleaseAllForBot(bot.ID);
                var obj = EnsureObjective(bot, hai, effectiveGearUp);
                obj.SetTask(plan.NextTask, targetItem, effectiveGearUp);
                if (effectiveGearUp || existingObj == null)
                {
                    hai.ObjectiveManager.SortObjectives();
                }
            }
            else if (plan.NextTask.Kind == LoadoutNeedKind.WearableEquipOwned ||
                     Reservations.TryReserve(targetItem.ID, bot.ID, now))
            {
                var obj = EnsureObjective(bot, hai, effectiveGearUp);
                obj.SetTask(plan.NextTask, targetItem, effectiveGearUp);
                if (effectiveGearUp || existingObj == null)
                {
                    hai.ObjectiveManager.SortObjectives();
                }
            }
            else
            {
                existingObj?.ClearTask();
            }
        }
        else
        {
            if (existingObj != null)
            {
                existingObj.ClearTask();
                if (existingObj.IsGearUp)
                {
                    existingObj.IsGearUp = false;
                }
            }
        }

        if (plan.MissingEntries.Count > 0)
        {
            for (int i = 0; i < plan.MissingEntries.Count; i++)
            {
                Backoff.RecordMissing(bot.ID, plan.MissingEntries[i].PrefabId, now);
            }

            var toSpeak = Backoff.FilterAndRecordChatReport(bot.ID, plan.MissingEntries);
            if (toSpeak.Count > 0)
            {
                SendMissingChatSummary(bot, toSpeak);
            }
        }

        SyncGearUpActiveIfChanged();
    }

    public static void RecordCandidateFailure(ushort botId, ushort itemId)
    {
        Reservations.ReleaseAllForBot(botId);
        if (itemId != 0)
        {
            Backoff.RecordFailedItem(botId, itemId, Timing.TotalTimeUnpaused);
        }
    }

    public static void RecordTaskFailure(ushort botId, string prefabId, bool backoff)
    {
        Reservations.ReleaseAllForBot(botId);
        if (backoff && !string.IsNullOrWhiteSpace(prefabId))
        {
            Backoff.RecordMissing(botId, prefabId, Timing.TotalTimeUnpaused);
        }
    }

    public static void OnCharacterInfoRemoved(int charInfoKey)
    {
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c?.Info != null && LoadoutAssignments.GetCharacterKey(c.Info) == charInfoKey)
            {
                OnBotDiedOrRemoved(c);
            }
        }
    }

    public static void OnBotDiedOrRemoved(Character? bot)
    {
        if (bot == null) { return; }

        Reservations.ReleaseAllForBot(bot.ID);
        InvalidateDesiredCache(bot.ID);
        Backoff.ClearBot(bot.ID);

        if (bot.AIController is HumanAIController hai)
        {
            var obj = FindLoadoutObjective(hai.ObjectiveManager);
            if (obj != null)
            {
                obj.ClearTask();
                obj.IsGearUp = false;
            }
        }

        SyncGearUpActiveIfChanged();
    }

    public static void OnBotInventoryChanged(Character bot)
    {
        if (bot == null || bot.Removed) { return; }

        InvalidateDesiredCache(bot.ID);

        // Debounce inventory-driven wakes so rapid cleanup/hauling pickup-drop loops don't trigger
        // a full loadout evaluation on every single frame.
        double now = Timing.TotalTimeUnpaused;
        double minWakeGap = _scanTask != null ? Math.Min(0.5, _scanTask.Interval * 0.5) : 0.5;
        bool shouldWake;
        lock (DesiredCacheLock)
        {
            if (LastInventoryWakeTime.TryGetValue(bot.ID, out double last) &&
                now >= last &&
                (now - last) < minWakeGap)
            {
                shouldWake = false;
            }
            else
            {
                LastInventoryWakeTime[bot.ID] = now;
                shouldWake = true;
            }
        }

        if (shouldWake)
        {
            UpdateScheduler.Wake(ScanTaskId, bot);
        }
    }

    public static void InvalidateDesiredCache(ushort botId)
    {
        lock (DesiredCacheLock)
        {
            DesiredCache.Remove(botId);
        }
    }

    public static void ClearDesiredCache()
    {
        lock (DesiredCacheLock)
        {
            DesiredCache.Clear();
            LastInventoryWakeTime.Clear();
        }
    }

    public static bool IsItemProtectedByLoadout(Character bot, Item item)
    {
        if (bot?.Info == null || item == null || item.Removed) { return false; }

        lock (DesiredCacheLock)
        {
            if (DesiredCache.TryGetValue(bot.ID, out var cached))
            {
                return cached.Contains(item.ID);
            }
        }

        var effective = LoadoutAssignments.ResolveFor(bot);
        HashSet<ushort> desiredIds;
        if (effective.IsEmpty)
        {
            desiredIds = new HashSet<ushort>();
        }
        else
        {
            desiredIds = LoadoutPlanner.GetDesiredOwnedItemIds(
                effective,
                LoadoutHelpers.BuildInventorySnapshots(bot));
        }

        lock (DesiredCacheLock)
        {
            DesiredCache[bot.ID] = desiredIds;
        }
        return desiredIds.Contains(item.ID);
    }

    public static bool IsWearingLoadoutDivingGear(Character bot)
    {
        if (bot?.Inventory == null || bot.Info == null) { return false; }
        var effective = LoadoutAssignments.ResolveFor(bot);
        if (effective.IsEmpty) { return false; }

        var suit = bot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes);
        if (suit != null &&
            (suit.HasTag(Tags.DivingGear) || suit.HasTag(Tags.HeavyDivingGear) || suit.HasTag(Tags.LightDivingGear)) &&
            effective.Slots.TryGetValue(LoadoutSlot.Outer, out var wantedOuter) &&
            string.Equals(suit.Prefab.Identifier.Value, wantedOuter, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var mask = bot.Inventory.GetItemInLimbSlot(InvSlotType.Head);
        if (mask != null &&
            (mask.HasTag(Tags.LightDivingGear) || mask.HasTag(Tags.DivingGear)) &&
            effective.Slots.TryGetValue(LoadoutSlot.Headgear, out var wantedHead) &&
            string.Equals(mask.Prefab.Identifier.Value, wantedHead, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static bool IsHoldingLoadoutItem(Character bot)
    {
        if (bot?.Inventory == null || bot.Info == null) { return false; }

        var right = bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand);
        if (IsHoldingUnstowableNonWeaponLoadoutItem(bot, right))
        {
            return true;
        }

        var left = bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
        return left != right && IsHoldingUnstowableNonWeaponLoadoutItem(bot, left);
    }

    private static bool IsHoldingUnstowableNonWeaponLoadoutItem(Character bot, Item? held)
    {
        if (held == null || held.Removed || held.Prefab == null) { return false; }
        if (!IsItemProtectedByLoadout(bot, held)) { return false; }
        // Vanilla HumanAIController never stores weapons in containers; letting auto-unequip run
        // allows stowing two-handed weapons into an empty Bag slot.
        if (held.HasTag(Tags.Weapon)) { return false; }

        var allowed = BotInventoryHelpers.GetPrefabAllowedSlots(held.Prefab);
        if ((allowed & InvSlotType.Any) != InvSlotType.None && bot.Inventory.IsAnySlotAvailable(held))
        {
            return false;
        }

        if ((allowed & InvSlotType.Bag) != InvSlotType.None && bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null)
        {
            return false;
        }

        return true;
    }

    private static void OnRebuildItemIndex()
    {
        bool hasLoadouts = LoadoutSettings.Enabled && LoadoutAssignments.HasAny();
        bool anyConsumerActive =
            hasLoadouts ||
            (AutoBuildSettings.Enabled && (AutoBuildRegistry.HasEntries() || AutoBuildCoordinator.HasActiveJobs())) ||
            AutoDeconstructSettings.DeconstructEmptyAmmoBoxes ||
            AutoDeconstructSettings.DeconstructDeliveryCrates;

        if (!anyConsumerActive)
        {
            return;
        }

        double minRebuildAge = _indexTask != null ? Math.Min(1.5, _indexTask.Interval * 0.75) : 1.5;
        ItemIndex.EnsureFresh(minRebuildAge);
        if (hasLoadouts && ItemIndex.ConsumePendingNewPrefabs(NewPrefabsBuffer))
        {
            Backoff.ClearBackoffForMatches(NewPrefabsBuffer);
            UpdateScheduler.Wake(ScanTaskId);
        }
    }

    private static void OnAuthorityStateChanged(int? charInfoId)
    {
        if (!UpdateScheduler.IsScopeActive(TaskScope.Authority)) { return; }

        LoadoutHelpers.ClearCaches();

        if (charInfoId.HasValue)
        {
            var bot = Character.CharacterList.FirstOrDefault(c => c?.Info != null && LoadoutAssignments.GetCharacterKey(c.Info) == charInfoId.Value);
            if (bot != null)
            {
                Backoff.ClearBot(bot.ID);
                InvalidateDesiredCache(bot.ID);
                if (!LoadoutAssignments.Has(bot) && bot.AIController is HumanAIController hai)
                {
                    var obj = FindLoadoutObjective(hai.ObjectiveManager);
                    if (obj != null)
                    {
                        obj.ClearTask();
                        obj.IsGearUp = false;
                    }
                }
                UpdateScheduler.Wake(ScanTaskId, bot);
                return;
            }
        }

        Backoff.ClearAllBackoffs();
        ClearDesiredCache();
        UpdateScheduler.Wake(ScanTaskId);
    }

    private static void OnRoundStarted(GameSession _)
    {
        Reservations.Clear();
        Backoff.ResetRound();
        ClearDesiredCache();
        ItemIndex.Clear();
        if (LoadoutAssignments.HasAny())
        {
            UpdateScheduler.Wake(IndexTaskId);
            UpdateScheduler.Wake(ScanTaskId);
        }
    }

    private static void OnRoundEnded(GameSession _)
    {
        Reservations.Clear();
        Backoff.ResetRound();
        ClearDesiredCache();
        ItemIndex.Clear();
        LoadoutNetworking.ResetClientSession();
        SyncGearUpActiveIfChanged(forceEmpty: true);
    }

    private static void SyncGearUpActiveIfChanged(bool forceEmpty = false)
    {
#if SERVER
        if (GameMain.Server == null) { return; }
        var activeIds = forceEmpty ? new List<ushort>() : GetActiveGearUpBotIds();
        string csv = LoadoutNetworking.FormatBotIdsCsv(activeIds);
        if (!string.Equals(csv, _lastBroadcastGearUpCsv, StringComparison.Ordinal))
        {
            _lastBroadcastGearUpCsv = csv;
            LoadoutNetworking.BroadcastGearUpActive(activeIds);
        }
#endif
    }

    private static LoadoutObjective? FindLoadoutObjective(AIObjectiveManager manager)
    {
        var objectives = manager.Objectives;
        for (int i = 0; i < objectives.Count; i++)
        {
            if (objectives[i] is LoadoutObjective lo)
            {
                return lo;
            }
        }
        return null;
    }

    private static LoadoutObjective EnsureObjective(Character bot, HumanAIController hai, bool isGearUp)
    {
        var existing = FindLoadoutObjective(hai.ObjectiveManager);
        if (existing != null)
        {
            existing.Abandon = false;
            if (isGearUp) { existing.IsGearUp = true; }
            return existing;
        }

        var created = new LoadoutObjective(bot, hai.ObjectiveManager)
        {
            IsGearUp = isGearUp
        };
        hai.ObjectiveManager.AddObjective(created);
        return created;
    }

    private static List<SourceCandidate> GatherCandidates(
        Character bot,
        string prefabId,
        HashSet<Submarine> allowedSubs,
        HashSet<Hull> enemyHulls,
        double now)
    {
        var list = new List<SourceCandidate>();
        var seenItemIds = new HashSet<ushort>();

        var entries = ItemIndex.FindByPrefab(prefabId.ToIdentifier());
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var item = entry.Item;
            if (!seenItemIds.Add(item.ID)) { continue; }
            if (Backoff.IsItemIgnored(bot.ID, item.ID, now)) { continue; }
            Entity liveRoot = item.GetRootInventoryOwner() ?? item;
            Hull? liveHull = (liveRoot as Item)?.CurrentHull ?? (liveRoot as Character)?.CurrentHull ?? item.CurrentHull;
            Vector2 livePos = liveRoot.WorldPosition;
            if (liveHull != null && enemyHulls.Contains(liveHull)) { continue; }
            if (!LoadoutHelpers.IsAllowedSource(item, bot, allowedSubs)) { continue; }
            if (HullSafetyHelpers.IsHullHazardous(liveHull, bot)) { continue; }

            bool available = !Reservations.IsReservedByOther(item.ID, bot.ID, now) &&
                             !AutoBuildCoordinator.IsItemReservedByOther(item.ID, bot.ID, now);
            float distance = Vector2.Distance(bot.WorldPosition, livePos);

            list.Add(new SourceCandidate(
                ItemId: item.ID,
                PrefabId: prefabId,
                Quality: item.Quality,
                ConditionPercentage: item.ConditionPercentage,
                Distance: distance,
                IsAvailable: available));
        }

        return list;
    }

    private static Item? ResolveTargetItem(Character bot, LoadoutTaskPlan plan)
    {
        if (plan.Kind == LoadoutNeedKind.WearableEquipOwned)
        {
            return bot.Inventory?.FindAllItems(recursive: true)
                .FirstOrDefault(i => i.ID == plan.TargetSourceItemId && !i.Removed);
        }

        return Entity.FindEntityByID(plan.TargetSourceItemId) as Item;
    }

    private static void SendMissingChatSummary(Character bot, List<(string PrefabId, int MissingCount)> missing)
    {
        var parts = new List<string>(missing.Count);
        for (int i = 0; i < missing.Count; i++)
        {
            var (prefabId, count) = missing[i];
            string displayName = ItemPrefab.Prefabs.TryGet(prefabId.ToIdentifier(), out var prefab)
                ? prefab.Name.Value
                : prefabId;
            parts.Add(count > 1 ? $"{displayName} x{count}" : displayName);
        }

        string joined = string.Join(", ", parts);
        string message = Localization.GetFormatted("improvedbots.loadout.chat.missing", ("[items]", joined)).Value;
        if (string.IsNullOrWhiteSpace(message))
        {
            message = $"Couldn't find: {joined}";
        }

        bot.Speak(message, identifier: "improvedbots.loadout.missing".ToIdentifier(), minDurationBetweenSimilar: 1f);
    }
}
