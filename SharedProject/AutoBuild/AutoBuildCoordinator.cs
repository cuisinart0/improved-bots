using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.AwayTeam;
using ImprovedBots.Common;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Core.Settings;
using ImprovedBots.Loot;
using ImprovedBots.Loadout;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Orchestrates Auto-build scanning (<c>autobuild.scan</c>, 2 s), turret threat caching
/// (<c>autobuild.threat</c>, 0.5 s), machine/item reservations, live cancellation,
/// orphaned fabricator output collection, and cross-feature coordination with Loadout.
/// </summary>
public static class AutoBuildCoordinator
{
    public const string ScanTaskId = "autobuild.scan";
    public const string ThreatTaskId = "autobuild.threat";
    public const float ScanIntervalSeconds = 2f;
    public const float ThreatIntervalSeconds = 0.5f;
    public const double PostFabricationSpawnGraceSeconds = 2.0;
    public const double UnreachableBackoffSeconds = 15.0;

    public static readonly MachineReservationManager Reservations = new();
    public static readonly QualityRetryTracker RetryTracker = new();
    public static readonly BestBotIneligibilityGraceTracker BestBotGraceTracker = new();

    private static readonly object JobsLock = new();
    private static readonly Dictionary<Guid, AutoBuildJob> ActiveJobs = new();
    private static readonly Dictionary<(ushort BotId, ushort EntityId), double> UnreachableUntil = new();
#if SERVER
    private static string _lastBroadcastActiveBotsCsv = string.Empty;
#endif
    private static readonly Dictionary<Identifier, int> EquippedCountsBuffer = new();
    private static readonly HashSet<Hull> EnemyHullsBuffer = new();
    private static readonly HashSet<Submarine> ThreatScanSubsBuffer = new();

    private sealed class ScanContext
    {
        public required HashSet<Submarine> AllowedSubs;
        public required List<Fabricator> Fabricators;
        public required List<Deconstructor> Deconstructors;
        public required Dictionary<ushort, HashSet<Inventory>> FabInventoriesByItemId;
        public required List<Character> OnSubBots;
        public required List<Character> RankingBots;
        public required Dictionary<ushort, bool> BotEligibleById;
        public required Dictionary<ushort, bool> BotBusyById;
        public required Dictionary<ushort, int> BotSelfFabBonusById;
        public required int AllyFabBonus;
        public required List<DeconstructorBotSnapshot> DeconstructorBots;
        public required Dictionary<Identifier, int> EquippedCounts;
        public required HashSet<Hull> EnemyHulls;
        public required bool ConfigEnabled;
        public required bool EnemiesAboard;
        public required double Now;
    }

    private static IDisposable? _scanHandle;
    private static ScheduledTask? _scanTask;
    private static IDisposable? _threatHandle;
    private static bool _initialized;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        BotActivityHub.Register(new BotActivityRegistration
        {
            Id = "autobuild",
            Category = BotActivityCategory.AutoBuild,
            IsActive = IsBotBuilding,
            Cancel = OnBotDiedOrRemoved
        });
        VanillaBotHooks.RegisterCleanupProtector(IsCleanupProtected);
        VanillaBotHooks.CharacterInfoRemoved += OnCharacterInfoRemovedHook;
        VanillaBotHooks.BotDiedOrRemoved += OnBotDiedOrRemoved;
#if CLIENT
        VanillaBotHooks.ClientQuit += OnClientQuit;
#endif

        _scanTask = new ScheduledTask
        {
            Id = ScanTaskId,
            Interval = ScanIntervalSeconds,
            Scope = TaskScope.InRound | TaskScope.Authority,
            Run = _ => OnScan()
        };
        _scanHandle = UpdateScheduler.Register(_scanTask);

        _threatHandle = UpdateScheduler.Register(new ScheduledTask
        {
            Id = ThreatTaskId,
            Interval = ThreatIntervalSeconds,
            Scope = TaskScope.InRound | TaskScope.Authority,
            Run = _ => OnThreatScan()
        });

        AutoBuildNetworking.AuthorityConfigChanged += OnAuthorityConfigChanged;
        AutoBuildRegistry.ConfigChanged += OnAuthorityConfigChanged;
        Plugin.HookService.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

        _scanHandle?.Dispose();
        _scanHandle = null;
        _scanTask = null;
        _threatHandle?.Dispose();
        _threatHandle = null;

        AutoBuildNetworking.AuthorityConfigChanged -= OnAuthorityConfigChanged;
        AutoBuildRegistry.ConfigChanged -= OnAuthorityConfigChanged;

        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }

        ClearAllRuntimeState();
        BotActivityHub.Unregister("autobuild");
        VanillaBotHooks.UnregisterCleanupProtector(IsCleanupProtected);
        VanillaBotHooks.CharacterInfoRemoved -= OnCharacterInfoRemovedHook;
        VanillaBotHooks.BotDiedOrRemoved -= OnBotDiedOrRemoved;
#if CLIENT
        VanillaBotHooks.ClientQuit -= OnClientQuit;
#endif
        AutoBuildHelpers.ClearCaches();
    }

    private static bool IsCleanupProtected(Item item, Character character)
    {
        if (!AutoBuildSettings.Enabled) { return false; }

        double now = Timing.TotalTimeUnpaused;
        if (IsItemReservedByOther(item.ID, character.ID, now))
        {
            return true;
        }

        return item.Container != null && IsContainerReserved(item.Container.ID, now);
    }

    private static void OnCharacterInfoRemovedHook(CharacterInfo characterInfo)
    {
        OnCharacterInfoRemoved(characterInfo.GetIdentifierUsingOriginalName());
    }

#if CLIENT
    private static void OnClientQuit()
    {
        AutoBuildNetworking.ResetClientSession();
        AutoBuildRegistry.ResetActiveConfig();
        AutoBuildRegistry.ReloadPresetsFromDisk();
    }
#endif

    public static bool IsItemReservedByOther(ushort itemId, ushort requesterBotId, double nowSeconds) =>
        Reservations.IsItemReservedByOther(itemId, requesterBotId, nowSeconds);

    public static bool IsItemReservedByAnyJob(ushort itemId, double nowSeconds) =>
        Reservations.IsItemReservedByAnyJob(itemId, nowSeconds);

    public static bool IsContainerReserved(ushort containerItemId, double nowSeconds) =>
        Reservations.IsMachineReserved(containerItemId, nowSeconds);

    /// <summary>
    /// Builds a per-scan predicate that returns <c>true</c> for spent (0% condition) items
    /// matching an active, non-suspended Auto-Build entry with a stock shortfall and an unlocked
    /// recycle recipe accepting that item. Returns <c>null</c> when no entries require protection.
    /// </summary>
    public static Func<Item, bool>? CreateSpentRecycleProtector(HashSet<Submarine> allowedSubs)
    {
        if (!AutoBuildSettings.Enabled || allowedSubs.Count == 0) { return null; }

        var config = AutoBuildRegistry.GetConfig();
        if (!config.Enabled || config.Entries.Count == 0) { return null; }

        var fabricators = AutoBuildHelpers.FindOnboardFabricators(allowedSubs);
        if (fabricators.Count == 0) { return null; }

        HashSet<Identifier>? protectedPrefabs = null;

        for (int e = 0; e < config.Entries.Count; e++)
        {
            var entry = config.Entries[e];
            if (entry.Suspended || entry.MinCount <= 0) { continue; }
            if (!ItemPrefab.Prefabs.TryGet(entry.PrefabId.ToIdentifier(), out var prefab) || prefab == null) { continue; }

            var indexed = ItemIndex.FindByPrefab(prefab.Identifier);
            int usableCount = 0;
            for (int i = 0; i < indexed.Count; i++)
            {
                if (AutoBuildHelpers.IsAllowedStorageItem(indexed[i].Item, allowedSubs, allowZeroCondition: false))
                {
                    usableCount++;
                }
            }

            if (entry.IncludeEquipped)
            {
                usableCount += AutoBuildHelpers.CountEquippedByLivingCrew(prefab.Identifier, CharacterTeamType.Team1);
            }

            if (usableCount >= entry.MinCount) { continue; }

            for (int f = 0; f < fabricators.Count; f++)
            {
                AutoBuildHelpers.CollectRecipesForFabricator(
                    prefab,
                    fabricators[f],
                    checker: null,
                    out var unlocked,
                    out _,
                    entry.RecipeHash);

                for (int r = 0; r < unlocked.Count; r++)
                {
                    var recipe = unlocked[r];
                    if (!AutoBuildHelpers.IsRecycleRecipe(recipe)) { continue; }

                    for (int reqIdx = 0; reqIdx < recipe.RequiredItems.Length; reqIdx++)
                    {
                        var req = recipe.RequiredItems[reqIdx];
                        if (req.MaxCondition >= 1f - 1e-4f || req.MinCondition > 1e-4f) { continue; }

                        bool isMultiChoice = req.ItemPrefabs.Count() > 1;
                        protectedPrefabs ??= new HashSet<Identifier>();
                        foreach (var reqPrefab in req.ItemPrefabs)
                        {
                            if (isMultiChoice && entry.IsIngredientExcluded(reqPrefab.Identifier.Value))
                            {
                                continue;
                            }
                            protectedPrefabs.Add(reqPrefab.Identifier);
                        }
                    }
                }
            }
        }

        if (protectedPrefabs == null || protectedPrefabs.Count == 0) { return null; }

        return item => item.ConditionPercentage <= 0f && protectedPrefabs.Contains(item.Prefab.Identifier);
    }

    public static void MarkEntityUnreachableForBot(ushort botId, ushort entityId, double nowSeconds)
    {
        lock (JobsLock)
        {
            UnreachableUntil[(botId, entityId)] = nowSeconds + UnreachableBackoffSeconds;
        }
    }

    public static bool IsEntityUnreachableForBot(ushort botId, ushort entityId, double nowSeconds)
    {
        lock (JobsLock)
        {
            var key = (botId, entityId);
            if (!UnreachableUntil.TryGetValue(key, out double until))
            {
                return false;
            }
            if (nowSeconds >= until)
            {
                UnreachableUntil.Remove(key);
                return false;
            }
            return true;
        }
    }

    public static bool HasActiveJobs()
    {
        lock (JobsLock)
        {
            return ActiveJobs.Count > 0;
        }
    }

