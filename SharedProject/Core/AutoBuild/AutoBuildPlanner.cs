using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ImprovedBots.Core.AutoBuild;

public enum AutoBuildActionKind
{
    Build,
    QualityReplace,
    DeconstructExcess
}

public enum AutoBuildStatusCode
{
    Stocked,
    Building,
    Deconstructing,
    WaitingForBot,
    MissingMaterials,
    NoFabricator,
    NoDeconstructor,
    RecipeLocked,
    RetryCooldown,
    Paused,
    EnemiesAboard,
    Suspended,
    FabricatorBusy,
    DeconstructorBusy
}

public readonly record struct IngredientCandidateSnapshot(
    ushort ItemId,
    string PrefabId,
    int Quality,
    float ConditionPercentage,
    bool IsInTargetFabricatorOrLinked,
    bool IsEmptyContainer,
    float Distance,
    bool IsAvailable);

public readonly record struct RecipeRequirementSnapshot(
    IReadOnlyList<string> AcceptablePrefabIds,
    int Amount,
    float MinCondition,
    float MaxCondition,
    bool UseCondition,
    string DisplayLabel);

public readonly record struct StorageItemSnapshot(
    ushort ItemId,
    int Quality,
    float ConditionPercentage,
    bool IsReserved,
    bool CanSafelyDeconstruct);

public readonly record struct MachineSnapshot(
    ushort MachineItemId,
    bool IsFree,
    bool IsDeconstructor);

public readonly record struct ActiveJobSnapshot(
    Guid JobId,
    AutoBuildActionKind Kind,
    string PrefabId,
    ushort MachineItemId,
    ushort? AssignedBotId,
    ushort? TargetOldItemId,
    ushort? TargetDeconstructItemId,
    int BatchOutputAmount,
    bool FabricationStarted,
    bool IsPostFabrication = false,
    uint RecipeHash = 0,
    bool TargetDeconstructIsSpent = false,
    string? SourceEntryKey = null)
{
    public string EffectiveEntryKey => !string.IsNullOrEmpty(SourceEntryKey)
        ? SourceEntryKey
        : AutoBuildEntry.BuildEntryKey(PrefabId, RecipeHash);
}

public sealed class EntryEvaluationInput
{
    public required AutoBuildEntry Entry { get; init; }
    public bool IsCraftable { get; init; }
    public bool CanDeconstruct { get; init; }
    public bool SupportsQuality { get; init; }
    public bool RecipeLocked { get; init; }
    public int RecipeBatchAmount { get; init; } = 1;
    /// <summary>Selected fabrication recipe hash (0 when not craftable / no recipe).</summary>
    public uint SelectedRecipeHash { get; init; }
    public int StorageCount { get; init; }
    public int EquippedCount { get; init; }
    public IReadOnlyList<StorageItemSnapshot> StorageItems { get; init; } = Array.Empty<StorageItemSnapshot>();
    public IReadOnlyList<RecipeRequirementSnapshot> Requirements { get; init; } = Array.Empty<RecipeRequirementSnapshot>();
    public IReadOnlyList<ushort> CandidateFabricatorIds { get; init; } = Array.Empty<ushort>();
    public IReadOnlyList<BuilderBotSnapshot> BuilderBots { get; init; } = Array.Empty<BuilderBotSnapshot>();
    public IReadOnlyList<DeconstructorBotSnapshot> DeconstructorBots { get; init; } = Array.Empty<DeconstructorBotSnapshot>();
    public IReadOnlyList<IngredientCandidateSnapshot> IngredientPool { get; init; } = Array.Empty<IngredientCandidateSnapshot>();

    /// <summary>
    /// When true, Build/QualityReplace must wait for <see cref="PreferredBestBuilderName"/>
    /// (absolute best is temporarily ineligible within the grace window).
    /// </summary>
    public bool PreferWaitForPreferredBest { get; init; }
    public string? PreferredBestBuilderName { get; init; }
}

public sealed record PlannedAutoBuildAction(
    AutoBuildActionKind Kind,
    string PrefabId,
    ushort BotId,
    ushort MachineItemId,
    IReadOnlyList<ushort> IngredientItemIds,
    ushort? TargetOldItemId,
    int TargetOldItemQuality,
    ushort? TargetDeconstructItemId,
    int BotCapabilitySignature,
    uint RecipeHash = 0,
    string? SourceEntryKey = null);

public sealed record AutoBuildEntryStatus(
    string PrefabId,
    int StorageCount,
    int EquippedCount,
    string? BestBuilderName,
    QualityDistribution? BestBuilderQuality,
    string? BestDeconstructorName,
    AutoBuildStatusCode Status,
    string? StatusArg,
    int BatchAmount,
    uint RecipeHash = 0);

