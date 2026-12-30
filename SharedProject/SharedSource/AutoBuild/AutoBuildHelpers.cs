using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Core.Common;
using ImprovedBots.Loadout;
using Barotrauma;
using Barotrauma.Abilities;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Barotrauma adapters for Auto-build: prefab eligibility, recipe filtering, quality/talent scoring,
/// storage/equipped counting, machine discovery, and cached 0.5 s turret threat detection.
/// </summary>
public static class AutoBuildHelpers
{
    public readonly record struct PrefabCapabilities(
        bool IsEligibleForPicker,
        bool IsCraftable,
        bool CanNormalDeconstruct,
        bool SupportsQuality,
        int DefaultBatchAmount);

    private readonly record struct TalentBonusInfo(
        bool HasFabricatedAmount,
        bool HasAllyFabricatedAmount,
        float DeconstructBonus);

    private static readonly object CacheLock = new();
    private static readonly Dictionary<Identifier, PrefabCapabilities> PrefabCache = new();
    private static readonly Dictionary<Identifier, TalentBonusInfo> TalentBonusCache = new();
    private static readonly Dictionary<uint, List<RecipeRequirementSnapshot>> RequirementSnapshotsCache = new();

    private static readonly object ThreatLock = new();
    private static readonly Dictionary<ushort, bool> TurretThreatenedByItemId = new();
    private static readonly Dictionary<ushort, bool> ScratchThreatMap = new();
    private static readonly List<(Item Item, Turret Turret)> CachedOnboardTurrets = new();
    private static readonly HashSet<Submarine> CachedTurretSubs = new();
    private static bool _turretCacheValid;
    private static bool _anyEnemiesAboard;

    public static bool AnyEnemiesAboard
    {
        get
        {
            lock (ThreatLock)
            {
                return _anyEnemiesAboard;
            }
        }
    }

    public static void ClearCaches()
    {
        lock (CacheLock)
        {
            PrefabCache.Clear();
            TalentBonusCache.Clear();
            RequirementSnapshotsCache.Clear();
        }
        lock (ThreatLock)
        {
            TurretThreatenedByItemId.Clear();
            ScratchThreatMap.Clear();
            CachedOnboardTurrets.Clear();
            CachedTurretSubs.Clear();
            _turretCacheValid = false;
            _anyEnemiesAboard = false;
        }
        ClearReactorManualRestore();
    }