#if DEBUG
    internal static void AddJobForTesting(AutoBuildJob job)
    {
        lock (JobsLock)
        {
            ActiveJobs[job.Id] = job;
        }
    }

    internal static bool AssignObjectiveForTesting(HumanAIController hai, AutoBuildJob job) =>
        AssignObjective(hai, job);
#endif

    public static AutoBuildJob? GetJob(Guid jobId)
    {
        lock (JobsLock)
        {
            return ActiveJobs.TryGetValue(jobId, out var job) ? job : null;
        }
    }

    public static AutoBuildJob? GetJobForBot(ushort botId)
    {
        lock (JobsLock)
        {
            foreach (var job in ActiveJobs.Values)
            {
                if (job.AssignedBotId == botId &&
                    job.Phase is not (AutoBuildJobPhase.Completed or AutoBuildJobPhase.Cancelled))
                {
                    return job;
                }
            }
            return null;
        }
    }

    public static List<ushort> GetActiveBotIds()
    {
        var result = new List<ushort>();
        lock (JobsLock)
        {
            foreach (var job in ActiveJobs.Values)
            {
                if (job.AssignedBotId is > 0 &&
                    job.Phase is not (AutoBuildJobPhase.Completed or AutoBuildJobPhase.Cancelled))
                {
                    result.Add(job.AssignedBotId.Value);
                }
            }
        }
        return result;
    }

    private static void SyncActiveBotsIfChanged()
    {
#if SERVER
        if (GameMain.Server == null) { return; }
        string csv = AutoBuildNetworking.FormatBotIdsCsv(GetActiveBotIds());
        if (!string.Equals(csv, _lastBroadcastActiveBotsCsv, StringComparison.Ordinal))
        {
            _lastBroadcastActiveBotsCsv = csv;
            AutoBuildNetworking.BroadcastActiveBotsCsv(csv);
        }
#endif
    }

    /// <summary>
    /// True while this bot is assigned to an in-flight Auto-build job.
    /// On multiplayer clients, reflects the server-synced active builder set.
    /// </summary>
    public static bool IsBotBuilding(Character? bot)
    {
        if (bot == null || bot.Removed || bot.IsDead) { return false; }
#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            return AutoBuildNetworking.IsClientBotBuilding(bot.ID);
        }