public sealed class AutoBuildPlanInput
{
    public required AutoBuildConfig Config { get; init; }
    public bool EnemiesAboard { get; init; }
    public double NowSeconds { get; init; }
    public IReadOnlyList<EntryEvaluationInput> Entries { get; init; } = Array.Empty<EntryEvaluationInput>();
    public IReadOnlyList<MachineSnapshot> Machines { get; init; } = Array.Empty<MachineSnapshot>();
    public IReadOnlyList<ActiveJobSnapshot> ActiveJobs { get; init; } = Array.Empty<ActiveJobSnapshot>();
    public QualityRetryTracker? RetryTracker { get; init; }
}

public sealed class AutoBuildPlanResult
{
    public List<PlannedAutoBuildAction> Actions { get; } = new();
    public List<Guid> JobIdsToCancel { get; } = new();
    public List<AutoBuildEntryStatus> Statuses { get; } = new();
}

/// <summary>
/// Pure decision engine for Auto-build: validates active jobs for live cancellation,
/// evaluates entries in top-to-bottom priority order, enforces single-best-bot waiting,
/// and plans Build, QualityReplace, and DeconstructExcess actions.
/// </summary>
public static class AutoBuildPlanner
{
    public static AutoBuildPlanResult Evaluate(AutoBuildPlanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var result = new AutoBuildPlanResult();

        var entriesByKey = new Dictionary<string, EntryEvaluationInput>(StringComparer.OrdinalIgnoreCase);
        var entriesByPrefab = new Dictionary<string, EntryEvaluationInput>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < input.Entries.Count; i++)
        {
            var e = input.Entries[i];
            if (e?.Entry != null && !string.IsNullOrEmpty(e.Entry.PrefabId))
            {
                entriesByKey[e.Entry.EntryKey] = e;
                entriesByPrefab.TryAdd(e.Entry.PrefabId, e);
            }
        }

        // Pre-count carried usable DeconstructExcess targets per entry so raising MaxCount cancels
        // excess jobs accurately without falsely cancelling jobs whose target was already picked up.
        // Allocate lazily so scans without active DeconstructExcess jobs avoid dictionary allocations.
        Dictionary<string, int>? carriedUsableDeconByKey = null;
        for (int i = 0; i < input.ActiveJobs.Count; i++)
        {
            var job = input.ActiveJobs[i];
            if (job.Kind != AutoBuildActionKind.DeconstructExcess ||
                job.IsPostFabrication ||
                job.TargetDeconstructIsSpent ||
                !job.TargetDeconstructItemId.HasValue)
            {
                continue;
            }
            string jobKey = job.EffectiveEntryKey;
            if (!entriesByKey.TryGetValue(jobKey, out var eval) &&
                !entriesByPrefab.TryGetValue(job.PrefabId, out eval))
            {
                continue;
            }
            if (eval.Entry.Suspended || !eval.Entry.MaxCount.HasValue) { continue; }

            if (!TryFindStorageItem(eval.StorageItems, job.TargetDeconstructItemId.Value, out _))
            {
                carriedUsableDeconByKey ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                string key = eval.Entry.EntryKey;
                carriedUsableDeconByKey[key] = carriedUsableDeconByKey.GetValueOrDefault(key) + 1;
            }
        }

        // 1. Validate active jobs for live cancellation.
        var cancelledJobIds = new HashSet<Guid>();
        Dictionary<string, int>? keptUsableDeconByKey = null;
        for (int i = 0; i < input.ActiveJobs.Count; i++)
        {
            var job = input.ActiveJobs[i];
            string jobKey = job.EffectiveEntryKey;
            if (!entriesByKey.TryGetValue(jobKey, out var eval) &&
                !entriesByPrefab.TryGetValue(job.PrefabId, out eval))
            {
                result.JobIdsToCancel.Add(job.JobId);
                cancelledJobIds.Add(job.JobId);
                continue;
            }

            if (job.IsPostFabrication) { continue; }

            if (eval.Entry.Suspended)
            {
                result.JobIdsToCancel.Add(job.JobId);
                cancelledJobIds.Add(job.JobId);
                continue;
            }

            if (job.Kind == AutoBuildActionKind.Build)
            {
                int effectiveCount = eval.StorageCount + (eval.Entry.IncludeEquipped ? eval.EquippedCount : 0);
                if (effectiveCount >= eval.Entry.MinCount)
                {
                    result.JobIdsToCancel.Add(job.JobId);
                    cancelledJobIds.Add(job.JobId);
                }
            }
            else if (job.Kind == AutoBuildActionKind.QualityReplace)
            {
                bool targetStillExists = job.TargetOldItemId.HasValue &&
                    TryFindStorageItem(eval.StorageItems, job.TargetOldItemId.Value, out _);
                if (!eval.Entry.ReplaceLowerQuality || !targetStillExists)
                {
                    result.JobIdsToCancel.Add(job.JobId);
                    cancelledJobIds.Add(job.JobId);
                }
            }
            else if (job.Kind == AutoBuildActionKind.DeconstructExcess)
            {
                if (!eval.Entry.MaxCount.HasValue)
                {
                    result.JobIdsToCancel.Add(job.JobId);
                    cancelledJobIds.Add(job.JobId);
                    continue;
                }

                bool isSpent = job.TargetDeconstructIsSpent ||
                    (job.TargetDeconstructItemId.HasValue &&
                     TryFindStorageItem(eval.StorageItems, job.TargetDeconstructItemId.Value, out var deconItem) &&
                     deconItem.ConditionPercentage <= 0f);
                if (!isSpent)
                {
                    keptUsableDeconByKey ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    string key = eval.Entry.EntryKey;
                    int carried = carriedUsableDeconByKey?.GetValueOrDefault(key) ?? 0;
                    int totalUsable = eval.StorageCount + carried;
                    int kept = keptUsableDeconByKey.GetValueOrDefault(key);
                    if (totalUsable - kept <= eval.Entry.MaxCount.Value)
                    {
                        result.JobIdsToCancel.Add(job.JobId);
                        cancelledJobIds.Add(job.JobId);
                    }
                    else
                    {
                        keptUsableDeconByKey[key] = kept + 1;
                    }
                }
            }
        }

