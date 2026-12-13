using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Core.AutoBuild;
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

    private static readonly object CacheLock = new();
    private static readonly Dictionary<Identifier, PrefabCapabilities> PrefabCache = new();

    private static readonly object ThreatLock = new();
    private static readonly Dictionary<ushort, bool> TurretThreatenedByItemId = new();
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
        }
        lock (ThreatLock)
        {
            TurretThreatenedByItemId.Clear();
            _anyEnemiesAboard = false;
        }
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
        bool eligible = isPickable && (isCraftable || canNormalDeconstruct);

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

    public static FabricationRecipe? FindRecipeForFabricator(
        ItemPrefab prefab,
        Fabricator fabricator,
        Character? checker,
        out bool recipeLocked)
    {
        CollectRecipesForFabricator(prefab, fabricator, checker, out var unlocked, out recipeLocked);
        // First unlocked match (declaration order) — callers that want recycle preference
        // should use SelectPreferredRecipe with an ingredient-availability check.
        return unlocked.Count > 0 ? unlocked[0] : null;
    }

    /// <summary>
    /// Collects unlocked recipes for <paramref name="prefab"/> on <paramref name="fabricator"/>.
    /// Sets <paramref name="recipeLocked"/> when only locked (RequiresRecipe) candidates exist.
    /// </summary>
    public static void CollectRecipesForFabricator(
        ItemPrefab prefab,
        Fabricator fabricator,
        Character? checker,
        out List<FabricationRecipe> unlocked,
        out bool recipeLocked)
    {
        unlocked = new List<FabricationRecipe>();
        recipeLocked = false;
        if (prefab == null || fabricator == null) { return; }

        var recipes = FabricatorAccess.GetRecipes(fabricator);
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
    /// True when the recipe consumes a damaged/spent copy of its own target
    /// (vanilla <c>displayname="recycleitem"</c> crafts: fuel rods, welding fuel, ammo boxes, etc.).
    /// </summary>
    public static bool IsRecycleRecipe(FabricationRecipe? recipe)
    {
        if (recipe == null) { return false; }

        var targetId = recipe.TargetItemPrefabIdentifier;
        for (int i = 0; i < recipe.RequiredItems.Length; i++)
        {
            var req = recipe.RequiredItems[i];
            if (req.MaxCondition >= 1f - 1e-4f) { continue; }

            if (req is FabricationRecipe.RequiredItemByIdentifier byId &&
                byId.ItemPrefabIdentifier == targetId)
            {
                return true;
            }

            foreach (var p in req.ItemPrefabs)
            {
                if (p != null && p.Identifier == targetId)
                {
                    return true;
                }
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

    public static List<RecipeRequirementSnapshot> BuildRequirementSnapshots(FabricationRecipe recipe)
    {
        var requirements = new List<RecipeRequirementSnapshot>();
        if (recipe == null) { return requirements; }

        foreach (var req in recipe.RequiredItems)
        {
            var acceptable = req.ItemPrefabs.Select(p => p.Identifier.Value.ToLowerInvariant()).ToList();
            string label = req.ItemPrefabs.FirstOrDefault()?.Name.Value ?? acceptable.FirstOrDefault() ?? "?";
            requirements.Add(new RecipeRequirementSnapshot(
                acceptable,
                req.Amount,
                req.MinCondition,
                req.MaxCondition,
                req.UseCondition,
                label));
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

        float floatQuality = bot.GetStatValue(StatTypes.IncreaseFabricationQuality, includeSaved: false);
        foreach (var tag in recipe.TargetItem.Tags)
        {
            floatQuality += bot.Info.GetSavedStatValue(StatTypes.IncreaseFabricationQuality, tag);
        }
        if (!recipe.TargetItem.Tags.Contains(recipe.TargetItem.Identifier))
        {
            floatQuality += bot.Info.GetSavedStatValue(StatTypes.IncreaseFabricationQuality, recipe.TargetItem.Identifier);
        }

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

    public static int EstimateFabricationOutputAmount(FabricationRecipe recipe, Character bot)
    {
        if (recipe == null || bot == null) { return 1; }
        int amount = Math.Max(1, recipe.Amount);
        int bonus = 0;

        foreach (var talent in bot.CharacterTalents)
        {
            var el = talent.Prefab?.ConfigElement;
            if (el == null) { continue; }
            string raw = el.ToString();
            if (raw.Contains("OnItemFabricatedAmount", StringComparison.OrdinalIgnoreCase))
            {
                bonus++;
            }
        }

        foreach (var crew in Character.GetFriendlyCrew(bot))
        {
            if (crew == null || crew.Removed) { continue; }
            foreach (var talent in crew.CharacterTalents)
            {
                var el = talent.Prefab?.ConfigElement;
                if (el == null) { continue; }
                string raw = el.ToString();
                if (raw.Contains("OnAllyItemFabricatedAmount", StringComparison.OrdinalIgnoreCase))
                {
                    bonus++;
                }
            }
        }

        return amount + bonus;
    }

    public static float ComputeDeconstructorBonusScore(ItemPrefab prefab, Character bot)
    {
        if (bot == null || bot.Removed || prefab == null) { return 0f; }

        float score = 0f;
        foreach (var talent in bot.CharacterTalents)
        {
            var el = talent.Prefab?.ConfigElement;
            if (el == null) { continue; }
            string raw = el.ToString();
            if (raw.Contains("OnItemDeconstructedMaterial", StringComparison.OrdinalIgnoreCase))
            {
                score += 1f;
            }
            else if (raw.Contains("OnItemDeconstructed", StringComparison.OrdinalIgnoreCase))
            {
                score += 0.25f;
            }
        }

        return score;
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
        hc.Add((int)Math.Round(bot.GetStatValue(StatTypes.IncreaseFabricationQuality, includeSaved: false) * 100f));
        return hc.ToHashCode();
    }

    public static HashSet<Submarine> GetAllowedSubmarines(CharacterTeamType team = CharacterTeamType.Team1)
    {
        var result = new HashSet<Submarine>();
        Submarine? root = null;

        if (Submarine.MainSub != null &&
            !Submarine.MainSub.Info.IsOutpost &&
            Submarine.MainSub.TeamID == team)
        {
            root = Submarine.MainSub;
        }
        else if (Submarine.MainSubs != null)
        {
            root = Submarine.MainSubs.FirstOrDefault(s =>
                s != null && !s.Info.IsOutpost && s.Info.IsPlayer && s.TeamID == team);
        }

        if (root == null) { return result; }

        result.Add(root);
        foreach (var connected in root.GetConnectedSubs())
        {
            if (connected != null &&
                !connected.Info.IsOutpost &&
                connected.Info.IsPlayer &&
                connected.TeamID == team)
            {
                result.Add(connected);
            }
        }

        return result;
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
        if (item.GetComponents<Pickable>().All(p => !p.CanBePicked || p.IsAttached)) { return false; }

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
        HashSet<Submarine> allowedSubs)
    {
        if (item == null || item.Removed || item.Prefab == null) { return false; }
        // Allow 0% items: recycle recipes require spent/near-spent inputs (fuel rods, tanks, ammo).
        // Condition ranges are enforced later via RecipeRequirementSnapshot / IsConditionSuitable.
        if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { return false; }
        if (item.Illegitimate || item.HasBallastFloraInHull) { return false; }
        if (AutoBuildEntry.IsForbiddenPrefabId(item.Prefab.Identifier.Value)) { return false; }
        if (Item.DeconstructItems.Contains(item)) { return false; }
        if (item.GetComponents<Pickable>().All(p => !p.CanBePicked || p.IsAttached)) { return false; }
        if (!item.HasAccess(bot)) { return false; }

        Entity? rootOwner = item.GetRootInventoryOwner();
        if (rootOwner is Character) { return false; }

        bool inTargetFabOrLinked = IsInFabricatorInputOrLinked(item, targetFabricator);
        bool inDeconstructorOutput = IsInOnboardDeconstructorOutput(item, allowedSubs);

        if (!inTargetFabOrLinked && !inDeconstructorOutput)
        {
            for (Item? container = item.Container; container != null; container = container.Container)
            {
                if (!container.HasAccess(bot)) { return false; }
                if (container.HasTag(Tags.DontTakeItems) || container.HasTag(Tags.DontTakeItemsUnlessEmergency)) { return false; }
                if (container.IsClaimedByBallastFlora) { return false; }
                if (IsDisallowedStorageContainer(container)) { return false; }
            }
        }
        else
        {
            for (Item? container = item.Container; container != null; container = container.Container)
            {
                if (!container.HasAccess(bot)) { return false; }
                if (container.IsClaimedByBallastFlora) { return false; }
            }
        }

        Hull? hull = (rootOwner as Item)?.CurrentHull ?? item.CurrentHull;
        if (LoadoutHelpers.IsHullHazardous(hull, bot) || LoadoutHelpers.HullHasEnemy(hull, bot))
        {
            return false;
        }

        return true;
    }

    public static bool IsInFabricatorInputOrLinked(Item item, Fabricator? fabricator)
    {
        if (item == null || fabricator == null || item.ParentInventory == null) { return false; }
        if (item.ParentInventory == fabricator.InputContainer?.Inventory) { return true; }

        foreach (MapEntity linked in fabricator.Item.linkedTo)
        {
            if (linked is Item linkedItem &&
                linkedItem.GetComponent<ItemContainer>() is { } container &&
                item.ParentInventory == container.Inventory)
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

        foreach (var container in item.GetComponents<ItemContainer>())
        {
            if (container?.Inventory == null || !container.RemoveContainedItemsOnDeconstruct)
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

        var items = Item.ItemList;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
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

        var items = Item.ItemList;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null || item.Removed || item.Condition <= 0f || item.IsClaimedByBallastFlora) { continue; }
            if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
            var decon = item.GetComponent<Deconstructor>();
            if (decon == null || decon.DeconstructItemsSimultaneously || decon.InputContainer == null) { continue; }
            if (item.CurrentHull == null || item.CurrentHull.FireCount > 0 || item.CurrentHull.LethalPressure > 0f) { continue; }
            list.Add(decon);
        }
        return list;
    }

    public static bool IsSubmarineBotEligible(Character? bot, HashSet<Submarine> allowedSubs)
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

        var newMap = new Dictionary<ushort, bool>();
        if (allowedSubs.Count > 0)
        {
            var items = Item.ItemList;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || item.Removed || item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
                var turret = item.GetComponent<Turret>();
                if (turret == null) { continue; }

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

    private static readonly HashSet<string> DisallowedComponentTypeNames = new(StringComparer.Ordinal)
    {
        "Fabricator",
        "Deconstructor",
        "ResearchStation",
        "GeneticResearchStation",
        "Reactor",
        "Turret",
        "RangedWeapon",
        "MeleeWeapon",
        "RepairTool",
        "LightComponent",
        "Sonar",
        "StatusHUD"
    };

    private static bool IsDisallowedStorageContainer(Item container)
    {
        if (container.HasTag(Tags.DivingGear) ||
            container.HasTag(Tags.HeavyDivingGear) ||
            container.HasTag(Tags.LightDivingGear) ||
            container.HasTag("turretammosource".ToIdentifier()))
        {
            return true;
        }

        foreach (var comp in container.Components)
        {
            if (DisallowedComponentTypeNames.Contains(comp.GetType().Name))
            {
                return true;
            }
        }

        return false;
    }
}
