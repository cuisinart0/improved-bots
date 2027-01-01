using System.Globalization;
using ImprovedBots.Common;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Common.Items;
using ImprovedBots.Core.Common;
using ImprovedBots.Core.MineResources;
using ImprovedBots.Loadout;
using ImprovedBots.Loot;
#if CLIENT
using ImprovedBots.Navigation;
#endif
using ImprovedBots.Scheduling;
using Barotrauma;

namespace ImprovedBots.MineResources;

/// <summary>
/// Coordinates active Mine Resources missions, resource reservations, tracked mined item IDs,
/// command/recall dispatch, and lifecycle cleanup.
/// </summary>
public static class MineResourcesCoordinator
{
    public static readonly EntityReservationManager Reservations = new();

    private static readonly OutsideExcursionMissionState<MineResourcesObjective> Missions = new();
    private static bool _initialized;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        BotActivityHub.Register(new BotActivityRegistration
        {
            Id = "mineresources",
            Category = BotActivityCategory.OutsideExcursion,
            IsActive = IsBotMining,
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
        MineResourcesNetworking.CommandRequested += OnCommandRequested;
        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

        MineResourcesNetworking.CommandRequested -= OnCommandRequested;
        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }

        BotActivityHub.Unregister("mineresources");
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
        MineResourcesSettings.Enabled && IsBotMiningOutside(character);

    private static bool IsCleanupProtected(Item item, Character character) =>
        MineResourcesSettings.Enabled && IsTrackedMinedItem(item.ID);

    private static void OnBotObjectiveOrderSet(Character character, Order order)
    {
        if (MineResourcesSettings.Enabled && IsBotMining(character))
        {
            OnNewVanillaOrderIssued(character, order);
        }
    }

    private static void OnCharacterInfoRemovedHook(CharacterInfo characterInfo)
    {
        OnCharacterInfoRemoved(CrewHelpers.GetCharacterKey(characterInfo));
    }

#if CLIENT
    private static void OnClientQuit()
    {
        MineResourcesNetworking.ResetClientSession();
        OutsideNavigationHelpers.ClearStaticState();
        OpenWaterNavigator.ClearStaticState();
    }
#endif

    public static bool IsBotMining(Character? bot)
    {
        if (bot == null || bot.Removed) { return false; }

#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return MineResourcesNetworking.IsClientBotMining(bot.ID);
        }
#endif

        if (Missions.ActiveBotCount == 0) { return false; }

        return Missions.IsBotActive(bot.ID);
    }

    public static bool IsBotMiningOutside(Character? bot)
    {
        if (bot == null || bot.Removed) { return false; }

#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return MineResourcesNetworking.IsClientBotOutside(bot.ID);
        }
#endif

        if (Missions.ActiveBotCount == 0) { return false; }

        return Missions.TryGetObjective(bot.ID, out var objective) && objective!.IsOutsideMiningPhase;
    }

    public static bool IsBotReturning(Character? bot)
    {
        if (bot == null || bot.Removed) { return false; }

#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return MineResourcesNetworking.IsClientBotReturning(bot.ID);
        }
#endif

        if (Missions.ActiveBotCount == 0) { return false; }

        return Missions.TryGetObjective(bot.ID, out var objective) && objective!.IsReturningPhase;
    }

    public static bool IsTrackedMinedItem(ushort itemId)
    {
#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return MineResourcesNetworking.IsClientTrackedItem(itemId);
        }
#endif
        if (Missions.TrackedItemCount == 0) { return false; }

        return Missions.IsTrackedItem(itemId);
    }

    public static void RegisterTrackedMinedItem(ushort itemId)
    {
        if (Missions.RegisterTrackedItem(itemId))
        {
            NotifyStateChanged();
        }
    }

    public static IReadOnlyCollection<ushort> GetTrackedItemIdsSnapshot() =>
        Missions.GetTrackedItemIdsSnapshot();

    public static IReadOnlyCollection<ushort> GetActiveBotIdsSnapshot()
    {
        return Missions.GetActiveBotIdsSnapshot();
    }

    public static IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> GetActiveBotStatesSnapshot()
    {
        return Missions.GetActiveBotStatesSnapshot(static obj => obj.IsReturningPhase, static obj => obj.IsOutsideMiningPhase);
    }

    internal static void NotifyStateChanged() => BroadcastStateIfServer();

