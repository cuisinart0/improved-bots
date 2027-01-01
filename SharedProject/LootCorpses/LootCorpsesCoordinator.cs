using System.Globalization;
using ImprovedBots.Common;
using ImprovedBots.Core.Common;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.Looting;
using ImprovedBots.Loadout;
using ImprovedBots.Loot;
using ImprovedBots.Scheduling;
using Barotrauma;

namespace ImprovedBots.LootCorpses;

/// <summary>
/// Coordinates active Loot Corpses missions, corpse reservations, tracked loot item IDs,
/// command/recall dispatch, and lifecycle cleanup.
/// </summary>
public static class LootCorpsesCoordinator
{
    public static readonly EntityReservationManager Reservations = new();

    private static readonly object StateLock = new();
    private static readonly Dictionary<ushort, LootCorpsesObjective> ActiveMissions = [];
    private static readonly HashSet<ushort> ActiveBotIds = [];
    private static readonly HashSet<ushort> TrackedLootItemIds = [];
    private static bool _initialized;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        BotActivityHub.Register(new BotActivityRegistration
        {
            Id = "lootcorpses",
            Category = BotActivityCategory.OutsideExcursion,
            IsActive = IsBotLooting,
            Recall = static bot => StartOrToggle(bot, issuer: null, forceCancel: true),
            Cancel = OnBotDiedOrRemoved
        });
        VanillaBotHooks.RegisterOutsideSafetySuppressor(ShouldSuppressFindSafety);
        VanillaBotHooks.RegisterCleanupProtector(IsCleanupProtected);
        VanillaBotHooks.BotObjectiveOrderSet += OnBotObjectiveOrderSet;
        VanillaBotHooks.CharacterInfoRemoved += OnCharacterInfoRemovedHook;
        VanillaBotHooks.BotDiedOrRemoved += OnBotDiedOrRemoved;
#if CLIENT
        VanillaBotHooks.ClientQuit += OnClientQuit;
#endif
        LootCorpsesNetworking.CommandRequested += OnCommandRequested;
        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

        LootCorpsesNetworking.CommandRequested -= OnCommandRequested;
        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }

        BotActivityHub.Unregister("lootcorpses");
        VanillaBotHooks.UnregisterOutsideSafetySuppressor(ShouldSuppressFindSafety);
        VanillaBotHooks.UnregisterCleanupProtector(IsCleanupProtected);
        VanillaBotHooks.BotObjectiveOrderSet -= OnBotObjectiveOrderSet;
        VanillaBotHooks.CharacterInfoRemoved -= OnCharacterInfoRemovedHook;
        VanillaBotHooks.BotDiedOrRemoved -= OnBotDiedOrRemoved;
#if CLIENT
        VanillaBotHooks.ClientQuit -= OnClientQuit;
#endif
        ClearAll();
    }

    private static bool ShouldSuppressFindSafety(Character character) =>
        LootCorpsesSettings.Enabled && IsBotLootingOutside(character);

    private static bool IsCleanupProtected(Item item, Character character) =>
        LootCorpsesSettings.Enabled && IsTrackedLootItem(item.ID);

    private static void OnBotObjectiveOrderSet(Character character, Order order)
    {
        if (LootCorpsesSettings.Enabled && IsBotLooting(character))
        {
            OnNewVanillaOrderIssued(character, order);
        }
    }

    private static void OnCharacterInfoRemovedHook(CharacterInfo characterInfo)
    {
        OnCharacterInfoRemoved(characterInfo.GetIdentifierUsingOriginalName());
    }

#if CLIENT
    private static void OnClientQuit()
    {
        LootCorpsesNetworking.ResetClientSession();
    }
#endif

    public static bool IsBotLooting(Character? bot)
    {
        if (bot == null || bot.Removed) { return false; }

#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return LootCorpsesNetworking.IsClientBotLooting(bot.ID);
        }