        // Track remaining free machines, busy bots, and claimed items across this scan pass.
        var machineById = new Dictionary<ushort, MachineSnapshot>();
        var freeDeconstructors = new List<ushort>();
        bool hasAnyDeconstructor = false;
        for (int i = 0; i < input.Machines.Count; i++)
        {
            var m = input.Machines[i];
            machineById[m.MachineItemId] = m;
            if (m.IsDeconstructor)
            {
                hasAnyDeconstructor = true;
                if (m.IsFree)
                {
                    freeDeconstructors.Add(m.MachineItemId);
                }
            }
        }

        var claimedMachines = new HashSet<ushort>();
        var claimedBots = new HashSet<ushort>();
        var claimedItems = new HashSet<ushort>();

        for (int i = 0; i < input.ActiveJobs.Count; i++)
        {
            var job = input.ActiveJobs[i];
            if (cancelledJobIds.Contains(job.JobId)) { continue; }
            claimedMachines.Add(job.MachineItemId);
            if (job.AssignedBotId.HasValue)
            {
                claimedBots.Add(job.AssignedBotId.Value);
            }
            if (job.TargetOldItemId.HasValue)
            {
                claimedItems.Add(job.TargetOldItemId.Value);
            }
            if (job.TargetDeconstructItemId.HasValue)
            {
                claimedItems.Add(job.TargetDeconstructItemId.Value);
            }
        }