    public static PrefabCapabilities GetPrefabCapabilities(ItemPrefab? prefab)
    {
        if (prefab == null || prefab.Identifier.IsEmpty)
        {
            return default;
        }

        lock (CacheLock)
        {
            if (PrefabCache.TryGetValue(prefab.Identifier, out var cached))
            {
                return cached;
            }
        }

        bool isPickable = LoadoutHelpers.IsPickableNonIdCardPrefab(prefab) &&
                          !AutoBuildEntry.IsForbiddenPrefabId(prefab.Identifier.Value);

        bool isCraftable = false;
        int defaultBatch = 1;
        foreach (var recipe in prefab.FabricationRecipes.Values)
        {
            if (recipe == null || recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { continue; }
            isCraftable = true;
            defaultBatch = Math.Max(1, recipe.Amount);
            break;
        }

        bool canNormalDeconstruct = prefab.DeconstructItems.Any(d =>
            d.RequiredOtherItem.Length == 0);

        bool supportsQuality = prefab.ConfigElement?.GetChildElement("Quality") != null;
        bool eligible = isPickable && isCraftable;

        var computed = new PrefabCapabilities(
            eligible,
            isCraftable,
            canNormalDeconstruct,
            supportsQuality,
            defaultBatch);

        lock (CacheLock)
        {
            PrefabCache[prefab.Identifier] = computed;
        }
        return computed;
    }

    public static bool IsEligibleForPicker(ItemPrefab? prefab) => GetPrefabCapabilities(prefab).IsEligibleForPicker;
    public static bool IsCraftablePrefab(ItemPrefab? prefab) => GetPrefabCapabilities(prefab).IsCraftable;
    public static bool CanNormalDeconstruct(ItemPrefab? prefab) => GetPrefabCapabilities(prefab).CanNormalDeconstruct;
    public static bool SupportsQuality(ItemPrefab? prefab) => GetPrefabCapabilities(prefab).SupportsQuality;

    public static List<FabricationRecipe> GetEligibleRecipes(ItemPrefab? prefab)
    {
        var list = new List<FabricationRecipe>();
        if (prefab == null) { return list; }

        foreach (var recipe in prefab.FabricationRecipes.Values)
        {
            if (recipe == null || recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { continue; }
            list.Add(recipe);
        }

        return list;
    }

    public static FabricationRecipe? FindRecipeByHash(ItemPrefab? prefab, uint recipeHash)
    {
        if (prefab == null) { return null; }
        if (recipeHash != 0 && prefab.FabricationRecipes.TryGetValue(recipeHash, out var exact) &&
            exact != null && exact.RequiredMoney <= 0 && !exact.HideForNonTraitors)
        {
            return exact;
        }

        foreach (var recipe in prefab.FabricationRecipes.Values)
        {
            if (recipe != null && recipe.RequiredMoney <= 0 && !recipe.HideForNonTraitors)
            {
                return recipe;
            }
        }

        return null;
    }

    public static string FormatRecipeIngredientsSummary(FabricationRecipe? recipe)
    {
        if (recipe == null || recipe.RequiredItems.IsDefaultOrEmpty) { return string.Empty; }

        var parts = new List<string>(recipe.RequiredItems.Length);
        foreach (var req in recipe.RequiredItems)
        {
            string name = req.FirstMatchingPrefab?.Name.Value
                ?? req.ItemPrefabs.FirstOrDefault()?.Name.Value
                ?? "?";

            if (req.MaxCondition < 1f)
            {
                int maxPct = (int)Math.Round(req.MaxCondition * 100f);
                name = maxPct <= 10 ? $"{name} (≤{maxPct}%)" : $"{name} (<={maxPct}%)";
            }

            if (req.Amount > 1)
            {
                name = $"{name} ×{req.Amount}";
            }

            parts.Add(name);
        }

        return string.Join(", ", parts);
    }

    public static FabricationRecipe? FindRecipeForFabricator(
        ItemPrefab prefab,
        Fabricator fabricator,
        Character? checker,
        out bool recipeLocked,
        uint preferredRecipeHash = 0)
    {
        CollectRecipesForFabricator(prefab, fabricator, checker, out var unlocked, out recipeLocked, preferredRecipeHash);
        // First unlocked match (declaration order) — callers that want recycle preference
        // should use SelectPreferredRecipe with an ingredient-availability check.
        return unlocked.Count > 0 ? unlocked[0] : null;
    }

    /// <summary>
    /// Collects unlocked recipes for <paramref name="prefab"/> on <paramref name="fabricator"/>.
    /// When <paramref name="preferredRecipeHash"/> is non-zero, restricts to that exact recipe variant.
    /// Sets <paramref name="recipeLocked"/> when only locked (RequiresRecipe) candidates exist.
    /// </summary>
    public static void CollectRecipesForFabricator(
        ItemPrefab prefab,
        Fabricator fabricator,
        Character? checker,
        out List<FabricationRecipe> unlocked,
        out bool recipeLocked,
        uint preferredRecipeHash = 0)
    {
        unlocked = new List<FabricationRecipe>();
        recipeLocked = false;
        if (prefab == null || fabricator == null) { return; }

        var recipes = FabricatorAccess.GetRecipes(fabricator);
        if (preferredRecipeHash != 0)
        {
            if (recipes.TryGetValue(preferredRecipeHash, out var exact) &&
                exact != null &&
                exact.TargetItem == prefab &&
                exact.RequiredMoney <= 0 &&
                !exact.HideForNonTraitors &&
                !FabricatorAccess.IsLimitExhausted(fabricator, exact.RecipeHash))
            {
                if (checker != null && fabricator.MissingRequiredRecipe(exact, checker))
                {
                    recipeLocked = true;
                    return;
                }
                unlocked.Add(exact);
            }
            return;
        }

        FabricationRecipe? lockedCandidate = null;

        foreach (var recipe in recipes.Values)
        {
            if (recipe == null || recipe.TargetItem != prefab) { continue; }
            if (recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { continue; }
            if (FabricatorAccess.IsLimitExhausted(fabricator, recipe.RecipeHash)) { continue; }

            if (checker != null && fabricator.MissingRequiredRecipe(recipe, checker))
            {
                lockedCandidate ??= recipe;
                continue;
            }

            unlocked.Add(recipe);
        }

        if (unlocked.Count == 0 && lockedCandidate != null)
        {
            recipeLocked = true;
        }
    }

    /// <summary>
    /// True when the recipe consumes a damaged/spent item (<c>MaxCondition &lt; 1</c>)
    /// (vanilla <c>displayname="recycleitem"</c> crafts: fuel rods, welding fuel, gun magazines, ammo boxes, etc.).
    /// </summary>
    public static bool IsRecycleRecipe(FabricationRecipe? recipe)
    {
        if (recipe == null) { return false; }

        for (int i = 0; i < recipe.RequiredItems.Length; i++)
        {
            if (recipe.RequiredItems[i].MaxCondition < 1f - 1e-4f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Prefers recycle recipes when their ingredients are available, then faster/cheaper recipes.
    /// When nothing is satisfiable, returns the preferred recipe anyway so MissingMaterials can report.
    /// </summary>
    public static FabricationRecipe? SelectPreferredRecipe(
        IReadOnlyList<FabricationRecipe> unlocked,
        Func<FabricationRecipe, bool>? canSatisfyIngredients)
    {
        if (unlocked == null || unlocked.Count == 0) { return null; }
        if (unlocked.Count == 1) { return unlocked[0]; }

        var ordered = unlocked
            .OrderByDescending(IsRecycleRecipe)
            .ThenBy(r => r.RequiredTime)
            .ThenBy(r => r.RequiredItems.Length)
            .ThenBy(r => r.RecipeHash)
            .ToList();

        if (canSatisfyIngredients != null)
        {
            for (int i = 0; i < ordered.Count; i++)
            {
                if (canSatisfyIngredients(ordered[i]))
                {
                    return ordered[i];
                }
            }
        }

        return ordered[0];
    }

    public readonly record struct ConfigurableIngredientSlot(
        string Label,
        float MinCondition,
        float MaxCondition,
        IReadOnlyList<ItemPrefab> Prefabs);

    public static bool IsDefaultExcludedIngredient(ItemPrefab? prefab) =>
        ItemExclusionList.IsDefaultExcluded(prefab?.Identifier.Value, prefab?.Name.Value);

    public static List<string> GetDefaultExcludedIngredientIds(ItemPrefab? prefab, uint recipeHash)
    {
        var excluded = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var slots = GetConfigurableIngredientSlots(prefab, recipeHash);
        for (int s = 0; s < slots.Count; s++)
        {
            var slot = slots[s];
            bool hasNonExcluded = false;
            for (int p = 0; p < slot.Prefabs.Count; p++)
            {
                if (!IsDefaultExcludedIngredient(slot.Prefabs[p]))
                {
                    hasNonExcluded = true;
                    break;
                }
            }
            if (!hasNonExcluded) { continue; }

            for (int p = 0; p < slot.Prefabs.Count; p++)
            {
                var candidate = slot.Prefabs[p];
                if (!IsDefaultExcludedIngredient(candidate)) { continue; }
                string normalized = AutoBuildEntry.NormalizeId(candidate.Identifier.Value);
                if (normalized.Length > 0 && seen.Add(normalized))
                {
                    excluded.Add(normalized);
                }
            }
        }
        return excluded;
    }

    public static List<ConfigurableIngredientSlot> GetConfigurableIngredientSlots(ItemPrefab? prefab, uint recipeHash)
    {
        var slots = new List<ConfigurableIngredientSlot>();
        if (prefab == null) { return slots; }

        List<FabricationRecipe> recipes;
        if (recipeHash != 0)
        {
            var exact = FindRecipeByHash(prefab, recipeHash);
            recipes = exact != null ? new List<FabricationRecipe>(1) { exact } : new List<FabricationRecipe>(0);
        }
        else
        {
            recipes = GetEligibleRecipes(prefab);
        }

        if (recipes.Count == 0) { return slots; }

        var seenSignatures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int normalSlotIndex = 1;
        for (int r = 0; r < recipes.Count; r++)
        {
            var recipe = recipes[r];
            if (recipe == null || recipe.RequiredItems.IsDefaultOrEmpty) { continue; }

            for (int i = 0; i < recipe.RequiredItems.Length; i++)
            {
                var req = recipe.RequiredItems[i];
                if (req.ItemPrefabs.Count() <= 1) { continue; }

                var prefabs = new List<ItemPrefab>();
                var seenPrefabIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in req.ItemPrefabs)
                {
                    if (p == null || p.Identifier.IsEmpty) { continue; }
                    if (seenPrefabIds.Add(p.Identifier.Value))
                    {
                        prefabs.Add(p);
                    }
                }
                if (prefabs.Count <= 1) { continue; }

                var sortedIds = new List<string>(seenPrefabIds);
                sortedIds.Sort(StringComparer.OrdinalIgnoreCase);
                int minBucket = (int)Math.Round(req.MinCondition * 10000f);
                int maxBucket = (int)Math.Round(req.MaxCondition * 10000f);
                string sig = $"{minBucket}:{maxBucket}:{string.Join("|", sortedIds)}";
                if (!seenSignatures.Add(sig)) { continue; }

                // Put the target item first if present, then sort alphabetically by display name.
                prefabs.Sort((a, b) =>
                {
                    bool aIsTarget = a.Identifier == prefab.Identifier;
                    bool bIsTarget = b.Identifier == prefab.Identifier;
                    if (aIsTarget != bIsTarget) { return aIsTarget ? -1 : 1; }
                    return string.Compare(a.Name.Value, b.Name.Value, StringComparison.OrdinalIgnoreCase);
                });

                string label;
                if (req.MaxCondition < 1f - 1e-4f)
                {
                    int maxPct = (int)Math.Round(req.MaxCondition * 100f);
                    label = Localization.GetFormatted(
                        "improvedbots.autobuild.ingredients.recycleslotlabel",
                        ("[pct]", maxPct.ToString(CultureInfo.InvariantCulture))).Value;
                }
                else if (req.MinCondition > 1e-4f && req.MinCondition < 1f - 1e-4f)
                {
                    int minPct = (int)Math.Round(req.MinCondition * 100f);
                    label = Localization.GetFormatted(
                        "improvedbots.autobuild.ingredients.slotlabel_min",
                        ("[index]", normalSlotIndex.ToString(CultureInfo.InvariantCulture)),
                        ("[pct]", minPct.ToString(CultureInfo.InvariantCulture))).Value;
                    normalSlotIndex++;
                }
                else
                {
                    label = Localization.GetFormatted(
                        "improvedbots.autobuild.ingredients.slotlabel",
                        ("[index]", normalSlotIndex.ToString(CultureInfo.InvariantCulture))).Value;
                    normalSlotIndex++;
                }

                slots.Add(new ConfigurableIngredientSlot(label, req.MinCondition, req.MaxCondition, prefabs));
            }
        }

        return slots;
    }

    public static List<RecipeRequirementSnapshot> BuildRequirementSnapshots(
        FabricationRecipe? recipe,
        IReadOnlySet<string>? excludedIngredientIds = null)
    {
        if (recipe == null) { return new List<RecipeRequirementSnapshot>(0); }

        bool hasExclusions = excludedIngredientIds != null && excludedIngredientIds.Count > 0;
        if (!hasExclusions)
        {
            lock (CacheLock)
            {
                if (RequirementSnapshotsCache.TryGetValue(recipe.RecipeHash, out var cached))
                {
                    return cached;
                }
            }
        }

        var requirements = new List<RecipeRequirementSnapshot>(recipe.RequiredItems.Length);
        foreach (var req in recipe.RequiredItems)
        {
            bool isMultiChoice = req.ItemPrefabs.Count() > 1;
            var acceptable = new List<string>();
            string? firstAllowedName = null;
            string? firstAnyName = null;

            foreach (var p in req.ItemPrefabs)
            {
                string id = p.Identifier.Value.ToLowerInvariant();
                firstAnyName ??= p.Name.Value;
                if (hasExclusions && isMultiChoice && excludedIngredientIds!.Contains(id))
                {
                    continue;
                }
                acceptable.Add(id);
                firstAllowedName ??= p.Name.Value;
            }

            string label = firstAllowedName ?? firstAnyName ?? acceptable.FirstOrDefault() ?? "?";
            requirements.Add(new RecipeRequirementSnapshot(
                acceptable,
                req.Amount,
                req.MinCondition,
                req.MaxCondition,
                req.UseCondition,
                label));
        }

        if (!hasExclusions)
        {
            lock (CacheLock)
            {
                RequirementSnapshotsCache[recipe.RecipeHash] = requirements;
            }
        }
        return requirements;
    }

    public static QualityDistribution ComputeQualityDistribution(FabricationRecipe recipe, Character bot)
    {
        if (recipe?.TargetItem == null || bot?.Info == null)
        {
            return QualityDistribution.None;
        }

        bool supportsQuality = recipe.TargetItem.ConfigElement?.GetChildElement("Quality") != null;
        if (!supportsQuality)
        {
            return QualityDistribution.None;
        }

        float floatQuality = ComputeFabricationQualityStatBonus(recipe, bot);

        var skills = new List<QualitySkillRequirement>(recipe.RequiredSkills.Length);
        foreach (var skill in recipe.RequiredSkills)
        {
            skills.Add(new QualitySkillRequirement(
                skill.Identifier.Value,
                skill.Level,
                bot.GetSkillLevel(skill.Identifier)));
        }

        return QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: recipe.TargetItem.MaxStackSize,
            FixedRecipeQuality: recipe.Quality,
            StatQualityBonus: floatQuality,
            Skills: skills));
    }

    /// <summary>
    /// Minimum character skill across the recipe's required skills (100 if the recipe lists none).
    /// </summary>
    public static float ComputeRecipeSkillScore(FabricationRecipe recipe, Character bot)
    {
        if (recipe == null || bot == null || recipe.RequiredSkills.Length == 0)
        {
            return 100f;
        }

        float min = float.MaxValue;
        foreach (var skill in recipe.RequiredSkills)
        {
            float level = bot.GetSkillLevel(skill.Identifier);
            if (level < min) { min = level; }
        }
        return min;
    }

    private static TalentBonusInfo GetTalentBonusInfo(TalentPrefab? prefab)
    {
        if (prefab == null || prefab.Identifier.IsEmpty)
        {
            return default;
        }

        lock (CacheLock)
        {
            if (TalentBonusCache.TryGetValue(prefab.Identifier, out var cached))
            {
                return cached;
            }
        }

        bool fabAmount = false;
        bool allyFabAmount = false;
        float deconBonus = 0f;

        var el = prefab.ConfigElement;
        if (el != null)
        {
            string raw = el.ToString();
            fabAmount = raw.Contains("OnItemFabricatedAmount", StringComparison.OrdinalIgnoreCase);
            allyFabAmount = raw.Contains("OnAllyItemFabricatedAmount", StringComparison.OrdinalIgnoreCase);
            if (raw.Contains("OnItemDeconstructedMaterial", StringComparison.OrdinalIgnoreCase))
            {
                deconBonus = 1f;
            }
            else if (raw.Contains("OnItemDeconstructed", StringComparison.OrdinalIgnoreCase))
            {
                deconBonus = 0.25f;
            }
        }

        var info = new TalentBonusInfo(fabAmount, allyFabAmount, deconBonus);
        lock (CacheLock)
        {
            TalentBonusCache[prefab.Identifier] = info;
        }
        return info;
    }

    public static int ComputeSelfFabricatedAmountBonus(Character bot)
    {
        if (bot == null || bot.Removed) { return 0; }
        int bonus = 0;
        foreach (var talent in bot.CharacterTalents)
        {
            if (GetTalentBonusInfo(talent.Prefab).HasFabricatedAmount)
            {
                bonus++;
            }
        }
        return bonus;
    }

    public static int ComputeTeamAllyFabricatedAmountBonus(CharacterTeamType team)
    {
        int bonus = 0;
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var crew = chars[i];
            if (crew == null || crew.Removed || crew.IsDead || crew.TeamID != team) { continue; }
            foreach (var talent in crew.CharacterTalents)
            {
                if (GetTalentBonusInfo(talent.Prefab).HasAllyFabricatedAmount)
                {
                    bonus++;
                }
            }
        }
        return bonus;
    }

    public static int EstimateFabricationOutputAmount(FabricationRecipe recipe, Character bot)
    {
        if (recipe == null || bot == null) { return 1; }
        int amount = Math.Max(1, recipe.Amount);
        int bonus = ComputeSelfFabricatedAmountBonus(bot);

        foreach (var crew in Character.GetFriendlyCrew(bot))
        {
            if (crew == null || crew.Removed) { continue; }
            foreach (var talent in crew.CharacterTalents)
            {
                if (GetTalentBonusInfo(talent.Prefab).HasAllyFabricatedAmount)
                {
                    bonus++;
                }
            }
        }

        return amount + bonus;
    }

    public static float ComputeDeconstructorBonusScore(ItemPrefab? prefab, Character bot)
    {
        if (bot == null || bot.Removed) { return 0f; }

        float score = 0f;
        foreach (var talent in bot.CharacterTalents)
        {
            score += GetTalentBonusInfo(talent.Prefab).DeconstructBonus;
        }

        return score;
    }

    private static float ComputeFabricationQualityStatBonus(FabricationRecipe recipe, Character bot)
    {
        float floatQuality = bot.GetStatValue(StatTypes.IncreaseFabricationQuality, includeSaved: false);
        foreach (var tag in recipe.TargetItem.Tags)
        {
            floatQuality += bot.Info.GetSavedStatValue(StatTypes.IncreaseFabricationQuality, tag);
        }
        if (!recipe.TargetItem.Tags.Contains(recipe.TargetItem.Identifier))
        {
            floatQuality += bot.Info.GetSavedStatValue(StatTypes.IncreaseFabricationQuality, recipe.TargetItem.Identifier);
        }
        return floatQuality;
    }

    public static int ComputeBotCapabilitySignature(Character bot, FabricationRecipe recipe)
    {
        if (bot?.Info == null || recipe == null) { return 0; }
        var hc = new HashCode();
        hc.Add(bot.ID);
        hc.Add(bot.Info.UnlockedTalents.Count);
        foreach (var skill in recipe.RequiredSkills)
        {
            hc.Add(skill.Identifier);
            hc.Add((int)Math.Round(bot.GetSkillLevel(skill.Identifier)));
        }
        float qualityStat = recipe.TargetItem != null
            ? ComputeFabricationQualityStatBonus(recipe, bot)
            : bot.GetStatValue(StatTypes.IncreaseFabricationQuality, includeSaved: false);
        hc.Add((int)Math.Round(qualityStat * 100f));
        return hc.ToHashCode();
    }

    public static HashSet<Submarine> GetAllowedSubmarines(CharacterTeamType team = CharacterTeamType.Team1)
    {
        var result = new HashSet<Submarine>();
        FillAllowedSubmarines(result, team);
        return result;
    }

    public static void FillAllowedSubmarines(HashSet<Submarine> destination, CharacterTeamType team = CharacterTeamType.Team1)
    {
        destination.Clear();
        Submarine? root = null;

        if (Submarine.MainSub != null &&
            !Submarine.MainSub.Info.IsOutpost &&
            Submarine.MainSub.TeamID == team)
        {
            root = Submarine.MainSub;
        }
        else if (Submarine.MainSubs != null)
        {
            var mainSubs = Submarine.MainSubs;
            for (int i = 0; i < mainSubs.Length; i++)
            {
                var s = mainSubs[i];
                if (s != null && !s.Info.IsOutpost && s.Info.IsPlayer && s.TeamID == team)
                {
                    root = s;
                    break;
                }
            }
        }

        if (root == null) { return; }

        destination.Add(root);
        foreach (var connected in root.GetConnectedSubs())
        {
            if (connected != null &&
                !connected.Info.IsOutpost &&
                connected.Info.IsPlayer &&
                connected.TeamID == team)
            {
                destination.Add(connected);
            }
        }
    }

    /// <param name="allowZeroCondition">
    /// When true, includes spent/broken (0%) items so Max deconstruction can recycle them.
    /// Usable stock counts for Min / UI should pass false (default).
    /// </param>
    public static bool IsAllowedStorageItem(Item item, HashSet<Submarine> allowedSubs, bool allowZeroCondition = false)
    {
        if (item == null || item.Removed || item.Prefab == null) { return false; }
        if (!allowZeroCondition && item.ConditionPercentage <= 0f) { return false; }
        if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { return false; }
        if (item.Illegitimate || item.HasBallastFloraInHull) { return false; }
        if (AutoBuildEntry.IsForbiddenPrefabId(item.Prefab.Identifier.Value)) { return false; }
        if (Item.DeconstructItems.Contains(item)) { return false; }
        if (!LoadoutHelpers.HasUnattachedPickable(item)) { return false; }

        Entity? rootOwner = item.GetRootInventoryOwner();
        if (rootOwner is Character) { return false; }

        if (rootOwner is Item rootItem)
        {
            if (rootItem.Removed || rootItem.Submarine == null || !allowedSubs.Contains(rootItem.Submarine))
            {
                return false;
            }
        }

        for (Item? container = item.Container; container != null; container = container.Container)
        {
            if (container.IsClaimedByBallastFlora) { return false; }
            if (IsDisallowedStorageContainer(container)) { return false; }
        }

        return true;
    }

    public static bool IsAllowedIngredientItem(
        Item item,
        Character bot,
        Fabricator? targetFabricator,
        HashSet<Submarine> allowedSubs,
        bool allowZeroCondition = false) =>
        IsAllowedIngredientItem(
            item,
            bot,
            targetFabricator,
            targetFabInventories: null,
            allowedSubs,
            enemyHulls: null,
            allowZeroCondition);

    public static bool IsAllowedIngredientItem(
        Item item,
        Character bot,
        Fabricator? targetFabricator,
        HashSet<Inventory>? targetFabInventories,
        HashSet<Submarine> allowedSubs,
        HashSet<Hull>? enemyHulls,
        bool allowZeroCondition = false)
    {
        if (item == null || item.Removed || item.Prefab == null) { return false; }
        // Allow 0% items: recycle recipes require spent/near-spent inputs (fuel rods, tanks, ammo).
        // Condition ranges are enforced later via RecipeRequirementSnapshot / IsConditionSuitable.
        if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { return false; }
        if (item.Illegitimate || item.HasBallastFloraInHull) { return false; }
        if (AutoBuildEntry.IsForbiddenPrefabId(item.Prefab.Identifier.Value)) { return false; }
        if (Item.DeconstructItems.Contains(item)) { return false; }
        if (!LoadoutHelpers.HasUnattachedPickable(item)) { return false; }
        if (!item.HasAccess(bot)) { return false; }
        if (item.ParentInventory?.Locked == true) { return false; }

        Entity? rootOwner = item.GetRootInventoryOwner();
        if (rootOwner is Character) { return false; }

        Hull? hull = (rootOwner as Item)?.CurrentHull ?? item.CurrentHull;
        if (enemyHulls != null)
        {
            if (hull != null && enemyHulls.Contains(hull)) { return false; }
        }
        else if (LoadoutHelpers.HullHasEnemy(hull, bot))
        {
            return false;
        }

        bool inTargetFabOrLinked = targetFabInventories != null
            ? item.ParentInventory != null && targetFabInventories.Contains(item.ParentInventory)
            : IsInFabricatorInputOrLinked(item, targetFabricator);
        if (inTargetFabOrLinked &&
            targetFabricator != null &&
            item.ParentInventory == targetFabricator.InputContainer?.Inventory &&
            !IsFabricatorInputSourceUsable(targetFabricator))
        {
            inTargetFabOrLinked = false;
        }
        bool inDeconstructorOutput = IsInOnboardDeconstructorOutput(item, allowedSubs);

        if (!inTargetFabOrLinked && !inDeconstructorOutput)
        {
            for (Item? container = item.Container; container != null; container = container.Container)
            {
                if (!container.HasAccess(bot)) { return false; }
                if (container.ParentInventory?.Locked == true) { return false; }
                if (container.HasTag(Tags.DontTakeItems) || container.HasTag(Tags.DontTakeItemsUnlessEmergency)) { return false; }
                if (container.IsClaimedByBallastFlora) { return false; }

                // Allow retrieving completely empty spent shells (0% fuel rods in a reactor,
                // 0% ammo boxes in a turret loader, 0% welding fuel tanks in an unowned tool,
                // 0% magazines in an unowned gun) for recycle/refill recipes, while never pulling
                // items out of crafting/research machines.
                bool isSpentShellInDevice = allowZeroCondition &&
                    item.ConditionPercentage <= 0f &&
                    !IsCraftingMachineContainer(container);

                if (!isSpentShellInDevice && IsDisallowedStorageContainer(container)) { return false; }
            }
        }
        else
        {
            for (Item? container = item.Container; container != null; container = container.Container)
            {
                if (!container.HasAccess(bot)) { return false; }
                if (container.ParentInventory?.Locked == true) { return false; }
                if (container.IsClaimedByBallastFlora) { return false; }
            }
        }

        if (LoadoutHelpers.IsHullHazardous(hull, bot))
        {
            return false;
        }

        return true;
    }

    private static bool IsFabricatorInputSourceUsable(Fabricator fab) =>
        !fab.IsActive &&
        fab.InputContainer?.Inventory?.Locked != true &&
        !IsSelectedByPlayer(fab.Item);

    /// <summary>
    /// Resolves the ingredient inventory exposed by a linked entity on a fabricator,
    /// matching Barotrauma's <c>Fabricator.RefreshAvailableIngredients</c>: when linked
    /// to a <see cref="Deconstructor"/>, uses <see cref="Deconstructor.OutputContainer"/>
    /// instead of its first container (<see cref="Deconstructor.InputContainer"/>).
    /// </summary>
    public static bool TryGetLinkedFabricatorIngredientInventory(Item linkedItem, out Inventory? inventory)
    {
        var deconstructor = linkedItem.GetComponent<Deconstructor>();
        ItemContainer? container = deconstructor != null
            ? deconstructor.OutputContainer
            : linkedItem.GetComponent<ItemContainer>();
        inventory = container?.Inventory;
        return inventory != null;
    }

    public static HashSet<Inventory> BuildFabricatorInputAndLinkedInventories(Fabricator? fabricator)
    {
        var result = new HashSet<Inventory>();
        if (fabricator == null) { return result; }
        if (fabricator.InputContainer?.Inventory != null)
        {
            result.Add(fabricator.InputContainer.Inventory);
        }

        foreach (MapEntity linked in fabricator.Item.linkedTo)
        {
            if (linked is Item linkedItem &&
                TryGetLinkedFabricatorIngredientInventory(linkedItem, out var inv))
            {
                result.Add(inv!);
            }
        }
        return result;
    }

    public static bool IsInFabricatorInputOrLinked(Item item, Fabricator? fabricator)
    {
        if (item == null || fabricator == null || item.ParentInventory == null) { return false; }
        if (item.ParentInventory == fabricator.InputContainer?.Inventory) { return true; }

        foreach (MapEntity linked in fabricator.Item.linkedTo)
        {
            if (linked is Item linkedItem &&
                TryGetLinkedFabricatorIngredientInventory(linkedItem, out var inv) &&
                item.ParentInventory == inv)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsInOnboardDeconstructorOutput(Item item, HashSet<Submarine> allowedSubs)
    {
        if (item?.ParentInventory?.Owner is not Item containerItem) { return false; }
        if (containerItem.Submarine == null || !allowedSubs.Contains(containerItem.Submarine)) { return false; }
        var decon = containerItem.GetComponent<Deconstructor>();
        return decon != null && !decon.DeconstructItemsSimultaneously && item.ParentInventory == decon.OutputContainer?.Inventory;
    }

    /// <summary>
    /// Returns false only when deconstruction would destroy recoverable contained loot
    /// (e.g. a filled crate with <c>RemoveContainedItemsOnDeconstruct</c>).
    /// Internal hidden payloads such as a fuel rod's <c>nucleargunbolt</c> are intentionally
    /// wiped by vanilla and must not block recycling.
    /// </summary>
    public static bool CanSafelyDeconstructItem(Item item)
    {
        if (item == null || item.Removed) { return false; }
        if (item.OwnInventory == null || item.OwnInventory.IsEmpty()) { return true; }

        var components = item.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is not ItemContainer container ||
                container.Inventory == null ||
                !container.RemoveContainedItemsOnDeconstruct)
            {
                continue;
            }

            foreach (Item contained in container.Inventory.AllItems)
            {
                if (contained == null || contained.Removed) { continue; }
                if (IsInternalDeconstructPayload(contained)) { continue; }
                return false;
            }
        }

        return true;
    }

    private static bool IsInternalDeconstructPayload(Item contained)
    {
        if (contained.NonInteractable || contained.IsHidden || contained.Prefab.HideInMenus)
        {
            return true;
        }

        var pickable = contained.GetComponent<Pickable>();
        return pickable == null || !pickable.CanBePicked;
    }

    public static void BuildEquippedCountsByPrefab(
        CharacterTeamType team,
        double nowSeconds,
        Dictionary<Identifier, int> destination)
    {
        destination.Clear();
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c == null || c.Removed || c.IsDead || c.TeamID != team || c.Inventory == null) { continue; }
            foreach (var item in c.Inventory.FindAllItems(recursive: true))
            {
                if (item != null && !item.Removed && item.ConditionPercentage > 0f &&
                    item.Prefab != null &&
                    !AutoBuildCoordinator.Reservations.IsItemReservedByAnyJob(item.ID, nowSeconds))
                {
                    var id = item.Prefab.Identifier;
                    destination[id] = destination.TryGetValue(id, out int prev) ? prev + 1 : 1;
                }
            }
        }
    }