#endif

        lock (StateLock)
        {
            return ActiveBotIds.Contains(bot.ID);
        }
    }

    public static bool IsBotLootingOutside(Character? bot)
    {
        if (bot == null || bot.Removed) { return false; }

        lock (StateLock)
        {
            return ActiveMissions.TryGetValue(bot.ID, out var objective) && objective.IsOutsideLootingPhase;
        }
    }

    public static bool IsBotReturning(Character? bot)
    {
        if (bot == null || bot.Removed) { return false; }

#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return LootCorpsesNetworking.IsClientBotReturning(bot.ID);
        }
#endif

        lock (StateLock)
        {
            return ActiveMissions.TryGetValue(bot.ID, out var objective) && objective.IsReturningPhase;
        }
    }

    public static bool IsTrackedLootItem(ushort itemId)
    {
        lock (StateLock)
        {
            return TrackedLootItemIds.Contains(itemId);
        }
    }

    public static void RegisterTrackedLootItem(ushort itemId)
    {
        lock (StateLock)
        {
            TrackedLootItemIds.Add(itemId);
        }
    }

    public static IReadOnlyCollection<ushort> GetActiveBotIdsSnapshot()
    {
        lock (StateLock)
        {
            return [.. ActiveBotIds];
        }
    }

    public static IReadOnlyCollection<(ushort BotId, bool IsReturning)> GetActiveBotStatesSnapshot()
    {
        lock (StateLock)
        {
            if (ActiveMissions.Count == 0)
            {
                return [];
            }

            var result = new (ushort BotId, bool IsReturning)[ActiveMissions.Count];
            int idx = 0;
            foreach (var kvp in ActiveMissions)
            {
                result[idx++] = (kvp.Key, kvp.Value.IsReturningPhase);
            }
            return result;
        }
    }

    internal static void NotifyStateChanged() => BroadcastStateIfServer();

#if DEBUG
    internal static LootCorpsesObjective? GetActiveObjective(Character bot)
    {
        if (bot == null) { return null; }
        lock (StateLock)
        {
            return ActiveMissions.TryGetValue(bot.ID, out var obj) ? obj : null;
        }
    }