#if DEBUG
    internal static MineResourcesObjective? GetActiveObjective(Character bot)
    {
        if (bot == null) { return null; }
        return Missions.TryGetObjective(bot.ID, out var obj) ? obj : null;
    }
#endif

    private static void OnCommandRequested(Character bot, Character? issuer, bool cancel)
    {
        StartOrToggle(bot, issuer, cancel);
    }

    public static void StartOrToggle(Character bot, Character? issuer, bool forceCancel = false)
    {
        if (!UpdateScheduler.IsInRoundAuthority(allowPaused: true)) { return; }
        if (!CrewHelpers.IsLivingFriendlyBot(bot)) { return; }
        if (bot.AIController is not HumanAIController hai) { return; }

        Missions.TryGetObjective(bot.ID, out MineResourcesObjective? existing);

        if (existing != null)
        {
            existing.Recall();
            BroadcastStateIfServer();
            return;
        }

        if (forceCancel || !MineResourcesSettings.Enabled) { return; }

        // If this bot is currently on another outside excursion, recall it cleanly before starting mining.
        BotActivityHub.Recall(bot, BotActivityCategory.OutsideExcursion, excludeId: "mineresources");

        if (issuer != null && !issuer.Removed && !issuer.IsDead)
        {
            string orderMsg = Localization.GetFormatted(
                "improvedbots.mineresources.chat.order",
                ("[bot]", bot.Name)).Value;
            if (string.IsNullOrEmpty(orderMsg))
            {
                orderMsg = $"{bot.Name}, go gather nearby resources!";
            }
            issuer.Speak(orderMsg, identifier: "improvedbots.mineresources.order".ToIdentifier(), minDurationBetweenSimilar: 5f);
        }

        Submarine? homeSub = BotLootAndReturnHelpers.ResolveHomeSub(bot, out var allowedSubs);
        float rangeMeters = MineResourcesSettings.RangeMeters;
        float rangeDisplay = MineResourcesSettings.RangeDisplayUnits;
        bool includePlants = MineResourcesSettings.IncludePlants;

        if (homeSub == null)
        {
            SpeakNoResources(bot, rangeMeters);
            return;
        }

        double now = Timing.TotalTimeUnpaused;
        Reservations.PruneExpired(now);
        LoadoutCoordinator.Reservations.PruneExpired(now);

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(homeSub);
        var snapshots = MineResourcesHelpers.GatherResourceSnapshots(bot, includePlants, out var itemById);

        // Check whether any resources exist in range regardless of cutter availability.
        var anyInRange = new List<ResourceCandidateSnapshot>();
        for (int i = 0; i < snapshots.Count; i++)
        {
            var s = snapshots[i];
            if (ResourceTargetSelector.IsEligible(
                    in s,
                    bounds,
                    rangeDisplay,
                    hasUsableCutter: true,
                    includePlants,
                    bot.ID,
                    Reservations,
                    skippedIds: null,
                    now))
            {
                anyInRange.Add(s);
            }
        }

        if (anyInRange.Count == 0)
        {
            SpeakNoResources(bot, rangeMeters);
            return;
        }

        // Pre-flight health check: refuse outside mining while already below the low-health safety cutoff.
        if (bot.HealthPercentage < LootCorpsesConfig.MinHealthAbortPercent)
        {
            bot.Speak(
                Localization.Get("improvedbots.mineresources.chat.toohurtstart", "I'm too hurt to go outside and gather resources!"),
                delay: 1f,
                identifier: "improvedbots.mineresources.toohurtstart".ToIdentifier(),
                minDurationBetweenSimilar: 5f);
            return;
        }

        bool hasAnyCutterInInv = PlasmaCutter.TryFindInInventory(bot, requireFueled: false, out _);
        bool hasSubOxygen = bot.CurrentHull != null &&
                            MineResourcesHelpers.FindBestOxygenTankOnSub(bot, allowedSubs, now) != null;
        bool hasCutterAvailable = PlasmaCutter.BotHasUsable(bot) ||
                                  (hasAnyCutterInInv && hasSubOxygen) ||
                                  (bot.CurrentHull != null &&
                                   MineResourcesHelpers.FindBestAvailableCutterOnSub(bot, allowedSubs, now) != null);

        var eligible = new List<ResourceCandidateSnapshot>();
        var eligibleItems = new List<Item>();
        for (int i = 0; i < anyInRange.Count; i++)
        {
            var s = anyInRange[i];
            if (s.RequiresPlasmaCutter && !hasCutterAvailable)
            {
                continue;
            }
            eligible.Add(s);
            if (itemById.TryGetValue(s.ItemId, out var item))
            {
                eligibleItems.Add(item);
            }
        }

        if (eligible.Count == 0)
        {
            bot.Speak(
                Localization.Get("improvedbots.mineresources.chat.nocutter", "I need a fueled plasma cutter to gather those ores."),
                delay: 1f,
                identifier: "improvedbots.mineresources.nocutter".ToIdentifier(),
                minDurationBetweenSimilar: 5f);
            return;
        }

        if (!MineResourcesHelpers.HasAnySpaceForItems(bot, eligibleItems))
        {
            bot.Speak(
                Localization.Get("improvedbots.mineresources.chat.inventoryfullstart", "My inventory is full, can't go gather resources."),
                delay: 1f,
                identifier: "improvedbots.mineresources.inventoryfullstart".ToIdentifier(),
                minDurationBetweenSimilar: 5f);
            return;
        }

        bool grabbingScooter = MineResourcesHelpers.FindScooterToGrabForMining(bot, homeSub, allowedSubs, now) != null;
        string startMessage = grabbingScooter
            ? Localization.Get("improvedbots.mineresources.chat.startingscooter", "Heading out to gather nearby resources, grabbing a scooter.")
            : Localization.Get("improvedbots.mineresources.chat.starting", "Heading out to gather nearby resources.");
        bot.Speak(
            startMessage,
            delay: 1f,
            identifier: "improvedbots.mineresources.starting".ToIdentifier(),
            minDurationBetweenSimilar: 5f);

        if (LootCoordinator.IsLooter(bot))
        {
            LootCoordinator.SetLooter(bot, issuer: null, assign: false, speak: false);
        }

        bool needsCutter = eligible.Exists(static e => e.RequiresPlasmaCutter);
        var objective = new MineResourcesObjective(bot, issuer, homeSub, hai.ObjectiveManager, needsCutter);
        Missions.AddMission(bot.ID, objective);

        hai.ObjectiveManager.AddObjective(objective);
        BroadcastStateIfServer();
    }

    public static void OnNewVanillaOrderIssued(Character bot, Order order)
    {
        if (bot == null || order == null) { return; }

        // Away Team silently rewrites Follow/Hold under the miner; do not cancel the mission.
        if (AwayTeam.AwayTeamOrders.IsIssuingInternalOrder)
        {
            return;
        }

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
        Character? matchingBot = Missions.FindBotByCharacterKey(charKey, static obj => obj.character);

        if (matchingBot != null)
        {
            CancelMission(matchingBot);
        }
    }

    public static void OnMissionFinished(Character bot, HashSet<ushort> missionItemIds)
    {
        bool removed = bot != null && Missions.RemoveMission(bot.ID, missionItemIds);

        if (removed)
        {
            BroadcastStateIfServer();
        }
    }

    private static void CancelMission(Character bot)
    {
        Missions.TryGetObjective(bot.ID, out MineResourcesObjective? existing);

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
        MineResourcesNetworking.ResetClientSession();
    }

    private static void ClearAll()
    {
        Missions.Clear();
        Reservations.Clear();
    }

    private static void SpeakNoResources(Character bot, float rangeMeters)
    {
        string msg = Localization.GetFormatted(
            "improvedbots.mineresources.chat.noresources",
            ("[range]", ((int)MathF.Round(rangeMeters, MidpointRounding.ToEven)).ToString(CultureInfo.InvariantCulture))).Value;
        if (string.IsNullOrEmpty(msg))
        {
            msg = string.Create(CultureInfo.InvariantCulture, $"No resources to gather within {(int)MathF.Round(rangeMeters, MidpointRounding.ToEven)} m of the sub.");
        }
        bot.Speak(msg, delay: 1f, identifier: "improvedbots.mineresources.noresources".ToIdentifier(), minDurationBetweenSimilar: 5f);
    }

    private static void BroadcastStateIfServer()
    {
#if SERVER
        MineResourcesNetworking.BroadcastActiveBots(GetActiveBotStatesSnapshot(), GetTrackedItemIdsSnapshot());
#endif
    }
}