    public static void CollectEnemyHullsForTeam(CharacterTeamType team, HashSet<Hull> destination)
    {
        destination.Clear();
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c == null || c.Removed || c.IsDead || c.IsUnconscious || c.IsHandcuffed) { continue; }
            var hull = c.CurrentHull;
            if (hull == null) { continue; }
            if (c.TeamID != team && !Character.IsOnFriendlyTeam(team, c.TeamID))
            {
                destination.Add(hull);
            }
        }
    }

    public static int CountEquippedByLivingCrew(Identifier prefabId, CharacterTeamType team, double? nowSeconds = null)
    {
        double now = nowSeconds ?? Timing.TotalTimeUnpaused;
        int count = 0;
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c == null || c.Removed || c.IsDead || c.TeamID != team || c.Inventory == null) { continue; }
            foreach (var item in c.Inventory.FindAllItems(recursive: true))
            {
                if (item != null && !item.Removed && item.ConditionPercentage > 0f &&
                    item.Prefab.Identifier == prefabId &&
                    !AutoBuildCoordinator.Reservations.IsItemReservedByAnyJob(item.ID, now))
                {
                    count++;
                }
            }
        }
        return count;
    }

    public static bool IsSelectedByPlayer(Item machineItem)
    {
        if (machineItem == null || machineItem.Removed) { return false; }

#if CLIENT
        if (Character.Controlled != null && !Character.Controlled.Removed && !Character.Controlled.IsDead &&
            Character.Controlled.SelectedItem == machineItem)
        {
            return true;
        }
#endif

        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c == null || c.Removed || c.IsDead || c.IsBot) { continue; }
            if (c.SelectedItem == machineItem)
            {
                return true;
            }
        }
        return false;
    }

    public static List<Fabricator> FindOnboardFabricators(HashSet<Submarine> allowedSubs)
    {
        var list = new List<Fabricator>();
        if (allowedSubs.Count == 0) { return list; }

        // Fabricators always have OwnInventories (InputContainer/OutputContainer), so Item.ContainerItems
        // avoids scanning thousands of wires, lights, walls, tools, and consumables in Item.ItemList.
        var containers = Item.ContainerItems;
        for (int i = 0; i < containers.Count; i++)
        {
            var item = containers[i];
            if (item == null || item.Removed || item.Condition <= 0f || item.IsClaimedByBallastFlora) { continue; }
            if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
            var fab = item.GetComponent<Fabricator>();
            if (fab == null || fab.InputContainer == null || fab.OutputContainer == null) { continue; }
            if (item.CurrentHull == null || item.CurrentHull.FireCount > 0 || item.CurrentHull.LethalPressure > 0f) { continue; }
            list.Add(fab);
        }

        return list;
    }

    public static List<Deconstructor> FindOnboardNormalDeconstructors(HashSet<Submarine> allowedSubs)
    {
        var list = new List<Deconstructor>();
        if (allowedSubs.Count == 0) { return list; }

        // Deconstructors always have OwnInventories, so scan Item.ContainerItems instead of Item.ItemList.
        var containers = Item.ContainerItems;
        for (int i = 0; i < containers.Count; i++)
        {
            var item = containers[i];
            if (item == null || item.Removed || item.Condition <= 0f || item.IsClaimedByBallastFlora) { continue; }
            if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
            var decon = item.GetComponent<Deconstructor>();
            if (decon == null || decon.DeconstructItemsSimultaneously || decon.InputContainer == null || decon.OutputContainer == null) { continue; }
            if (item.CurrentHull == null || item.CurrentHull.FireCount > 0 || item.CurrentHull.LethalPressure > 0f) { continue; }
            list.Add(decon);
        }

        return list;
    }

    public static bool IsSubmarineBotEligible(Character? bot, HashSet<Submarine> allowedSubs, CharacterTeamType team = CharacterTeamType.Team1)
    {
        if (!IsCrewBotCandidate(bot)) { return false; }
        if (bot!.IsUnconscious || bot.Stun > 0f || bot.IsRagdolled || bot.IsHandcuffed) { return false; }
        return bot.Submarine != null && allowedSubs.Contains(bot.Submarine);
    }

    /// <summary>
    /// Living human crew bot that can be ranked as a builder even when temporarily off-sub / stunned.
    /// Excludes permanently unavailable bots (dead, removed, player-controlled).
    /// </summary>
    public static bool IsCrewBotCandidate(Character? bot)
    {
        if (bot == null || bot.Removed || !bot.IsBot || bot.IsDead || bot.IsPlayer) { return false; }
        if (bot.AIController is not HumanAIController) { return false; }
#if CLIENT
        if (Character.Controlled == bot) { return false; }
#endif
        var crewManager = GameMain.GameSession?.CrewManager;
        if (crewManager != null)
        {
            if (bot.Info == null) { return false; }
            bool inCrew = false;
            foreach (var info in crewManager.GetCharacterInfos())
            {
                if (info == bot.Info)
                {
                    inCrew = true;
                    break;
                }
            }
            if (!inCrew) { return false; }
#if CLIENT
            bool inClientCrew = false;
            foreach (var c in crewManager.GetCharacters())
            {
                if (c == bot)
                {
                    inClientCrew = true;
                    break;
                }
            }
            if (!inClientCrew) { return false; }
#endif
        }
        return bot.TeamID == CharacterTeamType.Team1;
    }

    public static bool IsPermanentlyUnavailable(Character? bot) =>
        bot == null || bot.Removed || bot.IsDead || bot.IsPlayer || !bot.IsBot;

    /// <summary>
    /// Refreshes the cached per-turret threat state every 0.5 s so <see cref="IsTurretIdleAndSafe"/>
    /// and <c>AutoBuildObjective.GetPriority()</c> stay strictly O(1).
    /// </summary>
    public static bool RefreshTurretThreats(HashSet<Submarine> allowedSubs, CharacterTeamType team = CharacterTeamType.Team1)
    {
        bool enemiesAboard = false;
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c == null || c.Removed || c.IsDead || c.IsUnconscious || c.IsHandcuffed) { continue; }
            if (c.Submarine != null && allowedSubs.Contains(c.Submarine) && c.TeamID != team &&
                !Character.IsOnFriendlyTeam(team, c.TeamID))
            {
                enemiesAboard = true;
                break;
            }
        }

        var newMap = ScratchThreatMap;
        newMap.Clear();
        if (allowedSubs.Count > 0)
        {
            var turrets = GetOrRefreshOnboardTurrets(allowedSubs);
            for (int i = 0; i < turrets.Count; i++)
            {
                var (item, turret) = turrets[i];
                if (item == null || item.Removed || item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }

                float range = Math.Max(turret.AIRange, 2500f);
                float rangeSq = range * range;
                Vector2 turretPos = item.WorldPosition;
                bool threatened = enemiesAboard || turret.IsReloading || FabricatorAccess.HasCurrentTarget(turret) || FabricatorAccess.IsTurretCharging(turret);

                if (!threatened)
                {
                    for (int cIdx = 0; cIdx < chars.Count; cIdx++)
                    {
                        var other = chars[cIdx];
                        if (other == null || other.Removed || other.IsDead || other.IsUnconscious) { continue; }
                        if (other.TeamID == team || Character.IsOnFriendlyTeam(team, other.TeamID)) { continue; }
                        if (Vector2.DistanceSquared(turretPos, other.WorldPosition) <= rangeSq)
                        {
                            threatened = true;
                            break;
                        }
                    }
                }

                if (!threatened && Submarine.Loaded != null)
                {
                    foreach (var sub in Submarine.Loaded)
                    {
                        if (sub == null || sub.Removed || allowedSubs.Contains(sub) || sub.Info.IsOutpost) { continue; }
                        if (Character.IsOnFriendlyTeam(team, sub.TeamID)) { continue; }
                        if (Vector2.DistanceSquared(turretPos, sub.WorldPosition) <= (range + 1500f) * (range + 1500f))
                        {
                            threatened = true;
                            break;
                        }
                    }
                }

                newMap[item.ID] = threatened;
            }
        }

        bool anyChanged;
        lock (ThreatLock)
        {
            anyChanged = _anyEnemiesAboard != enemiesAboard || newMap.Count != TurretThreatenedByItemId.Count;
            if (!anyChanged)
            {
                foreach (var kvp in newMap)
                {
                    if (!TurretThreatenedByItemId.TryGetValue(kvp.Key, out bool prev) || prev != kvp.Value)
                    {
                        anyChanged = true;
                        break;
                    }
                }
            }

            _anyEnemiesAboard = enemiesAboard;
            TurretThreatenedByItemId.Clear();
            foreach (var kvp in newMap)
            {
                TurretThreatenedByItemId[kvp.Key] = kvp.Value;
            }
        }

        return anyChanged;
    }

    private static List<(Item Item, Turret Turret)> GetOrRefreshOnboardTurrets(HashSet<Submarine> allowedSubs)
    {
        lock (ThreatLock)
        {
            bool needsRefresh = !_turretCacheValid || CachedTurretSubs.Count != allowedSubs.Count;
            if (!needsRefresh)
            {
                foreach (var sub in allowedSubs)
                {
                    if (!CachedTurretSubs.Contains(sub))
                    {
                        needsRefresh = true;
                        break;
                    }
                }
            }

            if (!needsRefresh)
            {
                for (int i = 0; i < CachedOnboardTurrets.Count; i++)
                {
                    var item = CachedOnboardTurrets[i].Item;
                    if (item == null || item.Removed || item.Submarine == null || !allowedSubs.Contains(item.Submarine))
                    {
                        needsRefresh = true;
                        break;
                    }
                }
            }

            if (needsRefresh)
            {
                CachedOnboardTurrets.Clear();
                CachedTurretSubs.Clear();
                foreach (var sub in allowedSubs)
                {
                    CachedTurretSubs.Add(sub);
                }

                var items = Item.ItemList;
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    if (item == null || item.Removed || item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
                    var turret = item.GetComponent<Turret>();
                    if (turret != null)
                    {
                        CachedOnboardTurrets.Add((item, turret));
                    }
                }

                _turretCacheValid = true;
            }

            return CachedOnboardTurrets;
        }
    }

    public static bool IsTurretIdleAndSafe(Turret? turret)
    {
        if (turret == null || turret.Item == null || turret.Item.Removed) { return false; }
        if (turret.IsReloading || FabricatorAccess.IsTurretCharging(turret) || FabricatorAccess.HasCurrentTarget(turret))
        {
            return false;
        }

        lock (ThreatLock)
        {
            if (_anyEnemiesAboard) { return false; }
            return TurretThreatenedByItemId.TryGetValue(turret.Item.ID, out bool threatened) && !threatened;
        }
    }

    /// <summary>
    /// True when an Operate Reactor (Power up) order is safe to interrupt for Auto-build —
    /// automatic or manual panel control. Requires the reactor already powered and no active
    /// fuel-contain / repair sub-objective (pathing GoTo is ignored). Shutdown, melt-down,
    /// unpowered startups, and broken reactors stay blocking.
    /// </summary>
    public static bool IsReactorOperatePreemptable(AIObjectiveOperateItem? objective, ReactorBase? reactor)
    {
        if (objective == null || reactor == null || reactor.Item == null || reactor.Item.Removed)
        {
            return false;
        }

        if (objective.Option == "shutdown" || objective.Option == "blowup")
        {
            return false;
        }

        // Must already be powered; otherwise the bot still needs to finish Power up.
        if (!reactor.PowerOn || reactor.Item.Condition <= 0f)
        {
            return false;
        }

        foreach (var sub in objective.SubObjectives)
        {
            if (sub == null || sub.IsCompleted || sub.Abandon) { continue; }
            // Pathing to the panel is fine to interrupt; fuel swaps / repairs are not.
            if (sub is AIObjectiveGoTo or AIObjectiveGetItem) { continue; }
            if (sub is AIObjectiveContainItem or AIObjectiveRepairItem)
            {
                return false;
            }
            // Unknown sub-objective: treat as real work.
            return false;
        }

        return true;
    }

    private static readonly object ReactorRestoreLock = new();
    // BotId -> reactor Item.ID that should return to manual (AutoTemp off) after the craft.
    private static readonly Dictionary<ushort, ushort> PendingReactorManualRestore = new();

    public static bool HasPendingReactorManualRestore
    {
        get
        {
            lock (ReactorRestoreLock)
            {
                return PendingReactorManualRestore.Count > 0;
            }
        }
    }

    /// <summary>
    /// Vanilla turns AutoTemp on when an AI leaves the reactor only if they deselect while still
    /// in interact range. Auto-build walks them across the sub, so flip AutoTemp on explicitly
    /// when preempting Operate Reactor. Remember to restore manual when they reselect the panel —
    /// vanilla <c>CrewAIOperate</c> can delay that behind its AI update timer / fuel checks.
    /// </summary>
    public static void EnsureReactorAutoTempWhenLeavingForCraft(Character bot)
    {
        if (bot?.AIController is not HumanAIController hai) { return; }

        ReactorBase? reactor = null;
        if (hai.ObjectiveManager.CurrentOrder is AIObjectiveOperateItem orderOp &&
            orderOp.Component is ReactorBase orderReactor &&
            IsReactorOperatePreemptable(orderOp, orderReactor))
        {
            reactor = orderReactor;
        }
        else
        {
            var orders = hai.ObjectiveManager.CurrentOrders;
            for (int i = 0; i < orders.Count; i++)
            {
                if (orders[i].Objective is AIObjectiveOperateItem slotOp &&
                    slotOp.Component is ReactorBase slotReactor &&
                    IsReactorOperatePreemptable(slotOp, slotReactor))
                {
                    reactor = slotReactor;
                    break;
                }
            }
        }

        if (reactor == null && bot.SelectedItem?.GetComponent<ReactorBase>() is { } selectedReactor)
        {
            reactor = selectedReactor;
        }

        if (reactor == null || reactor.Item == null || reactor.Item.Removed) { return; }

        if (!reactor.AutoTemp)
        {
            reactor.AutoTemp = true;
            lock (ReactorRestoreLock)
            {
                PendingReactorManualRestore[bot.ID] = reactor.Item.ID;
            }
        }

        if (bot.SelectedItem == reactor.Item)
        {
            bot.SelectedItem = null;
        }
    }

    /// <summary>
    /// After Auto-build, when the bot reselects the reactor they left on manual, restore AutoTemp off.
    /// </summary>
    public static void TryRestoreReactorManualControl(Character bot)
    {
        if (bot == null || bot.Removed) { return; }

        ushort reactorItemId;
        lock (ReactorRestoreLock)
        {
            if (!PendingReactorManualRestore.TryGetValue(bot.ID, out reactorItemId))
            {
                return;
            }
        }

        if (bot.SelectedItem == null || bot.SelectedItem.ID != reactorItemId)
        {
            return;
        }

        var reactor = bot.SelectedItem.GetComponent<ReactorBase>();
        if (reactor == null || reactor.Item == null || reactor.Item.Removed)
        {
            lock (ReactorRestoreLock)
            {
                PendingReactorManualRestore.Remove(bot.ID);
            }
            return;
        }

        // Still on Operate Reactor for this panel — put them back on manual.
        if (bot.AIController is HumanAIController hai &&
            hai.ObjectiveManager.CurrentOrder is AIObjectiveOperateItem op &&
            op.Component == reactor &&
            op.Option != "shutdown" &&
            op.Option != "blowup")
        {
            reactor.AutoTemp = false;
        }

        lock (ReactorRestoreLock)
        {
            PendingReactorManualRestore.Remove(bot.ID);
        }
    }

    public static void ClearReactorManualRestore(ushort? botId = null)
    {
        lock (ReactorRestoreLock)
        {
            if (!botId.HasValue)
            {
                PendingReactorManualRestore.Clear();
            }
            else
            {
                PendingReactorManualRestore.Remove(botId.Value);
            }
        }
    }

    private static bool IsCraftingMachineContainer(Item container)
    {
        var comps = container.Components;
        for (int i = 0; i < comps.Count; i++)
        {
            var comp = comps[i];
            if (comp is Fabricator or Deconstructor)
            {
                return true;
            }

            string name = comp.GetType().Name;
            if (string.Equals(name, "ResearchStation", StringComparison.Ordinal) ||
                string.Equals(name, "GeneticResearchStation", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsDisallowedStorageContainer(Item container) =>
        LoadoutHelpers.IsDisallowedContainerDevice(container);
}