#endif

    private static void OnCommandRequested(Character bot, Character? issuer, bool cancel)
    {
        StartOrToggle(bot, issuer, cancel);
    }

    public static void StartOrToggle(Character bot, Character? issuer, bool forceCancel = false)
    {
        if (!UpdateScheduler.IsInRoundAuthority(allowPaused: true)) { return; }
        if (bot == null || bot.Removed || bot.IsDead || !bot.IsBot || bot.IsPlayer) { return; }
        if (bot.AIController is not HumanAIController hai) { return; }

        LootCorpsesObjective? existing;
        lock (StateLock)
        {
            ActiveMissions.TryGetValue(bot.ID, out existing);
        }

        if (existing != null)
        {
            existing.Recall();
            BroadcastStateIfServer();
            return;
        }

        if (forceCancel || !LootCorpsesSettings.Enabled) { return; }

        // If this bot is currently on another outside excursion, recall it cleanly before starting corpse looting.
        BotActivityHub.Recall(bot, BotActivityCategory.OutsideExcursion, excludeId: "lootcorpses");

        if (issuer != null && !issuer.Removed && !issuer.IsDead)
        {
            string orderMsg = Localization.GetFormatted(
                "improvedbots.lootcorpses.chat.order",
                ("[bot]", bot.Name)).Value;
            if (string.IsNullOrEmpty(orderMsg))
            {
                orderMsg = $"{bot.Name}, go loot those corpses!";
            }
            issuer.Speak(orderMsg, identifier: "improvedbots.lootcorpses.order".ToIdentifier(), minDurationBetweenSimilar: 5f);
        }

        Submarine? homeSub = BotLootAndReturnHelpers.ResolveHomeSub(bot, out var allowedSubs);
        float rangeMeters = LootCorpsesSettings.RangeMeters;
        float rangeDisplay = LootCorpsesSettings.RangeDisplayUnits;

        if (homeSub == null)
        {
            SpeakNoCorpses(bot, rangeMeters);
            return;
        }

        double now = Timing.TotalTimeUnpaused;
        Reservations.PruneExpired(now);

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(homeSub);
        var snapshots = LootCorpsesHelpers.GatherCorpseSnapshots(bot, out var corpseById);
        var eligible = new List<CorpseCandidateSnapshot>();

        for (int i = 0; i < snapshots.Count; i++)
        {
            var s = snapshots[i];
            if (CorpseTargetSelector.IsEligible(in s, bounds, rangeDisplay, bot.ID, Reservations, skippedIds: null, now))
            {
                eligible.Add(s);
            }
        }

        if (eligible.Count == 0)
        {
            SpeakNoCorpses(bot, rangeMeters);
            return;
        }

        // Pre-flight health check: if the bot is too hurt to safely swim outside and all eligible corpses are outside,
        // tell the player immediately instead of suiting up and aborting outside the airlock.
        if (bot.HealthPercentage < LootCorpsesConfig.MinHealthAbortPercent)
        {
            bool anyInsideHomeSub = false;
            for (int i = 0; i < eligible.Count; i++)
            {
                if (corpseById.TryGetValue(eligible[i].CharacterId, out var c) &&
                    c.CurrentHull != null && c.Submarine != null && allowedSubs.Contains(c.Submarine))
                {
                    anyInsideHomeSub = true;
                    break;
                }
            }

            if (!anyInsideHomeSub)
            {
                bot.Speak(
                    Localization.Get("improvedbots.lootcorpses.chat.toohurtstart", "I'm too hurt to go outside and loot!"),
                    delay: 1f,
                    identifier: "improvedbots.lootcorpses.toohurtstart".ToIdentifier(),
                    minDurationBetweenSimilar: 5f);
                return;
            }
        }

        // Pre-flight space check: if 0 empty slots, verify at least one corpse has an item matching an existing partial stack.
        var botSlots = BotLootAndReturnHelpers.BuildBotSlotSnapshots(bot, [], out _, includeHandSlots: false);
        if (!LootItemSelector.HasAnyEmptySlot(botSlots))
        {
            bool anyPartialMatch = false;
            for (int i = 0; i < eligible.Count; i++)
            {
                if (!corpseById.TryGetValue(eligible[i].CharacterId, out var corpse)) { continue; }
                var rawItems = LootCorpsesHelpers.EnumerateLootableCorpseItems(corpse, bot);
                var candidates = BotLootAndReturnHelpers.ToCandidateItems(rawItems);
                var slotsForCorpse = BotLootAndReturnHelpers.BuildBotSlotSnapshots(bot, rawItems, out _, includeHandSlots: false);
                if (LootItemSelector.CanAnyItemFit(candidates, slotsForCorpse))
                {
                    anyPartialMatch = true;
                    break;
                }
            }

            if (!anyPartialMatch)
            {
                bot.Speak(
                    Localization.Get("improvedbots.lootcorpses.chat.inventoryfullstart", "My inventory is full—can't go loot."),
                    delay: 1f,
                    identifier: "improvedbots.lootcorpses.inventoryfullstart".ToIdentifier(),
                    minDurationBetweenSimilar: 5f);
                return;
            }
        }

        bool grabbingScooter = LootCorpsesHelpers.FindScooterToGrab(bot, homeSub, allowedSubs, bounds, now) != null;
        string startMessage = grabbingScooter
            ? Localization.Get("improvedbots.lootcorpses.chat.startingscooter", "Grabbing an underwater scooter and heading out to loot nearby corpses.")
            : Localization.Get("improvedbots.lootcorpses.chat.starting", "Heading out to loot nearby corpses.");
        bot.Speak(
            startMessage,
            delay: 1f,
            identifier: "improvedbots.lootcorpses.starting".ToIdentifier(),
            minDurationBetweenSimilar: 5f);

        if (LootCoordinator.IsLooter(bot))
        {
            LootCoordinator.SetLooter(bot, issuer: null, assign: false, speak: false);
        }

        var objective = new LootCorpsesObjective(bot, issuer, homeSub, hai.ObjectiveManager);
        lock (StateLock)
        {
            ActiveMissions[bot.ID] = objective;
            ActiveBotIds.Add(bot.ID);
        }

        hai.ObjectiveManager.AddObjective(objective);
        BroadcastStateIfServer();
    }

    public static void OnNewVanillaOrderIssued(Character bot, Order order)
    {
        if (bot == null || order == null) { return; }

        // Away Team silently rewrites Follow/Hold under active outside missions; do not cancel.
        if (AwayTeam.AwayTeamOrders.IsIssuingInternalOrder)
        {
            return;
        }

        // Only cancel if a non-dismissal order is issued, or a full "dismiss all" order is issued.
        if (order.IsDismissal && order.Option != Identifier.Empty)
        {
            return;
        }

        CancelMission(bot);
    }

    public static void OnBotDiedOrRemoved(Character bot)
    {
        if (bot == null) { return; }
        CancelMission(bot);
    }

    public static void OnCharacterInfoRemoved(int charKey)
    {
        Character? matchingBot = null;
        lock (StateLock)
        {
            foreach (var obj in ActiveMissions.Values)
            {
                if (obj.character?.Info != null &&
                    LoadoutAssignments.GetCharacterKey(obj.character.Info) == charKey)
                {
                    matchingBot = obj.character;
                    break;
                }
            }
        }

        if (matchingBot != null)
        {
            CancelMission(matchingBot);
        }
    }

    public static void OnMissionFinished(Character bot, IReadOnlyCollection<ushort> missionItemIds)
    {
        bool removed = false;
        lock (StateLock)
        {
            if (bot != null)
            {
                removed = ActiveMissions.Remove(bot.ID);
                ActiveBotIds.Remove(bot.ID);
            }

            foreach (ushort id in missionItemIds)
            {
                TrackedLootItemIds.Remove(id);
            }
        }

        if (removed)
        {
            BroadcastStateIfServer();
        }
    }

    private static void CancelMission(Character bot)
    {
        LootCorpsesObjective? existing;
        lock (StateLock)
        {
            ActiveMissions.TryGetValue(bot.ID, out existing);
        }

        if (existing != null)
        {
            existing.CancelImmediately();
        }
        else
        {
            Reservations.ReleaseAllForBot(bot.ID);
        }
    }

    private static void OnRoundEnded(GameSession _)
    {
        ClearAll();
        LootCorpsesNetworking.ResetClientSession();
    }

    private static void ClearAll()
    {
        lock (StateLock)
        {
            ActiveMissions.Clear();
            ActiveBotIds.Clear();
            TrackedLootItemIds.Clear();
        }
        Reservations.Clear();
    }

    private static void SpeakNoCorpses(Character bot, float rangeMeters)
    {
        string msg = Localization.GetFormatted(
            "improvedbots.lootcorpses.chat.nocorpses",
            ("[range]", ((int)MathF.Round(rangeMeters, MidpointRounding.ToEven)).ToString(CultureInfo.InvariantCulture))).Value;
        if (string.IsNullOrEmpty(msg))
        {
            msg = string.Create(CultureInfo.InvariantCulture, $"No corpses to loot within {(int)MathF.Round(rangeMeters, MidpointRounding.ToEven)} m of the sub.");
        }
        bot.Speak(msg, delay: 1f, identifier: "improvedbots.lootcorpses.nocorpses".ToIdentifier(), minDurationBetweenSimilar: 5f);
    }

    private static void BroadcastStateIfServer()
    {
#if SERVER
        LootCorpsesNetworking.BroadcastActiveBots(GetActiveBotStatesSnapshot());
#endif
    }
}