#endif
        return GetJobForBot(bot.ID) != null;
    }

    /// <summary>
    /// Cancels (or detaches) the Auto-build job currently assigned to <paramref name="bot"/>.
    /// Unstarted jobs are cancelled; jobs already fabricating leave the machine running for collection.
    /// </summary>
    public static void CancelJobForBot(Character? bot)
    {
        if (bot == null || bot.Removed) { return; }
        if (!UpdateScheduler.IsInRoundAuthority(allowPaused: true)) { return; }

        var job = GetJobForBot(bot.ID);
        if (job == null) { return; }

        Guid jobId = job.Id;
        DetachBotFromJob(jobId, abortIfUnstarted: true);

        if (bot.AIController is HumanAIController hai)
        {
            var obj = hai.ObjectiveManager.Objectives.OfType<AutoBuildObjective>().FirstOrDefault();
            if (obj != null && (obj.ActiveJobId == null || obj.ActiveJobId == jobId))
            {
                obj.ClearJob();
            }
        }
    }

    public static void HookFabricatorOutput(Fabricator fab, AutoBuildJob job)
    {
        if (fab == null || job == null) { return; }
        UnhookFabricatorOutput(job);

        Action<Item, Character> handler = (spawnedItem, _) =>
        {
            if (spawnedItem == null || spawnedItem.Removed) { return; }
            if (!string.Equals(spawnedItem.Prefab.Identifier.Value, job.PrefabId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            lock (JobsLock)
            {
                if (!job.ProducedItemIds.Contains(spawnedItem.ID))
                {
                    job.ProducedItemIds.Add(spawnedItem.ID);
                }
            }
            Reservations.TryReserveItem(spawnedItem.ID, job.Id, job.AssignedBotId, Timing.TotalTimeUnpaused);
            UpdateScheduler.Wake(ScanTaskId);
        };

        job.HookedFabricator = fab;
        job.OnItemFabricatedHandler = handler;
        fab.OnItemFabricated += handler;
    }

    public static void UnhookFabricatorOutput(AutoBuildJob job)
    {
        if (job == null) { return; }
        if (job.HookedFabricator != null && job.OnItemFabricatedHandler != null)
        {
            job.HookedFabricator.OnItemFabricated -= job.OnItemFabricatedHandler;
        }
        job.HookedFabricator = null;
        job.OnItemFabricatedHandler = null;
    }

    public static void CompleteJob(Guid jobId)
    {
        AutoBuildJob? job;
        lock (JobsLock)
        {
            if (!ActiveJobs.Remove(jobId, out job)) { return; }
        }

        job.Phase = AutoBuildJobPhase.Completed;
        UnhookFabricatorOutput(job);
        Reservations.ReleaseJob(jobId);
        SyncActiveBotsIfChanged();
        UpdateScheduler.Wake(ScanTaskId);
    }

    public static void CancelJob(Guid jobId, bool cancelFabricatorIfActive)
    {
        AutoBuildJob? job;
        lock (JobsLock)
        {
            if (!ActiveJobs.Remove(jobId, out job)) { return; }
        }

        job.Phase = AutoBuildJobPhase.Cancelled;
        UnhookFabricatorOutput(job);

        if (cancelFabricatorIfActive &&
            Entity.FindEntityByID(job.MachineItemId) is Item machineItem &&
            !machineItem.Removed &&
            machineItem.GetComponent<Fabricator>() is { IsActive: true } fab)
        {
            var fabRecipe = FabricatorAccess.GetFabricatedItem(fab);
            if (fabRecipe == null || fabRecipe.RecipeHash == job.RecipeHash)
            {
                FabricatorAccess.CancelFabricating(fab);
            }
        }

        if (job.AssignedBotId.HasValue &&
            Entity.FindEntityByID(job.AssignedBotId.Value) is Character bot &&
            !bot.Removed &&
            bot.AIController is HumanAIController hai)
        {
            var obj = hai.ObjectiveManager.Objectives.OfType<AutoBuildObjective>().FirstOrDefault();
            if (obj != null && obj.ActiveJobId == jobId)
            {
                obj.ClearJob();
            }
        }

        Reservations.ReleaseJob(jobId);
        SyncActiveBotsIfChanged();
    }

    public static void DetachBotFromJob(Guid jobId, bool abortIfUnstarted)
    {
        AutoBuildJob? job = GetJob(jobId);
        if (job == null) { return; }

        if (abortIfUnstarted && !job.FabricationStarted)
        {
            CancelJob(jobId, cancelFabricatorIfActive: false);
            return;
        }

        job.AssignedBotId = null;
        Reservations.RefreshJob(jobId, botId: null, Timing.TotalTimeUnpaused);
        SyncActiveBotsIfChanged();
    }

    internal static bool IsProducedOutputCarriedByLivingCharacter(AutoBuildJob job)
    {
        lock (JobsLock)
        {
            for (int i = 0; i < job.ProducedItemIds.Count; i++)
            {
                if (Entity.FindEntityByID(job.ProducedItemIds[i]) is Item item &&
                    !item.Removed &&
                    item.GetRootInventoryOwner() is Character owner &&
                    !owner.Removed &&
                    !owner.IsDead)
                {
                    return true;
                }
            }
        }
        return false;
    }

    public static void OnBotDiedOrRemoved(Character? bot)
    {
        if (bot == null) { return; }

        List<AutoBuildJob> botJobs;
        lock (JobsLock)
        {
            botJobs = ActiveJobs.Values.Where(j => j.AssignedBotId == bot.ID).ToList();
        }

        foreach (var job in botJobs)
        {
            if (job.FabricationStarted &&
                job.Phase is AutoBuildJobPhase.WaitingForFabricator or AutoBuildJobPhase.CollectingOutput or AutoBuildJobPhase.StoringOutput)
            {
                // Leave fabricator running; another on-sub bot will collect when ready.
                job.AssignedBotId = null;
                Reservations.RefreshJob(job.Id, botId: null, Timing.TotalTimeUnpaused);
            }
            else
            {
                CancelJob(job.Id, cancelFabricatorIfActive: false);
            }
        }

        if (bot.AIController is HumanAIController hai)
        {
            var obj = hai.ObjectiveManager.Objectives.OfType<AutoBuildObjective>().FirstOrDefault();
            obj?.ClearJob(resort: false);
        }
    }

    public static void OnCharacterInfoRemoved(int charInfoKey)
    {
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c?.Info != null && c.Info.GetIdentifierUsingOriginalName() == charInfoKey)
            {
                OnBotDiedOrRemoved(c);
            }
        }

        // Drop stale per-item pins so the editor shows Auto after a crew member is fired.
        ClearPreferredBotPins(charInfoKey);
    }

    private static void ClearPreferredBotPins(int charInfoKey)
    {
        // Only authority mutates the active list (server / singleplayer).
        if (!UpdateScheduler.IsScopeActive(TaskScope.Authority)) { return; }

        var config = AutoBuildRegistry.GetConfig();
        bool changed = false;
        for (int i = 0; i < config.Entries.Count; i++)
        {
            if (config.Entries[i].PreferredBotCharacterId == charInfoKey)
            {
                config.Entries[i].PreferredBotCharacterId = null;
                changed = true;
            }
        }

        if (changed)
        {
            AutoBuildNetworking.RequestUpdateConfig(config);
        }
    }

    private static void OnAuthorityConfigChanged()
    {
        RetryTracker.ClearAll();
        lock (JobsLock)
        {
            UnreachableUntil.Clear();
        }
        UpdateScheduler.Wake(ThreatTaskId);
        UpdateScheduler.Wake(ScanTaskId);
    }

    private static void OnRoundStarted(GameSession _)
    {
        ClearAllRuntimeState();
        if (AutoBuildRegistry.HasEntries())
        {
            UpdateScheduler.Wake(ThreatTaskId);
            UpdateScheduler.Wake(ScanTaskId);
        }
    }

    private static void OnRoundEnded(GameSession _)
    {
        ClearAllRuntimeState();
    }

    private static void ClearAllRuntimeState()
    {
        List<AutoBuildJob> allJobs;
        lock (JobsLock)
        {
            allJobs = ActiveJobs.Values.ToList();
            ActiveJobs.Clear();
            UnreachableUntil.Clear();
        }

        for (int i = 0; i < allJobs.Count; i++)
        {
            UnhookFabricatorOutput(allJobs[i]);
        }

        Reservations.Clear();
        RetryTracker.ClearAll();
        BestBotGraceTracker.Clear();
        AutoBuildHelpers.ClearCaches();
        AutoBuildNetworking.ResetClientSession();
#if SERVER
        if (!string.IsNullOrEmpty(_lastBroadcastActiveBotsCsv))
        {
            _lastBroadcastActiveBotsCsv = string.Empty;
            AutoBuildNetworking.BroadcastActiveBotsCsv(string.Empty);
        }
#endif
    }

    private static void OnThreatScan()
    {
        bool hasWork = AutoBuildRegistry.HasEntries() || HasActiveJobs();
        bool hasReactorRestore = AutoBuildHelpers.HasPendingReactorManualRestore;
        if (!hasWork && !hasReactorRestore) { return; }

        bool changed = false;
        if (hasWork)
        {
            SubmarineHelpers.FillAllowedSubmarines(ThreatScanSubsBuffer);
            changed = AutoBuildHelpers.RefreshTurretThreats(ThreatScanSubsBuffer);
        }

        if (!changed && !hasReactorRestore) { return; }

        // 0.5 s: restore reactor manual control once the bot reselects the panel after a craft.
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c == null || c.Removed || !c.IsBot || c.IsDead) { continue; }
            if (hasReactorRestore)
            {
                AutoBuildHelpers.TryRestoreReactorManualControl(c);
            }
            if (changed &&
                c.AIController is HumanAIController hai &&
                hai.ObjectiveManager.CurrentObjective is AutoBuildObjective)
            {
                // Turret became threatened: drop craft priority so the bot returns to the gun.
                hai.ObjectiveManager.SortObjectives();
            }
        }
    }

    public static void OnScan()
    {
        if (!UpdateScheduler.IsScopeActive(TaskScope.InRound | TaskScope.Authority)) { return; }

        bool hasEntries = AutoBuildRegistry.HasEntries();
        bool hasActiveJobs = HasActiveJobs();
        if (!hasEntries && !hasActiveJobs)
        {
            AutoBuildNetworking.PublishStatusSnapshots(Array.Empty<AutoBuildEntryStatus>());
            return;
        }

        double now = Timing.TotalTimeUnpaused;
        double minRebuildAge = _scanTask != null ? Math.Min(1.5, _scanTask.Interval * 0.75) : 1.5;
        ItemIndex.EnsureFresh(minRebuildAge);

        Reservations.PruneExpired(now);

        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();
        var config = AutoBuildRegistry.GetConfig();
        bool enemiesAboard = AutoBuildHelpers.AnyEnemiesAboard;
        bool enabled = FeatureGateRules.IsAutoBuildDispatchEnabled(AutoBuildSettings.Enabled, config.Enabled);

        ValidateActiveJobs(config, allowedSubs, enabled, enemiesAboard, now);

        if (!AutoBuildSettings.Enabled)
        {
            return;
        }

        var fabricators = AutoBuildHelpers.FindOnboardFabricators(allowedSubs);
        var deconstructors = AutoBuildHelpers.FindOnboardNormalDeconstructors(allowedSubs);

        var onSubBots = new List<Character>();
        var rankingBots = new List<Character>();
        var botEligibleById = new Dictionary<ushort, bool>();
        var botBusyById = new Dictionary<ushort, bool>();
        var botSelfFabBonusById = new Dictionary<ushort, int>();
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (!AutoBuildHelpers.IsCrewBotCandidate(c))
            {
                continue;
            }

            // Finish AutoTemp → manual handoff once the bot is back on the reactor panel.
            AutoBuildHelpers.TryRestoreReactorManualControl(c);

            rankingBots.Add(c);
            bool eligible = AutoBuildHelpers.IsSubmarineBotEligible(c, allowedSubs);
            botEligibleById[c.ID] = eligible;
            botSelfFabBonusById[c.ID] = AutoBuildHelpers.ComputeSelfFabricatedAmountBonus(c);
            if (eligible)
            {
                onSubBots.Add(c);
                botBusyById[c.ID] = IsBotBusyForAutoBuild(c, out _);
            }
        }

        int allyFabBonus = AutoBuildHelpers.ComputeTeamAllyFabricatedAmountBonus(CharacterTeamType.Team1);

        var deconBots = new List<DeconstructorBotSnapshot>(onSubBots.Count);
        for (int i = 0; i < onSubBots.Count; i++)
        {
            var bot = onSubBots[i];
            float bonus = AutoBuildHelpers.ComputeDeconstructorBonusScore(prefab: null, bot);
            float speed = 1f + bot.GetStatValue(StatTypes.DeconstructorSpeedMultiplier);
            bool busy = botBusyById[bot.ID];
            float dist = deconstructors.Count > 0
                ? Vector2.Distance(bot.WorldPosition, deconstructors[0].Item.WorldPosition)
                : 0f;
            deconBots.Add(new DeconstructorBotSnapshot(
                bot.ID,
                bot.Info?.DisplayName ?? bot.Name,
                bonus,
                speed,
                busy,
                dist));
        }

        var fabInventoriesByItemId = new Dictionary<ushort, HashSet<Inventory>>(fabricators.Count);
        for (int i = 0; i < fabricators.Count; i++)
        {
            var fab = fabricators[i];
            fabInventoriesByItemId[fab.Item.ID] = AutoBuildHelpers.BuildFabricatorInputAndLinkedInventories(fab);
        }

        bool anyIncludeEquipped = false;
        for (int i = 0; i < config.Entries.Count; i++)
        {
            if (config.Entries[i].IncludeEquipped)
            {
                anyIncludeEquipped = true;
                break;
            }
        }
        EquippedCountsBuffer.Clear();
        if (anyIncludeEquipped)
        {
            AutoBuildHelpers.BuildEquippedCountsByPrefab(CharacterTeamType.Team1, now, EquippedCountsBuffer);
        }

        AutoBuildHelpers.CollectEnemyHullsForTeam(CharacterTeamType.Team1, EnemyHullsBuffer);

        var scanCtx = new ScanContext
        {
            AllowedSubs = allowedSubs,
            Fabricators = fabricators,
            Deconstructors = deconstructors,
            FabInventoriesByItemId = fabInventoriesByItemId,
            OnSubBots = onSubBots,
            RankingBots = rankingBots,
            BotEligibleById = botEligibleById,
            BotBusyById = botBusyById,
            BotSelfFabBonusById = botSelfFabBonusById,
            AllyFabBonus = allyFabBonus,
            DeconstructorBots = deconBots,
            EquippedCounts = EquippedCountsBuffer,
            EnemyHulls = EnemyHullsBuffer,
            ConfigEnabled = config.Enabled,
            EnemiesAboard = enemiesAboard,
            Now = now
        };

        var machineSnapshots = new List<MachineSnapshot>(fabricators.Count + deconstructors.Count);
        for (int i = 0; i < fabricators.Count; i++)
        {
            var fab = fabricators[i];
            bool free = IsFabricatorFreeForTarget(fab, now);
            machineSnapshots.Add(new MachineSnapshot(fab.Item.ID, free, IsDeconstructor: false));
        }
        for (int i = 0; i < deconstructors.Count; i++)
        {
            var decon = deconstructors[i];
            bool free = !decon.IsActive &&
                        !AutoBuildHelpers.IsSelectedByPlayer(decon.Item) &&
                        !Reservations.IsMachineReserved(decon.Item.ID, now);
            machineSnapshots.Add(new MachineSnapshot(decon.Item.ID, free, IsDeconstructor: true));
        }

        List<AutoBuildJob> liveJobs;
        lock (JobsLock)
        {
            liveJobs = ActiveJobs.Values.ToList();
        }

        var activeJobSnapshots = liveJobs.Select(j => new ActiveJobSnapshot(
            j.Id,
            j.Kind,
            j.PrefabId,
            j.MachineItemId,
            j.AssignedBotId,
            j.TargetOldItemId,
            j.TargetDeconstructItemId,
            j.BatchOutputAmount,
            j.FabricationStarted,
            j.IsPostFabrication,
            j.RecipeHash,
            j.TargetDeconstructIsSpent,
            j.SourceEntryKey)).ToList();

        var entryInputs = new List<EntryEvaluationInput>(config.Entries.Count);
        for (int i = 0; i < config.Entries.Count; i++)
        {
            entryInputs.Add(BuildEntryEvaluationInput(config.Entries[i], scanCtx));
        }

        var plan = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            EnemiesAboard = enemiesAboard,
            NowSeconds = now,
            Entries = entryInputs,
            Machines = machineSnapshots,
            ActiveJobs = activeJobSnapshots,
            RetryTracker = RetryTracker
        });

        for (int i = 0; i < plan.JobIdsToCancel.Count; i++)
        {
            CancelJob(plan.JobIdsToCancel[i], cancelFabricatorIfActive: true);
        }

        if (config.Enabled && !enemiesAboard)
        {
            for (int i = 0; i < plan.Actions.Count; i++)
            {
                if (!DispatchAction(plan.Actions[i], config, now))
                {
                    var failed = plan.Actions[i];
                    string failedKey = !string.IsNullOrEmpty(failed.SourceEntryKey)
                        ? failed.SourceEntryKey
                        : AutoBuildEntry.BuildEntryKey(failed.PrefabId, failed.RecipeHash);
                    NoteDispatchFailed(plan.Statuses, failedKey);
                }
            }
        }

        AutoBuildNetworking.PublishStatusSnapshots(plan.Statuses);
        SyncActiveBotsIfChanged();
    }

    private static void ValidateActiveJobs(
        AutoBuildConfig config,
        HashSet<Submarine> allowedSubs,
        bool enabled,
        bool enemiesAboard,
        double now)
    {
        List<AutoBuildJob> jobs;
        lock (JobsLock)
        {
            jobs = ActiveJobs.Values.ToList();
        }

        for (int i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            Reservations.RefreshJob(job.Id, job.AssignedBotId, now);

            var machineItem = Entity.FindEntityByID(job.MachineItemId) as Item;
            bool machineInvalid = machineItem == null || machineItem.Removed || machineItem.Condition <= 0f ||
                                  machineItem.Submarine == null || !allowedSubs.Contains(machineItem.Submarine) ||
                                  machineItem.IsClaimedByBallastFlora;

            if (!job.FabricationStarted &&
                (!enabled || enemiesAboard || machineInvalid || AutoBuildHelpers.IsSelectedByPlayer(machineItem!)))
            {
                CancelJob(job.Id, cancelFabricatorIfActive: false);
                continue;
            }

            if (!job.FabricationStarted &&
                job.Kind != AutoBuildActionKind.DeconstructExcess &&
                !string.IsNullOrEmpty(job.SourceEntryKey))
            {
                var matchingEntry = config.Entries.FirstOrDefault(e =>
                    string.Equals(e.EntryKey, job.SourceEntryKey, StringComparison.OrdinalIgnoreCase));
                if (matchingEntry != null && matchingEntry.ExcludedIngredientIds.Count > 0)
                {
                    bool usesExcluded = false;
                    for (int r = 0; r < job.ReservedIngredientIds.Count; r++)
                    {
                        if (Entity.FindEntityByID(job.ReservedIngredientIds[r]) is Item ing &&
                            !ing.Removed &&
                            matchingEntry.IsIngredientExcluded(ing.Prefab.Identifier.Value))
                        {
                            usesExcluded = true;
                            break;
                        }
                    }

                    if (usesExcluded)
                    {
                        CancelJob(job.Id, cancelFabricatorIfActive: false);
                        continue;
                    }
                }
            }

            if (job.FabricationStarted && machineInvalid && job.Phase == AutoBuildJobPhase.WaitingForFabricator)
            {
                CancelJob(job.Id, cancelFabricatorIfActive: false);
                continue;
            }

            // Assigned bot left eligibility: wait a grace period for temporary cases before cancel/fallback.
            if (job.AssignedBotId.HasValue)
            {
                var assignedBot = Entity.FindEntityByID(job.AssignedBotId.Value) as Character;
                if (!AutoBuildHelpers.IsSubmarineBotEligible(assignedBot, allowedSubs))
                {
                    if (AutoBuildHelpers.IsPermanentlyUnavailable(assignedBot))
                    {
                        if (job.FabricationStarted)
                        {
                            job.AssignedBotId = null;
                            job.AssignedBotIneligibleSince = null;
                        }
                        else
                        {
                            CancelJob(job.Id, cancelFabricatorIfActive: false);
                            continue;
                        }
                    }
                    else if (job.FabricationStarted)
                    {
                        job.AssignedBotId = null;
                        job.AssignedBotIneligibleSince = null;
                    }
                    else
                    {
                        float grace = AutoBuildSettings.BestBotIneligibilityGraceSeconds;
                        job.AssignedBotIneligibleSince ??= now;
                        if (grace <= 0f || now - job.AssignedBotIneligibleSince.Value >= grace)
                        {
                            CancelJob(job.Id, cancelFabricatorIfActive: false);
                            continue;
                        }
                        // Keep reservations; wait for the preferred bot to recover.
                    }
                }
                else
                {
                    job.AssignedBotIneligibleSince = null;
                }
            }

            if (job.Phase == AutoBuildJobPhase.WaitingForFabricator && machineItem != null)
            {
                var fab = machineItem.GetComponent<Fabricator>();
                if (fab == null)
                {
                    CancelJob(job.Id, cancelFabricatorIfActive: false);
                    continue;
                }

                bool hasProduced;
                lock (JobsLock)
                {
                    hasProduced = job.ProducedItemIds.Count > 0;
                }

                if (hasProduced)
                {
                    job.Phase = AutoBuildJobPhase.CollectingOutput;
                }
                else if (!fab.IsActive)
                {
                    job.FabricationFinishedAt ??= now;
                    if (now - job.FabricationFinishedAt.Value >= PostFabricationSpawnGraceSeconds)
                    {
                        // Fallback scan of OutputContainer in case item spawned without OnItemFabricated.
                        foreach (var outItem in fab.OutputContainer.Inventory.AllItemsMod)
                        {
                            if (outItem != null && !outItem.Removed &&
                                string.Equals(outItem.Prefab.Identifier.Value, job.PrefabId, StringComparison.OrdinalIgnoreCase))
                            {
                                lock (JobsLock)
                                {
                                    if (!job.ProducedItemIds.Contains(outItem.ID))
                                    {
                                        job.ProducedItemIds.Add(outItem.ID);
                                    }
                                }
                                Reservations.TryReserveItem(outItem.ID, job.Id, job.AssignedBotId, now);
                            }
                        }

                        bool anyFound;
                        lock (JobsLock) { anyFound = job.ProducedItemIds.Count > 0; }
                        if (anyFound)
                        {
                            job.Phase = AutoBuildJobPhase.CollectingOutput;
                        }
                        else
                        {
                            CancelJob(job.Id, cancelFabricatorIfActive: false);
                            continue;
                        }
                    }
                }
            }

            if (job.AssignedBotId.HasValue &&
                job.Phase is AutoBuildJobPhase.WaitingForFabricator or AutoBuildJobPhase.CollectingOutput or AutoBuildJobPhase.StoringOutput &&
                Entity.FindEntityByID(job.AssignedBotId.Value) is Character activeBot &&
                activeBot.AIController is HumanAIController activeHai &&
                activeHai.ObjectiveManager.CurrentObjective is not AutoBuildObjective &&
                IsBotOccupiedByOtherTask(activeBot, out _) &&
                !IsProducedOutputCarriedByLivingCharacter(job))
            {
                // Safety net if OnDeselected did not fire or the assigned bot became busy with
                // a higher-priority task/order while waiting for or collecting fabricator output.
                DetachBotFromJob(job.Id, abortIfUnstarted: false);
                var obj = activeHai.ObjectiveManager.GetObjective<AutoBuildObjective>();
                if (obj != null && obj.ActiveJobId == job.Id)
                {
                    obj.ClearJob(resort: false);
                }
            }

            if (!enemiesAboard &&
                job.Phase is AutoBuildJobPhase.CollectingOutput or AutoBuildJobPhase.StoringOutput &&
                !job.AssignedBotId.HasValue)
            {
                TryAssignCollectorBot(job, allowedSubs, now);
            }
        }
    }

    private static void TryAssignCollectorBot(AutoBuildJob job, HashSet<Submarine> allowedSubs, double now)
    {
        Character? collector = null;
        if (job.PreferredCollectorBotId.HasValue &&
            Entity.FindEntityByID(job.PreferredCollectorBotId.Value) is Character preferred &&
            AutoBuildHelpers.IsSubmarineBotEligible(preferred, allowedSubs) &&
            !IsBotBusyForAutoBuild(preferred, out _))
        {
            collector = preferred;
        }

        if (collector == null)
        {
            var chars = Character.CharacterList;
            for (int i = 0; i < chars.Count; i++)
            {
                var c = chars[i];
                if (AutoBuildHelpers.IsSubmarineBotEligible(c, allowedSubs) &&
                    !IsBotBusyForAutoBuild(c, out _))
                {
                    collector = c;
                    break;
                }
            }
        }

        if (collector?.AIController is HumanAIController hai)
        {
            job.AssignedBotId = collector.ID;
            Reservations.RefreshJob(job.Id, collector.ID, now);
            AssignObjective(hai, job);
        }
    }

    private static EntryEvaluationInput BuildEntryEvaluationInput(
        AutoBuildEntry entry,
        ScanContext ctx)
    {
        if (!ItemPrefab.Prefabs.TryGet(entry.PrefabId.ToIdentifier(), out var prefab))
        {
            return new EntryEvaluationInput { Entry = entry };
        }

        var allowedSubs = ctx.AllowedSubs;
        var fabricators = ctx.Fabricators;
        var onSubBots = ctx.OnSubBots;
        var rankingBots = ctx.RankingBots;
        double now = ctx.Now;

        var caps = AutoBuildHelpers.GetPrefabCapabilities(prefab);
        var indexed = ItemIndex.FindByPrefab(prefab.Identifier);
        bool needsDeconSafetyCheck = entry.MaxCount.HasValue || entry.ReplaceLowerQuality;

        // Include 0% items so Max can recycle spent rods/tanks; StorageCount stays usable-only.
        var storageItems = new List<StorageItemSnapshot>(indexed.Count);
        int usableStorageCount = 0;
        bool hasUpgradeableStorageItem = false;
        for (int i = 0; i < indexed.Count; i++)
        {
            var item = indexed[i].Item;
            if (!AutoBuildHelpers.IsAllowedStorageItem(item, allowedSubs, allowZeroCondition: true)) { continue; }

            bool isReserved = Reservations.IsItemReservedByAnyJob(item.ID, now) ||
                              LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, 0, now);
            bool canSafelyDecon = !needsDeconSafetyCheck || AutoBuildHelpers.CanSafelyDeconstructItem(item);
            storageItems.Add(new StorageItemSnapshot(
                item.ID,
                item.Quality,
                item.ConditionPercentage,
                isReserved,
                canSafelyDecon));
            if (item.ConditionPercentage > 0f)
            {
                usableStorageCount++;
                if (!isReserved && canSafelyDecon && item.Quality < 3)
                {
                    hasUpgradeableStorageItem = true;
                }
            }
        }

        int equippedCount = entry.IncludeEquipped && ctx.EquippedCounts.TryGetValue(prefab.Identifier, out int eqCount)
            ? eqCount
            : 0;

        int effectiveCount = usableStorageCount + (entry.IncludeEquipped ? equippedCount : 0);
        bool needsMinBuild = caps.IsCraftable && entry.MinCount > 0 && effectiveCount < entry.MinCount;
        bool needsQualityUpgrade = entry.ReplaceLowerQuality && caps.IsCraftable && caps.SupportsQuality &&
                                   caps.CanNormalDeconstruct && hasUpgradeableStorageItem;
        bool needsIngredients = ctx.ConfigEnabled && !ctx.EnemiesAboard && (needsMinBuild || needsQualityUpgrade);

        // Collect unlocked recipes across onboard fabricators; prefer recycle when ingredients exist.
        var candidateFabIds = new List<ushort>();
        FabricationRecipe? primaryRecipe = null;
        bool recipeLocked = false;
        Character? accessChecker = null;
        var unlockedByHash = new Dictionary<uint, FabricationRecipe>();
        var fabsSupportingHash = new Dictionary<uint, List<ushort>>();

        for (int i = 0; i < fabricators.Count; i++)
        {
            var fab = fabricators[i];
            if (onSubBots.Count == 0)
            {
                AutoBuildHelpers.CollectRecipesForFabricator(prefab, fab, checker: null, out var unlocked, out bool locked, entry.RecipeHash);
                if (unlocked.Count > 0)
                {
                    candidateFabIds.Add(fab.Item.ID);
                    for (int r = 0; r < unlocked.Count; r++)
                    {
                        var recipe = unlocked[r];
                        unlockedByHash[recipe.RecipeHash] = recipe;
                        if (!fabsSupportingHash.TryGetValue(recipe.RecipeHash, out var fabIds))
                        {
                            fabIds = new List<ushort>();
                            fabsSupportingHash[recipe.RecipeHash] = fabIds;
                        }
                        if (!fabIds.Contains(fab.Item.ID))
                        {
                            fabIds.Add(fab.Item.ID);
                        }
                    }
                }
                else if (locked)
                {
                    recipeLocked = true;
                }
                continue;
            }

            bool anyUnlockedForFab = false;
            bool anyLockedForFab = false;
            for (int b = 0; b < onSubBots.Count; b++)
            {
                var bot = onSubBots[b];
                if (!fab.Item.HasAccess(bot) || IsEntityUnreachableForBot(bot.ID, fab.Item.ID, now))
                {
                    continue;
                }

                accessChecker ??= bot;
                AutoBuildHelpers.CollectRecipesForFabricator(prefab, fab, bot, out var unlocked, out bool locked, entry.RecipeHash);
                if (unlocked.Count > 0)
                {
                    anyUnlockedForFab = true;
                    for (int r = 0; r < unlocked.Count; r++)
                    {
                        var recipe = unlocked[r];
                        unlockedByHash[recipe.RecipeHash] = recipe;
                        if (!fabsSupportingHash.TryGetValue(recipe.RecipeHash, out var fabIds))
                        {
                            fabIds = new List<ushort>();
                            fabsSupportingHash[recipe.RecipeHash] = fabIds;
                        }
                        if (!fabIds.Contains(fab.Item.ID))
                        {
                            fabIds.Add(fab.Item.ID);
                        }
                    }
                }
                else if (locked)
                {
                    anyLockedForFab = true;
                }
            }

            if (anyUnlockedForFab)
            {
                candidateFabIds.Add(fab.Item.ID);
            }
            else if (anyLockedForFab)
            {
                recipeLocked = true;
            }
        }

        if (candidateFabIds.Count > 0)
        {
            recipeLocked = false;
        }

        var builderBots = new List<BuilderBotSnapshot>();
        var requirements = new List<RecipeRequirementSnapshot>();
        var ingredientPool = new List<IngredientCandidateSnapshot>();
        int batchAmount = caps.DefaultBatchAmount;
        bool preferWaitForPreferredBest = false;
        string? preferredBestBuilderName = null;
        uint selectedRecipeHash = 0;

        if (unlockedByHash.Count > 0)
        {
            Fabricator? targetFab = SelectPreferredTargetFabricator(fabricators, candidateFabIds, now);
            var unlockedList = unlockedByHash.Values.ToList();
            HashSet<Identifier>? allReqPrefabs = null;
            HashSet<ushort>? emptyClaims = null;

            if (needsIngredients)
            {
                // Union ingredient pool across all candidate recipes so recycle vs from-scratch can compete.
                allReqPrefabs = new HashSet<Identifier>();
                foreach (var recipe in unlockedByHash.Values)
                {
                    foreach (var req in recipe.RequiredItems)
                    {
                        foreach (var p in req.ItemPrefabs)
                        {
                            allReqPrefabs.Add(p.Identifier);
                        }
                    }
                }

                if (accessChecker != null)
                {
                    FillIngredientPool(
                        ingredientPool,
                        allReqPrefabs,
                        accessChecker,
                        targetFab,
                        ctx);
                }

                emptyClaims = new HashSet<ushort>();
                primaryRecipe = AutoBuildHelpers.SelectPreferredRecipe(
                    unlockedList,
                    recipe =>
                    {
                        var reqs = AutoBuildHelpers.BuildRequirementSnapshots(recipe, entry.ExcludedIngredientIds);
                        return AutoBuildPlanner.TrySelectIngredients(
                            entry.PrefabId,
                            reqs,
                            ingredientPool,
                            emptyClaims,
                            excludedItemId: null,
                            out _,
                            out _);
                    });
            }
            else
            {
                // Entry is stocked (or paused / enemies aboard): skip expensive ingredient pool scans
                // while still selecting the preferred recipe so builder rankings & UI stay accurate.
                primaryRecipe = AutoBuildHelpers.SelectPreferredRecipe(unlockedList, canSatisfyIngredients: null);
            }

            if (primaryRecipe != null)
            {
                selectedRecipeHash = primaryRecipe.RecipeHash;
                batchAmount = Math.Max(1, primaryRecipe.Amount);
                if (needsIngredients)
                {
                    requirements = AutoBuildHelpers.BuildRequirementSnapshots(primaryRecipe, entry.ExcludedIngredientIds);
                }

                if (fabsSupportingHash.TryGetValue(primaryRecipe.RecipeHash, out var supportingFabs))
                {
                    candidateFabIds = supportingFabs;
                    targetFab = SelectPreferredTargetFabricator(fabricators, candidateFabIds, now);
                }
            }

            Character? bestBuilderChar = null;
            BuilderBotSnapshot? bestBuilderSnap = null;
            BuilderBotSnapshot? absoluteBestSnap = null;
            bool absoluteBestEligible = false;

            // Per-item pin: strictly exclusive to that crew member while in the crew (never fall back to another bot).
            bool hasStrictPin = TryFindPinnedCrewMember(
                entry.PreferredBotCharacterId,
                out Character? preferredBot,
                out string? pinnedName);
            Character? restrictBuildersTo = null;
            bool pinEligible = false;
            if (hasStrictPin)
            {
                preferredBestBuilderName = pinnedName;
                pinEligible = preferredBot != null &&
                              ctx.RankingBots.Contains(preferredBot) &&
                              ctx.BotEligibleById.TryGetValue(preferredBot.ID, out bool el) && el;
                if (pinEligible)
                {
                    restrictBuildersTo = preferredBot;
                }
                else
                {
                    preferWaitForPreferredBest = true;
                }
            }

            // Rank crew candidates (including temporarily off-sub / stunned) to find the absolute best,
            // unless a strict per-item pin is currently ineligible.
            if (primaryRecipe != null && (!hasStrictPin || pinEligible))
            {
                RankBuilderCandidates(
                    ctx,
                    restrictBuildersTo,
                    primaryRecipe,
                    targetFab,
                    candidateFabIds,
                    builderBots,
                    out bestBuilderSnap,
                    out bestBuilderChar,
                    out absoluteBestSnap,
                    out absoluteBestEligible);
            }

            if (!hasStrictPin)
            {
                if (absoluteBestSnap.HasValue)
                {
                    BestBotGraceTracker.Update(
                        entry.EntryKey,
                        absoluteBestSnap.Value.BotId,
                        absoluteBestEligible,
                        now);

                    preferredBestBuilderName = absoluteBestSnap.Value.BotName;
                    if (!absoluteBestEligible &&
                        BestBotGraceTracker.ShouldWait(
                            entry.EntryKey,
                            absoluteBestSnap.Value.BotId,
                            now,
                            AutoBuildSettings.BestBotIneligibilityGraceSeconds,
                            out _))
                    {
                        preferWaitForPreferredBest = true;
                    }
                }
                else
                {
                    BestBotGraceTracker.Update(entry.EntryKey, null, absoluteBestEligible: true, now);
                }
            }

            // Refine pool + recipe with the best builder's reachability (may demote recycle → from-scratch).
            if (needsIngredients && allReqPrefabs != null && bestBuilderChar != null && bestBuilderChar != accessChecker)
            {
                ingredientPool.Clear();
                FillIngredientPool(
                    ingredientPool,
                    allReqPrefabs,
                    bestBuilderChar,
                    targetFab,
                    ctx);

                emptyClaims ??= new HashSet<ushort>();
                var refined = AutoBuildHelpers.SelectPreferredRecipe(
                    unlockedList,
                    recipe =>
                    {
                        var reqs = AutoBuildHelpers.BuildRequirementSnapshots(recipe, entry.ExcludedIngredientIds);
                        return AutoBuildPlanner.TrySelectIngredients(
                            entry.PrefabId,
                            reqs,
                            ingredientPool,
                            emptyClaims,
                            excludedItemId: null,
                            out _,
                            out _);
                    });

                if (refined != null &&
                    (primaryRecipe == null || refined.RecipeHash != primaryRecipe.RecipeHash))
                {
                    primaryRecipe = refined;
                    selectedRecipeHash = primaryRecipe.RecipeHash;
                    batchAmount = Math.Max(1, primaryRecipe.Amount);
                    requirements = AutoBuildHelpers.BuildRequirementSnapshots(primaryRecipe, entry.ExcludedIngredientIds);
                    if (fabsSupportingHash.TryGetValue(primaryRecipe.RecipeHash, out var supportingFabs2))
                    {
                        candidateFabIds = supportingFabs2;
                        targetFab = SelectPreferredTargetFabricator(fabricators, candidateFabIds, now);
                    }

                    builderBots.Clear();
                    if (!hasStrictPin || pinEligible)
                    {
                        RankBuilderCandidates(
                            ctx,
                            restrictBuildersTo,
                            primaryRecipe,
                            targetFab,
                            candidateFabIds,
                            builderBots,
                            out bestBuilderSnap,
                            out bestBuilderChar,
                            out absoluteBestSnap,
                            out absoluteBestEligible);
                    }

                    if (hasStrictPin)
                    {
                        preferredBestBuilderName = pinnedName;
                        preferWaitForPreferredBest = !pinEligible;
                    }
                    else if (absoluteBestSnap.HasValue)
                    {
                        preferredBestBuilderName = absoluteBestSnap.Value.BotName;
                        preferWaitForPreferredBest = !absoluteBestEligible &&
                            BestBotGraceTracker.ShouldWait(
                                entry.EntryKey,
                                absoluteBestSnap.Value.BotId,
                                now,
                                AutoBuildSettings.BestBotIneligibilityGraceSeconds,
                                out _);
                    }
                }
                else if (primaryRecipe != null)
                {
                    // Same recipe: trim the already-populated pool in-place instead of re-scanning ItemIndex.
                    var selectedPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var req in primaryRecipe.RequiredItems)
                    {
                        foreach (var p in req.ItemPrefabs)
                        {
                            selectedPrefabs.Add(p.Identifier.Value);
                        }
                    }

                    for (int i = ingredientPool.Count - 1; i >= 0; i--)
                    {
                        if (!selectedPrefabs.Contains(ingredientPool[i].PrefabId))
                        {
                            ingredientPool.RemoveAt(i);
                        }
                    }
                }
            }
        }

        return new EntryEvaluationInput
        {
            Entry = entry,
            IsCraftable = caps.IsCraftable,
            CanDeconstruct = caps.CanNormalDeconstruct,
            SupportsQuality = caps.SupportsQuality,
            RecipeLocked = recipeLocked,
            RecipeBatchAmount = batchAmount,
            SelectedRecipeHash = selectedRecipeHash,
            StorageCount = usableStorageCount,
            EquippedCount = equippedCount,
            StorageItems = storageItems,
            Requirements = requirements,
            CandidateFabricatorIds = candidateFabIds,
            BuilderBots = builderBots,
            DeconstructorBots = ctx.DeconstructorBots,
            IngredientPool = ingredientPool,
            PreferWaitForPreferredBest = preferWaitForPreferredBest,
            PreferredBestBuilderName = preferredBestBuilderName
        };
    }

    private static bool IsBotBusyForAutoBuild(Character bot, out bool idleTurretPreemptible)
    {
        idleTurretPreemptible = false;
        if (GetJobForBot(bot.ID) != null) { return true; }
        return IsBotOccupiedByOtherTask(bot, out idleTurretPreemptible);
    }

    private static bool IsBotOccupiedByOtherTask(Character bot, out bool idleTurretPreemptible)
    {
        idleTurretPreemptible = false;
        if (BotActivityHub.HasAny(bot, BotActivityCategory.AwayTeamMember | BotActivityCategory.ActiveLooting)) { return true; }
        if (bot.AIController is not HumanAIController hai) { return true; }

        // Busy only when a craft could not take over (orders, gear-up, repairs, leaks, fires,
        // combat, emergencies). Background loadout and an idle safe turret are preemptable,
        // matching AutoBuildObjective.GetPriority.
        var scan = AutoBuildBotActivity.Scan(hai.ObjectiveManager);
        idleTurretPreemptible = scan.IdleTurretPriority >= 0f && !scan.HardBlocker;
        return scan.IsGenuinelyBusy(hasActiveAutoBuildJob: false);
    }

    private static bool TryFindPinnedCrewMember(
        int? preferredCharacterId,
        out Character? character,
        out string? displayName)
    {
        character = null;
        displayName = null;
        if (!preferredCharacterId.HasValue) { return false; }

        int targetId = preferredCharacterId.Value;
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c != null &&
                !c.Removed &&
                c.TeamID == CharacterTeamType.Team1 &&
                c.Info != null &&
                c.Info.GetIdentifierUsingOriginalName() == targetId)
            {
                character = c;
                displayName = c.Info.DisplayName ?? c.Name;
                return true;
            }
        }

        var crewManager = GameMain.GameSession?.CrewManager;
        if (crewManager != null)
        {
            foreach (var info in crewManager.GetCharacterInfos(includeReserveBench: true))
            {
                if (info != null && info.GetIdentifierUsingOriginalName() == targetId)
                {
                    displayName = info.DisplayName ?? info.Name;
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsFabricatorFreeForTarget(Fabricator fab, double now) =>
        !fab.IsActive &&
        !Reservations.IsMachineReserved(fab.Item.ID, now) &&
        !AutoBuildHelpers.IsSelectedByPlayer(fab.Item) &&
        fab.InputContainer?.Inventory?.Locked != true;

    private static Fabricator? SelectPreferredTargetFabricator(
        List<Fabricator> fabricators,
        List<ushort> candidateFabIds,
        double now)
    {
        for (int i = 0; i < fabricators.Count; i++)
        {
            var fab = fabricators[i];
            if (!candidateFabIds.Contains(fab.Item.ID)) { continue; }
            if (IsFabricatorFreeForTarget(fab, now))
            {
                return fab;
            }
        }

        return null;
    }

    private static void RankBuilderCandidates(
        ScanContext ctx,
        Character? restrictToBot,
        FabricationRecipe recipe,
        Fabricator? targetFab,
        List<ushort> candidateFabIds,
        List<BuilderBotSnapshot> builderBots,
        out BuilderBotSnapshot? bestBuilderSnap,
        out Character? bestBuilderChar,
        out BuilderBotSnapshot? absoluteBestSnap,
        out bool absoluteBestEligible)
    {
        bestBuilderSnap = null;
        bestBuilderChar = null;
        absoluteBestSnap = null;
        absoluteBestEligible = false;

        List<Fabricator>? reachableCandidateFabs = null;
        if (candidateFabIds.Count > 0)
        {
            var freeFabs = new List<Fabricator>();
            var allCandidates = new List<Fabricator>();
            for (int f = 0; f < ctx.Fabricators.Count; f++)
            {
                var fab = ctx.Fabricators[f];
                if (!candidateFabIds.Contains(fab.Item.ID)) { continue; }
                allCandidates.Add(fab);
                if (IsFabricatorFreeForTarget(fab, ctx.Now))
                {
                    freeFabs.Add(fab);
                }
            }
            reachableCandidateFabs = freeFabs.Count > 0 ? freeFabs : allCandidates;
        }

        var rankingBots = ctx.RankingBots;
        int baseRecipeAmt = Math.Max(1, recipe.Amount);

        for (int i = 0; i < rankingBots.Count; i++)
        {
            var bot = rankingBots[i];
            if (restrictToBot != null && bot != restrictToBot) { continue; }

            bool eligible = ctx.BotEligibleById.TryGetValue(bot.ID, out bool el) && el;
            if (eligible && reachableCandidateFabs != null && reachableCandidateFabs.Count > 0)
            {
                bool canReachAny = false;
                for (int f = 0; f < reachableCandidateFabs.Count; f++)
                {
                    var fab = reachableCandidateFabs[f];
                    if (fab.Item.HasAccess(bot) && !IsEntityUnreachableForBot(bot.ID, fab.Item.ID, ctx.Now))
                    {
                        canReachAny = true;
                        break;
                    }
                }
                if (!canReachAny)
                {
                    eligible = false;
                }
            }
            var dist = AutoBuildHelpers.ComputeQualityDistribution(recipe, bot);
            int selfBonus = ctx.BotSelfFabBonusById.TryGetValue(bot.ID, out int sb) ? sb : 0;
            int outAmt = baseRecipeAmt + selfBonus + ctx.AllyFabBonus;
            float reqTime = targetFab != null
                ? FabricatorAccess.GetRequiredTime(targetFab, recipe, bot)
                : recipe.RequiredTime;
            bool busy = eligible && ctx.BotBusyById.TryGetValue(bot.ID, out bool b) && b;
            int sig = AutoBuildHelpers.ComputeBotCapabilitySignature(bot, recipe);
            float skillScore = AutoBuildHelpers.ComputeRecipeSkillScore(recipe, bot);
            var snap = new BuilderBotSnapshot(
                bot.ID,
                bot.Info?.DisplayName ?? bot.Name,
                dist,
                outAmt,
                reqTime,
                busy,
                sig,
                skillScore);

            if (!absoluteBestSnap.HasValue || QualityCalculator.CompareBuilderBots(snap, absoluteBestSnap.Value) < 0)
            {
                absoluteBestSnap = snap;
                absoluteBestEligible = eligible;
            }

            if (!eligible) { continue; }

            builderBots.Add(snap);
            if (!bestBuilderSnap.HasValue || QualityCalculator.CompareBuilderBots(snap, bestBuilderSnap.Value) < 0)
            {
                bestBuilderSnap = snap;
                bestBuilderChar = bot;
            }
        }
    }

    private static bool DispatchAction(PlannedAutoBuildAction action, AutoBuildConfig config, double now)
    {
        if (Entity.FindEntityByID(action.BotId) is not Character bot ||
            bot.AIController is not HumanAIController hai)
        {
            return false;
        }

        if (Entity.FindEntityByID(action.MachineItemId) is not Item machineItem || machineItem.Removed)
        {
            return false;
        }

        uint recipeHash = 0;
        int batchAmt = 1;
        if (action.Kind is AutoBuildActionKind.Build or AutoBuildActionKind.QualityReplace)
        {
            var fab = machineItem.GetComponent<Fabricator>();
            if (fab == null || !ItemPrefab.Prefabs.TryGet(action.PrefabId.ToIdentifier(), out var prefab))
            {
                return false;
            }
            var recipes = FabricatorAccess.GetRecipes(fab);
            FabricationRecipe? recipe = null;
            if (action.RecipeHash != 0 && recipes.TryGetValue(action.RecipeHash, out var byHash))
            {
                recipe = byHash;
            }
            else
            {
                // Fallback for unexpected zero hash.
                recipe = AutoBuildHelpers.FindRecipeForFabricator(prefab, fab, bot, out _);
            }

            if (recipe == null) { return false; }
            recipeHash = recipe.RecipeHash;
            batchAmt = AutoBuildHelpers.EstimateFabricationOutputAmount(recipe, bot);
        }

        bool targetDeconstructIsSpent = false;
        if (action.Kind == AutoBuildActionKind.DeconstructExcess &&
            action.TargetDeconstructItemId.HasValue &&
            Entity.FindEntityByID(action.TargetDeconstructItemId.Value) is Item targetDeconItem)
        {
            targetDeconstructIsSpent = targetDeconItem.ConditionPercentage <= 0f;
        }

        HashSet<string>? excludedIngredientIds = null;
        if (action.Kind is AutoBuildActionKind.Build or AutoBuildActionKind.QualityReplace &&
            !string.IsNullOrEmpty(action.SourceEntryKey))
        {
            var entry = config.Entries.FirstOrDefault(e =>
                string.Equals(e.EntryKey, action.SourceEntryKey, StringComparison.OrdinalIgnoreCase));
            if (entry != null && entry.ExcludedIngredientIds.Count > 0)
            {
                excludedIngredientIds = new HashSet<string>(entry.ExcludedIngredientIds, StringComparer.OrdinalIgnoreCase);
            }
        }

        var job = new AutoBuildJob
        {
            Kind = action.Kind,
            PrefabId = action.PrefabId,
            RecipeHash = recipeHash,
            SourceEntryKey = action.SourceEntryKey,
            MachineItemId = action.MachineItemId,
            AssignedBotId = action.BotId,
            PreferredCollectorBotId = action.BotId,
            Phase = action.Kind == AutoBuildActionKind.DeconstructExcess
                ? AutoBuildJobPhase.DeconstructingItem
                : AutoBuildJobPhase.GatheringIngredients,
            TargetOldItemId = action.TargetOldItemId,
            TargetOldItemQuality = action.TargetOldItemQuality,
            TargetDeconstructItemId = action.TargetDeconstructItemId,
            TargetDeconstructIsSpent = targetDeconstructIsSpent,
            BotCapabilitySignature = action.BotCapabilitySignature,
            BatchOutputAmount = batchAmt,
            ExcludedIngredientIds = excludedIngredientIds
        };

        job.ReservedIngredientIds.AddRange(action.IngredientItemIds);

        if (!Reservations.TryReserveMachine(action.MachineItemId, job.Id, action.BotId, now))
        {
            return false;
        }

        var itemsToReserve = new List<ushort>(action.IngredientItemIds.Count + 2);
        itemsToReserve.AddRange(action.IngredientItemIds);
        if (action.TargetOldItemId.HasValue) { itemsToReserve.Add(action.TargetOldItemId.Value); }
        if (action.TargetDeconstructItemId.HasValue) { itemsToReserve.Add(action.TargetDeconstructItemId.Value); }

        if (itemsToReserve.Count > 0 && !Reservations.TryReserveItems(itemsToReserve, job.Id, action.BotId, now))
        {
            Reservations.ReleaseJob(job.Id);
            return false;
        }

        lock (JobsLock)
        {
            ActiveJobs[job.Id] = job;
        }

        bool assigned = AssignObjective(hai, job);
        if (assigned)
        {
            SyncActiveBotsIfChanged();
        }
        return assigned;
    }

    /// <summary>
    /// Attaches the job and re-sorts. If the craft cannot become the current objective, the unstarted
    /// job is cancelled so the bot is not left permanently busy with work that will never run.
    /// </summary>
    private static bool AssignObjective(HumanAIController hai, AutoBuildJob job)
    {
        var obj = EnsureObjective(hai.Character, hai);
        obj.SetJob(job.Id);
        hai.ObjectiveManager.SortObjectives();
        if (hai.ObjectiveManager.CurrentObjective is AutoBuildObjective)
        {
            // Leave the reactor on automatic control only after AutoBuildObjective actually wins
            // SortObjectives (vanilla only does this when deselecting in-range; we walk away for crafting).
            AutoBuildHelpers.EnsureReactorAutoTempWhenLeavingForCraft(hai.Character);
            return true;
        }

        if (job.FabricationStarted ||
            job.Phase is AutoBuildJobPhase.CollectingOutput or AutoBuildJobPhase.StoringOutput)
        {
            return true;
        }

        CancelJob(job.Id, cancelFabricatorIfActive: false);
        return false;
    }

    private static void NoteDispatchFailed(List<AutoBuildEntryStatus> statuses, string entryKey)
    {
        for (int i = 0; i < statuses.Count; i++)
        {
            var status = statuses[i];
            if (status.Status is not (AutoBuildStatusCode.Building or AutoBuildStatusCode.Deconstructing))
            {
                continue;
            }
            string statusKey = AutoBuildEntry.BuildEntryKey(status.PrefabId, status.RecipeHash);
            if (!string.Equals(statusKey, entryKey, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            statuses[i] = status with { Status = AutoBuildStatusCode.WaitingForBot };
        }
    }

    private static void FillIngredientPool(
        List<IngredientCandidateSnapshot> ingredientPool,
        HashSet<Identifier> reqPrefabs,
        Character accessChecker,
        Fabricator? targetFab,
        ScanContext ctx)
    {
        var allowedSubs = ctx.AllowedSubs;
        var enemyHulls = ctx.EnemyHulls;
        double now = ctx.Now;
        HashSet<Inventory>? fabInventories = targetFab != null &&
                                             ctx.FabInventoriesByItemId.TryGetValue(targetFab.Item.ID, out var invSet)
            ? invSet
            : null;

        var seenIds = new HashSet<ushort>();
        foreach (var reqPrefabId in reqPrefabs)
        {
            string lowerPrefabId = reqPrefabId.Value.ToLowerInvariant();
            var poolEntries = ItemIndex.FindByPrefab(reqPrefabId);
            for (int pIdx = 0; pIdx < poolEntries.Count; pIdx++)
            {
                var entryItem = poolEntries[pIdx].Item;
                if (!seenIds.Add(entryItem.ID)) { continue; }
                Entity root = poolEntries[pIdx].RootOwner ?? entryItem;
                if (IsEntityUnreachableForBot(accessChecker.ID, root.ID, now))
                {
                    continue;
                }
                if (!AutoBuildHelpers.IsAllowedIngredientItem(
                        entryItem,
                        accessChecker,
                        targetFab,
                        fabInventories,
                        allowedSubs,
                        enemyHulls,
                        allowZeroCondition: true))
                {
                    continue;
                }

                bool available = !Reservations.IsItemReservedByAnyJob(entryItem.ID, now) &&
                                 !LoadoutCoordinator.Reservations.IsReservedByOther(entryItem.ID, 0, now);
                bool inFabOrLinked = fabInventories != null
                    ? entryItem.ParentInventory != null && fabInventories.Contains(entryItem.ParentInventory)
                    : AutoBuildHelpers.IsInFabricatorInputOrLinked(entryItem, targetFab);
                bool isEmpty = entryItem.OwnInventory == null || entryItem.OwnInventory.IsEmpty();
                float dist = targetFab != null
                    ? Vector2.Distance(targetFab.Item.WorldPosition, poolEntries[pIdx].WorldPosition)
                    : 0f;

                ingredientPool.Add(new IngredientCandidateSnapshot(
                    entryItem.ID,
                    lowerPrefabId,
                    entryItem.Quality,
                    entryItem.ConditionPercentage,
                    inFabOrLinked,
                    isEmpty,
                    dist,
                    available));
            }
        }
    }

    private static AutoBuildObjective EnsureObjective(Character bot, HumanAIController hai)
    {
        var existing = hai.ObjectiveManager.Objectives.OfType<AutoBuildObjective>().FirstOrDefault();
        if (existing != null) { return existing; }

        var created = new AutoBuildObjective(bot, hai.ObjectiveManager);
        hai.ObjectiveManager.AddObjective(created);
        return created;
    }
}