        // 2. Evaluate entries in top-to-bottom priority order.
        for (int i = 0; i < input.Entries.Count; i++)
        {
            var eval = input.Entries[i];
            var entry = eval.Entry;
            string prefabId = entry.PrefabId;
            uint recipeHash = entry.RecipeHash;

            BuilderBotSnapshot? bestBuilder = SelectBestBuilder(eval.BuilderBots);
            DeconstructorBotSnapshot? bestDeconstructor = SelectBestDeconstructor(eval.DeconstructorBots);

            string? bestBuilderName = bestBuilder?.BotName;
            QualityDistribution? bestBuilderQuality = bestBuilder?.Distribution;
            string? bestDeconName = bestDeconstructor?.BotName;

            if (entry.Suspended)
            {
                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    bestBuilderName, bestBuilderQuality, bestDeconName,
                    AutoBuildStatusCode.Suspended, null, eval.RecipeBatchAmount, recipeHash));
                continue;
            }

            if (!input.Config.Enabled)
            {
                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    bestBuilderName, bestBuilderQuality, bestDeconName,
                    AutoBuildStatusCode.Paused, null, eval.RecipeBatchAmount, recipeHash));
                continue;
            }

            if (input.EnemiesAboard)
            {
                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    bestBuilderName, bestBuilderQuality, bestDeconName,
                    AutoBuildStatusCode.EnemiesAboard, null, eval.RecipeBatchAmount, recipeHash));
                continue;
            }

            int inFlightBuildUnits = 0;
            int inFlightQualityReplace = 0;
            int inFlightDeconstruct = 0;
            ActiveJobSnapshot? activeBuildOrReplaceJob = null;
            ActiveJobSnapshot? activeDeconJob = null;

            for (int j = 0; j < input.ActiveJobs.Count; j++)
            {
                var job = input.ActiveJobs[j];
                if (cancelledJobIds.Contains(job.JobId) ||
                    !string.Equals(job.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (job.IsPostFabrication) { continue; }

                bool matchesThisRecipe = !string.IsNullOrEmpty(job.SourceEntryKey)
                    ? string.Equals(job.SourceEntryKey, entry.EntryKey, StringComparison.OrdinalIgnoreCase)
                    : (recipeHash == 0 || job.RecipeHash == 0 || job.RecipeHash == recipeHash);
                if (job.Kind == AutoBuildActionKind.Build)
                {
                    inFlightBuildUnits += Math.Max(1, job.BatchOutputAmount);
                    if (matchesThisRecipe)
                    {
                        activeBuildOrReplaceJob ??= job;
                    }
                }
                else if (job.Kind == AutoBuildActionKind.QualityReplace)
                {
                    inFlightQualityReplace++;
                    if (matchesThisRecipe)
                    {
                        activeBuildOrReplaceJob ??= job;
                    }
                }
                else if (job.Kind == AutoBuildActionKind.DeconstructExcess)
                {
                    if (!job.TargetDeconstructIsSpent &&
                        job.TargetDeconstructItemId.HasValue &&
                        TryFindStorageItem(eval.StorageItems, job.TargetDeconstructItemId.Value, out var deconItem) &&
                        deconItem.ConditionPercentage > 0f)
                    {
                        inFlightDeconstruct++;
                    }
                    activeDeconJob ??= job;
                }
            }

            int effectiveCount = eval.StorageCount + (entry.IncludeEquipped ? eval.EquippedCount : 0);

            // Absolute best builder is temporarily ineligible (stun / left sub): wait before fallback.
            if (eval.PreferWaitForPreferredBest &&
                ((eval.IsCraftable && entry.MinCount > 0 && effectiveCount + inFlightBuildUnits < entry.MinCount) ||
                 (entry.ReplaceLowerQuality && eval.IsCraftable && eval.SupportsQuality && eval.CanDeconstruct &&
                  inFlightQualityReplace == 0 && activeBuildOrReplaceJob == null)))
            {
                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    eval.PreferredBestBuilderName ?? bestBuilderName, bestBuilderQuality, bestDeconName,
                    AutoBuildStatusCode.WaitingForBot,
                    eval.PreferredBestBuilderName ?? bestBuilderName,
                    eval.RecipeBatchAmount,
                    recipeHash));
                continue;
            }

            // --- Case A: Min stock build ---
            if (eval.IsCraftable && entry.MinCount > 0 && effectiveCount + inFlightBuildUnits < entry.MinCount)
            {
                var buildStatus = TryPlanBuildOrReplace(
                    AutoBuildActionKind.Build,
                    eval,
                    bestBuilder,
                    targetOldItem: null,
                    machineById,
                    claimedMachines,
                    claimedBots,
                    claimedItems,
                    out var action,
                    out var statusCode,
                    out string? statusArg);

                if (buildStatus && action != null)
                {
                    result.Actions.Add(action);
                    statusCode = AutoBuildStatusCode.Building;
                    statusArg = bestBuilderName;
                }

                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    bestBuilderName, bestBuilderQuality, bestDeconName,
                    statusCode, statusArg, eval.RecipeBatchAmount, recipeHash));
                continue;
            }

            // --- Case B: Spent (0%) recycle when Max is set ---
            // Before Q+ / usable excess so empties are cleared first.
            if (entry.MaxCount.HasValue && eval.CanDeconstruct &&
                HasUnclaimedSpentStorageItem(eval.StorageItems, claimedItems) &&
                TryPlanDeconstruct(
                    eval,
                    FindExcessDeconstructTarget(eval.StorageItems, claimedItems, spentOnly: true),
                    freeDeconstructors,
                    hasAnyDeconstructor,
                    claimedMachines,
                    claimedBots,
                    claimedItems,
                    prefabId,
                    bestBuilderName,
                    bestBuilderQuality,
                    bestDeconName,
                    result))
            {
                continue;
            }

            // --- Case C: Usable Max excess (storage only, >0%) ---
            // Before Q+: never quality-upgrade stock that Max is about to cull.
            if (entry.MaxCount.HasValue && eval.CanDeconstruct &&
                eval.StorageCount - inFlightDeconstruct > entry.MaxCount.Value &&
                TryPlanDeconstruct(
                    eval,
                    FindExcessDeconstructTarget(eval.StorageItems, claimedItems, spentOnly: false),
                    freeDeconstructors,
                    hasAnyDeconstructor,
                    claimedMachines,
                    claimedBots,
                    claimedItems,
                    prefabId,
                    bestBuilderName,
                    bestBuilderQuality,
                    bestDeconName,
                    result))
            {
                continue;
            }

            // --- Case D: Quality replacement (kept usable stock only) ---
            if (entry.ReplaceLowerQuality && eval.IsCraftable && eval.SupportsQuality && eval.CanDeconstruct &&
                inFlightQualityReplace == 0 && activeBuildOrReplaceJob == null)
            {
                if (eval.RecipeLocked)
                {
                    result.Statuses.Add(new AutoBuildEntryStatus(
                        prefabId, eval.StorageCount, eval.EquippedCount,
                        bestBuilderName, bestBuilderQuality, bestDeconName,
                        AutoBuildStatusCode.RecipeLocked, null, eval.RecipeBatchAmount, recipeHash));
                    continue;
                }

                if (bestBuilder != null)
                {
                    var upgradeTarget = FindLowestQualityUpgradeTarget(
                        eval.StorageItems,
                        bestBuilder.Value,
                        input.Config.QualityThresholdPercent,
                        claimedItems,
                        input.RetryTracker,
                        input.NowSeconds,
                        out double maxRemainingCooldown);

                    if (upgradeTarget.HasValue)
                    {
                        bool planned = TryPlanBuildOrReplace(
                            AutoBuildActionKind.QualityReplace,
                            eval,
                            bestBuilder,
                            upgradeTarget.Value,
                            machineById,
                            claimedMachines,
                            claimedBots,
                            claimedItems,
                            out var action,
                            out var statusCode,
                            out string? statusArg);

                        if (planned && action != null)
                        {
                            result.Actions.Add(action);
                            statusCode = AutoBuildStatusCode.Building;
                            statusArg = bestBuilderName;
                        }

                        result.Statuses.Add(new AutoBuildEntryStatus(
                            prefabId, eval.StorageCount, eval.EquippedCount,
                            bestBuilderName, bestBuilderQuality, bestDeconName,
                            statusCode, statusArg, eval.RecipeBatchAmount, recipeHash));
                        continue;
                    }
                    else if (maxRemainingCooldown > 0.0)
                    {
                        result.Statuses.Add(new AutoBuildEntryStatus(
                            prefabId, eval.StorageCount, eval.EquippedCount,
                            bestBuilderName, bestBuilderQuality, bestDeconName,
                            AutoBuildStatusCode.RetryCooldown,
                            Math.Ceiling(maxRemainingCooldown).ToString(CultureInfo.InvariantCulture),
                            eval.RecipeBatchAmount, recipeHash));
                        continue;
                    }
                }
            }

            // --- Case E: Already active or stocked ---
            if (activeBuildOrReplaceJob.HasValue)
            {
                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    bestBuilderName, bestBuilderQuality, bestDeconName,
                    AutoBuildStatusCode.Building, bestBuilderName, eval.RecipeBatchAmount, recipeHash));
            }
            else if (activeDeconJob.HasValue)
            {
                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    bestBuilderName, bestBuilderQuality, bestDeconName,
                    AutoBuildStatusCode.Deconstructing, bestDeconName, eval.RecipeBatchAmount, recipeHash));
            }
            else
            {
                result.Statuses.Add(new AutoBuildEntryStatus(
                    prefabId, eval.StorageCount, eval.EquippedCount,
                    bestBuilderName, bestBuilderQuality, bestDeconName,
                    AutoBuildStatusCode.Stocked, null, eval.RecipeBatchAmount, recipeHash));
            }
        }

        return result;
    }

    private static bool TryFindStorageItem(
        IReadOnlyList<StorageItemSnapshot> items,
        ushort itemId,
        out StorageItemSnapshot found)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].ItemId == itemId)
            {
                found = items[i];
                return true;
            }
        }
        found = default;
        return false;
    }

    /// <summary>
    /// Plans a DeconstructExcess job for <paramref name="target"/>. Returns true when a status was
    /// written (success or blocking NoDeconstructor / WaitingForBot) so the caller should continue.
    /// Returns false when there is no target (caller should keep evaluating).
    /// </summary>
    private static bool TryPlanDeconstruct(
        EntryEvaluationInput eval,
        StorageItemSnapshot? target,
        List<ushort> freeDeconstructors,
        bool hasAnyDeconstructor,
        HashSet<ushort> claimedMachines,
        HashSet<ushort> claimedBots,
        HashSet<ushort> claimedItems,
        string prefabId,
        string? bestBuilderName,
        QualityDistribution? bestBuilderQuality,
        string? bestDeconName,
        AutoBuildPlanResult result)
    {
        if (!target.HasValue)
        {
            return false;
        }

        uint entryRecipeHash = eval.Entry.RecipeHash;
        ushort? freeDecon = FindFreeMachine(freeDeconstructors, claimedMachines);
        if (!freeDecon.HasValue)
        {
            result.Statuses.Add(new AutoBuildEntryStatus(
                prefabId, eval.StorageCount, eval.EquippedCount,
                bestBuilderName, bestBuilderQuality, bestDeconName,
                hasAnyDeconstructor ? AutoBuildStatusCode.DeconstructorBusy : AutoBuildStatusCode.NoDeconstructor,
                null, eval.RecipeBatchAmount, entryRecipeHash));
            return true;
        }

        var availDeconBot = SelectBestAvailableDeconstructor(eval.DeconstructorBots, claimedBots);
        if (availDeconBot == null)
        {
            result.Statuses.Add(new AutoBuildEntryStatus(
                prefabId, eval.StorageCount, eval.EquippedCount,
                bestBuilderName, bestBuilderQuality, bestDeconName,
                AutoBuildStatusCode.WaitingForBot, bestDeconName, eval.RecipeBatchAmount, entryRecipeHash));
            return true;
        }

        claimedMachines.Add(freeDecon.Value);
        claimedBots.Add(availDeconBot.Value.BotId);
        claimedItems.Add(target.Value.ItemId);

        result.Actions.Add(new PlannedAutoBuildAction(
            Kind: AutoBuildActionKind.DeconstructExcess,
            PrefabId: prefabId,
            BotId: availDeconBot.Value.BotId,
            MachineItemId: freeDecon.Value,
            IngredientItemIds: Array.Empty<ushort>(),
            TargetOldItemId: null,
            TargetOldItemQuality: 0,
            TargetDeconstructItemId: target.Value.ItemId,
            BotCapabilitySignature: 0,
            RecipeHash: entryRecipeHash,
            SourceEntryKey: eval.Entry.EntryKey));

        result.Statuses.Add(new AutoBuildEntryStatus(
            prefabId, eval.StorageCount, eval.EquippedCount,
            bestBuilderName, bestBuilderQuality, bestDeconName,
            AutoBuildStatusCode.Deconstructing, availDeconBot.Value.BotName, eval.RecipeBatchAmount, entryRecipeHash));
        return true;
    }

    private static bool TryPlanBuildOrReplace(
        AutoBuildActionKind kind,
        EntryEvaluationInput eval,
        BuilderBotSnapshot? bestBuilder,
        StorageItemSnapshot? targetOldItem,
        Dictionary<ushort, MachineSnapshot> machineById,
        HashSet<ushort> claimedMachines,
        HashSet<ushort> claimedBots,
        HashSet<ushort> claimedItems,
        out PlannedAutoBuildAction? action,
        out AutoBuildStatusCode statusCode,
        out string? statusArg)
    {
        action = null;
        statusArg = null;

        if (eval.RecipeLocked)
        {
            statusCode = AutoBuildStatusCode.RecipeLocked;
            return false;
        }

        if (eval.CandidateFabricatorIds.Count == 0)
        {
            statusCode = AutoBuildStatusCode.NoFabricator;
            return false;
        }

        if (bestBuilder == null)
        {
            statusCode = AutoBuildStatusCode.WaitingForBot;
            return false;
        }

        var builder = bestBuilder.Value;

        // Check ingredients first so MissingMaterials is accurately reported even if bot is busy.
        if (!TrySelectIngredients(
                eval.Entry.PrefabId,
                eval.Requirements,
                eval.IngredientPool,
                claimedItems,
                targetOldItem?.ItemId,
                out var selectedIngredientIds,
                out string? missingLabel))
        {
            statusCode = AutoBuildStatusCode.MissingMaterials;
            statusArg = missingLabel;
            return false;
        }

        // Strict single-best-bot rule: never fall back to a weaker bot while bestBuilder is busy.
        if (builder.IsBusy || claimedBots.Contains(builder.BotId))
        {
            statusCode = AutoBuildStatusCode.WaitingForBot;
            statusArg = builder.BotName;
            return false;
        }

        ushort? freeFabId = null;
        for (int i = 0; i < eval.CandidateFabricatorIds.Count; i++)
        {
            ushort id = eval.CandidateFabricatorIds[i];
            if (!claimedMachines.Contains(id) &&
                machineById.TryGetValue(id, out var machine) &&
                machine.IsFree && !machine.IsDeconstructor)
            {
                freeFabId = id;
                break;
            }
        }

        if (!freeFabId.HasValue)
        {
            statusCode = AutoBuildStatusCode.FabricatorBusy;
            return false;
        }

        claimedMachines.Add(freeFabId.Value);
        claimedBots.Add(builder.BotId);
        for (int i = 0; i < selectedIngredientIds.Count; i++)
        {
            claimedItems.Add(selectedIngredientIds[i]);
        }
        if (targetOldItem.HasValue)
        {
            claimedItems.Add(targetOldItem.Value.ItemId);
        }

        action = new PlannedAutoBuildAction(
            Kind: kind,
            PrefabId: eval.Entry.PrefabId,
            BotId: builder.BotId,
            MachineItemId: freeFabId.Value,
            IngredientItemIds: selectedIngredientIds,
            TargetOldItemId: targetOldItem?.ItemId,
            TargetOldItemQuality: targetOldItem?.Quality ?? 0,
            TargetDeconstructItemId: null,
            BotCapabilitySignature: builder.CapabilitySignature,
            RecipeHash: eval.SelectedRecipeHash != 0 ? eval.SelectedRecipeHash : eval.Entry.RecipeHash,
            SourceEntryKey: eval.Entry.EntryKey);

        statusCode = AutoBuildStatusCode.Building;
        statusArg = builder.BotName;
        return true;
    }

    /// <summary>
    /// Returns true when every recipe requirement can be filled from <paramref name="pool"/>
    /// (respecting claimed/excluded items and recycle-style same-prefab inputs).
    /// </summary>
    public static bool TrySelectIngredients(
        string targetPrefabId,
        IReadOnlyList<RecipeRequirementSnapshot> requirements,
        IReadOnlyList<IngredientCandidateSnapshot> pool,
        HashSet<ushort> claimedItems,
        ushort? excludedItemId,
        out List<ushort> selectedIds,
        out string? missingSummary)
    {
        selectedIds = new List<ushort>();
        missingSummary = null;

        var usedInRecipe = new HashSet<ushort>();
        var missingParts = new List<string>();
        var candidates = new List<IngredientCandidateSnapshot>();

        // Match the most restrictive requirements first (matching Barotrauma's Fabricator.CanBeFabricated):
        // fewer acceptable prefabs, narrower condition range, higher amount, then original index.
        int[]? order = null;
        if (requirements.Count > 1)
        {
            order = new int[requirements.Count];
            for (int i = 0; i < order.Length; i++) { order[i] = i; }
            Array.Sort(order, (a, b) =>
            {
                var ra = requirements[a];
                var rb = requirements[b];
                int cmp = ra.AcceptablePrefabIds.Count.CompareTo(rb.AcceptablePrefabIds.Count);
                if (cmp != 0) { return cmp; }
                cmp = (ra.MaxCondition - ra.MinCondition).CompareTo(rb.MaxCondition - rb.MinCondition);
                if (cmp != 0) { return cmp; }
                cmp = rb.Amount.CompareTo(ra.Amount);
                if (cmp != 0) { return cmp; }
                return a.CompareTo(b);
            });
        }

        for (int idx = 0; idx < requirements.Count; idx++)
        {
            int r = order != null ? order[idx] : idx;
            var req = requirements[r];
            int needed = req.Amount;
            int found = 0;
            bool allowsRecycleSelf = AllowsRecycleSelfConsume(req, targetPrefabId);

            candidates.Clear();
            for (int pIdx = 0; pIdx < pool.Count; pIdx++)
            {
                var c = pool[pIdx];
                if (!c.IsAvailable ||
                    claimedItems.Contains(c.ItemId) ||
                    usedInRecipe.Contains(c.ItemId) ||
                    (excludedItemId.HasValue && c.ItemId == excludedItemId.Value))
                {
                    continue;
                }

                if (!allowsRecycleSelf &&
                    string.Equals(c.PrefabId, targetPrefabId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!IsAcceptablePrefab(req.AcceptablePrefabIds, c.PrefabId) ||
                    !IsConditionSuitable(req, c.ConditionPercentage))
                {
                    continue;
                }

                candidates.Add(c);
            }

            if (candidates.Count > 1)
            {
                candidates.Sort(CompareIngredientCandidates);
            }

            for (int c = 0; c < candidates.Count && found < needed; c++)
            {
                usedInRecipe.Add(candidates[c].ItemId);
                selectedIds.Add(candidates[c].ItemId);
                found++;
            }

            if (found < needed)
            {
                int shortCount = needed - found;
                missingParts.Add(shortCount > 1 ? $"{req.DisplayLabel} x{shortCount}" : req.DisplayLabel);
            }
        }

        if (missingParts.Count > 0)
        {
            selectedIds.Clear();
            missingSummary = string.Join(", ", missingParts);
            return false;
        }

        return true;
    }

    private static bool IsAcceptablePrefab(IReadOnlyList<string> acceptableIds, string prefabId)
    {
        for (int i = 0; i < acceptableIds.Count; i++)
        {
            if (string.Equals(acceptableIds[i], prefabId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static int CompareIngredientCandidates(IngredientCandidateSnapshot a, IngredientCandidateSnapshot b)
    {
        int cmp = b.IsInTargetFabricatorOrLinked.CompareTo(a.IsInTargetFabricatorOrLinked);
        if (cmp != 0) { return cmp; }
        cmp = a.Quality.CompareTo(b.Quality);
        if (cmp != 0) { return cmp; }
        cmp = a.ConditionPercentage.CompareTo(b.ConditionPercentage);
        if (cmp != 0) { return cmp; }
        cmp = b.IsEmptyContainer.CompareTo(a.IsEmptyContainer);
        if (cmp != 0) { return cmp; }
        return a.Distance.CompareTo(b.Distance);
    }

    /// <summary>
    /// Recycle recipes require a spent/near-spent copy of the target prefab
    /// (<c>MaxCondition &lt; 1</c>). Full-condition self-consume stays blocked.
    /// </summary>
    public static bool AllowsRecycleSelfConsume(RecipeRequirementSnapshot req, string targetPrefabId)
    {
        if (req.MaxCondition >= 1f - 1e-4f) { return false; }
        for (int i = 0; i < req.AcceptablePrefabIds.Count; i++)
        {
            if (string.Equals(req.AcceptablePrefabIds[i], targetPrefabId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsConditionSuitable(RecipeRequirementSnapshot req, float conditionPercentage)
    {
        float normalized = conditionPercentage / 100f;
        // Match Barotrauma FabricationRecipe.RequiredItem.IsConditionSuitable (near-equality on bounds).
        if (Math.Abs(normalized - req.MinCondition) <= 1e-4f ||
            Math.Abs(normalized - req.MaxCondition) <= 1e-4f)
        {
            return true;
        }

        return normalized >= req.MinCondition && normalized <= req.MaxCondition;
    }

    private static BuilderBotSnapshot? SelectBestBuilder(IReadOnlyList<BuilderBotSnapshot> bots)
    {
        if (bots == null || bots.Count == 0) { return null; }
        BuilderBotSnapshot best = bots[0];
        for (int i = 1; i < bots.Count; i++)
        {
            if (QualityCalculator.CompareBuilderBots(bots[i], best) < 0)
            {
                best = bots[i];
            }
        }
        return best;
    }

    private static DeconstructorBotSnapshot? SelectBestDeconstructor(IReadOnlyList<DeconstructorBotSnapshot> bots)
    {
        if (bots == null || bots.Count == 0) { return null; }
        DeconstructorBotSnapshot best = bots[0];
        for (int i = 1; i < bots.Count; i++)
        {
            if (QualityCalculator.CompareDeconstructorBots(bots[i], best) < 0)
            {
                best = bots[i];
            }
        }
        return best;
    }

    private static DeconstructorBotSnapshot? SelectBestAvailableDeconstructor(
        IReadOnlyList<DeconstructorBotSnapshot> bots,
        HashSet<ushort> claimedBots)
    {
        DeconstructorBotSnapshot? best = null;
        for (int i = 0; i < bots.Count; i++)
        {
            var candidate = bots[i];
            if (candidate.IsBusy || claimedBots.Contains(candidate.BotId)) { continue; }
            if (!best.HasValue || QualityCalculator.CompareDeconstructorBots(candidate, best.Value) < 0)
            {
                best = candidate;
            }
        }
        return best;
    }

    private static StorageItemSnapshot? FindLowestQualityUpgradeTarget(
        IReadOnlyList<StorageItemSnapshot> storageItems,
        BuilderBotSnapshot bestBuilder,
        int thresholdPercent,
        HashSet<ushort> claimedItems,
        QualityRetryTracker? retryTracker,
        double nowSeconds,
        out double maxRemainingCooldown)
    {
        maxRemainingCooldown = 0.0;
        StorageItemSnapshot? best = null;

        for (int i = 0; i < storageItems.Count; i++)
        {
            var s = storageItems[i];
            if (s.IsReserved || claimedItems.Contains(s.ItemId) || !s.CanSafelyDeconstruct) { continue; }
            if (s.ConditionPercentage <= 0f) { continue; } // spent items are Max-recycled, not Q+-upgraded
            if (s.Quality >= QualityCalculator.MaxQualityTier) { continue; }
            if (bestBuilder.Distribution.ProbabilityStrictlyAbove(s.Quality) < thresholdPercent) { continue; }

            if (retryTracker != null &&
                retryTracker.IsOnCooldown(s.ItemId, bestBuilder.CapabilitySignature, nowSeconds, out double rem))
            {
                if (rem > maxRemainingCooldown) { maxRemainingCooldown = rem; }
                continue;
            }

            if (!best.HasValue ||
                s.Quality < best.Value.Quality ||
                (s.Quality == best.Value.Quality && s.ConditionPercentage < best.Value.ConditionPercentage))
            {
                best = s;
            }
        }

        return best;
    }

    private static bool HasUnclaimedSpentStorageItem(
        IReadOnlyList<StorageItemSnapshot> storageItems,
        HashSet<ushort> claimedItems)
    {
        for (int i = 0; i < storageItems.Count; i++)
        {
            var s = storageItems[i];
            if (s.ConditionPercentage > 0f) { continue; }
            if (s.IsReserved || claimedItems.Contains(s.ItemId) || !s.CanSafelyDeconstruct) { continue; }
            return true;
        }
        return false;
    }

    /// <param name="spentOnly">
    /// When true, only 0% items are considered (spent recycle).
    /// When false, only usable (>0%) items are considered (usable Max excess).
    /// </param>
    private static StorageItemSnapshot? FindExcessDeconstructTarget(
        IReadOnlyList<StorageItemSnapshot> storageItems,
        HashSet<ushort> claimedItems,
        bool spentOnly)
    {
        StorageItemSnapshot? best = null;
        for (int i = 0; i < storageItems.Count; i++)
        {
            var s = storageItems[i];
            if (s.IsReserved || claimedItems.Contains(s.ItemId) || !s.CanSafelyDeconstruct) { continue; }
            if (spentOnly ? s.ConditionPercentage > 0f : s.ConditionPercentage <= 0f) { continue; }

            if (!best.HasValue ||
                s.Quality < best.Value.Quality ||
                (s.Quality == best.Value.Quality && s.ConditionPercentage < best.Value.ConditionPercentage))
            {
                best = s;
            }
        }
        return best;
    }

    private static ushort? FindFreeMachine(List<ushort> candidates, HashSet<ushort> claimedMachines)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            if (!claimedMachines.Contains(candidates[i]))
            {
                return candidates[i];
            }
        }
        return null;
    }
}
