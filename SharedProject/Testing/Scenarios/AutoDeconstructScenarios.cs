#if DEBUG
using Barotrauma;
using Barotrauma.Items.Components;
using ImprovedBots.AutoDeconstruct;
using ImprovedBots.Core.Common;
using ImprovedBots.Scheduling;

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Live in-game integration tests for the Auto Deconstruct feature.
/// </summary>
internal static class AutoDeconstructScenarios
{
    private const string DeconstructorSub = "Humpback";

    public static void Register()
    {
        GameTestRegistry.Register(new GameTest
        {
            Name = "autodeconstruct.empty_ammo_box",
            Description = "When enabled, empty ammo boxes are auto-marked for deconstruction (for vanilla cleanup/deconstruct bots) while full ammo boxes remain unmarked.",
            TimeoutSeconds = 45f,
            RequiredSub = DeconstructorSub,
            Run = DeconstructEmptyAmmoBox
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autodeconstruct.delivery_crate",
            Description = "When enabled, empty delivery crates are auto-marked for deconstruction (for vanilla cleanup/deconstruct bots) while non-empty and cargo mission crates remain unmarked.",
            TimeoutSeconds = 45f,
            RequiredSub = DeconstructorSub,
            Run = DeconstructDeliveryCrate
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autodeconstruct.store_crate",
            Description = "When enabled, store-delivered crates are auto-marked for deconstruction even while non-empty, preserving their contents, while regular non-empty storage crates remain unmarked.",
            TimeoutSeconds = 45f,
            RequiredSub = DeconstructorSub,
            Run = DeconstructStoreCrate
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autodeconstruct.excluded_crate",
            Description = "When a delivery crate type is excluded in Auto-Deconstruct settings, it is never auto-marked or deconstructed while allowed crate types are processed normally; Sarissa items are excluded by default.",
            TimeoutSeconds = 45f,
            RequiredSub = DeconstructorSub,
            Run = DeconstructExcludedCrate
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autodeconstruct.excluded_ammo_box",
            Description = "When an empty ammo box type is excluded in Auto-Deconstruct settings, it is never auto-marked or deconstructed while allowed empty ammo box types are processed normally.",
            TimeoutSeconds = 45f,
            RequiredSub = DeconstructorSub,
            Run = DeconstructExcludedAmmoBox
        });
    }

    private static IEnumerable<GameTestWait?> DeconstructEmptyAmmoBox(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var decon = FindDeconstructor(ctx, sub);
        var spawnHull = decon.Item.CurrentHull ?? Hull.HullList.Find(h => h.Submarine == sub);
        ctx.Assert(spawnHull != null, "No hull found near deconstructor.");

        var getBot = ctx.SpawnCrewBot("AutoDeconAmmoBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");

        var emptyBoxRef = ctx.SpawnItem("coilgunammobox", spawnHull.WorldPosition);
        var fullBoxRef = ctx.SpawnItem("coilgunammobox", spawnHull.WorldPosition);
        yield return GameTestWait.Until(() => emptyBoxRef.IsSpawned && fullBoxRef.IsSpawned, 10f, "spawn ammo boxes");

        var emptyBox = emptyBoxRef.Value!;
        var fullBox = fullBoxRef.Value!;
        emptyBox.Condition = 0f;
        fullBox.Condition = fullBox.MaxCondition;

        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: true);
        AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: false);
        ctx.OnCleanup(() =>
        {
            AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null);
            AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: null);
        });

        ItemIndex.Rebuild();

        yield return GameTestWait.Until(
            () => Item.DeconstructItems.Contains(emptyBox),
            10f,
            "empty ammo box auto-marked for deconstruction");

        ctx.Assert(!Item.DeconstructItems.Contains(fullBox), "Full ammo box must not be marked for deconstruction.");

        var bot = getBot()!;
        var deconOrderPrefab = OrderPrefab.Prefabs["deconstructitems".ToIdentifier()];
        ctx.Assert(deconOrderPrefab != null, "deconstructitems order prefab not found.");
        bot.SetOrder(new Order(deconOrderPrefab!, Identifier.Empty, target: null, orderGiver: null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);

        yield return GameTestWait.Until(
            () => emptyBox.Removed,
            35f,
        "empty ammo box deconstructed by deconstructitems order");

        ctx.Assert(!fullBox.Removed, "Full ammo box must not be deconstructed.");
        ctx.Assert(!Item.DeconstructItems.Contains(fullBox), "Full ammo box must not be marked for deconstruction.");
    }

    private static IEnumerable<GameTestWait?> DeconstructDeliveryCrate(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var decon = FindDeconstructor(ctx, sub);
        var spawnHull = decon.Item.CurrentHull ?? Hull.HullList.Find(h => h.Submarine == sub);
        ctx.Assert(spawnHull != null, "No hull found near deconstructor.");

        var getBot = ctx.SpawnCrewBot("AutoDeconCrateBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");

        var emptyCrateRef = ctx.SpawnItem("metalcrate", spawnHull.WorldPosition);
        var filledCrateRef = ctx.SpawnItem("metalcrate", spawnHull.WorldPosition);
        var missionCrateRef = ctx.SpawnItem("metalcrate", spawnHull.WorldPosition);
        yield return GameTestWait.Until(
            () => emptyCrateRef.IsSpawned && filledCrateRef.IsSpawned && missionCrateRef.IsSpawned,
            10f,
            "spawn crates");

        var emptyCrate = emptyCrateRef.Value!;
        var filledCrate = filledCrateRef.Value!;
        var missionCrate = missionCrateRef.Value!;

        missionCrate.AddTag(Tags.CargoMissionItem);

        var insideItemRef = ctx.SpawnItem("wrench", filledCrate.OwnInventory!);
        yield return GameTestWait.Until(() => insideItemRef.IsSpawned, 10f, "spawn item inside crate");

        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: false);
        AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: true);
        ctx.OnCleanup(() =>
        {
            AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null);
            AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: null);
        });

        ItemIndex.Rebuild();

        yield return GameTestWait.Until(
            () => Item.DeconstructItems.Contains(emptyCrate),
            10f,
            "empty delivery crate auto-marked for deconstruction");

        ctx.Assert(!Item.DeconstructItems.Contains(filledCrate), "Non-empty crate must not be marked for deconstruction.");
        ctx.Assert(!Item.DeconstructItems.Contains(missionCrate), "Cargo mission crate must not be marked for deconstruction.");

        var bot = getBot()!;
        var deconOrderPrefab = OrderPrefab.Prefabs["deconstructitems".ToIdentifier()];
        ctx.Assert(deconOrderPrefab != null, "deconstructitems order prefab not found.");
        bot.SetOrder(new Order(deconOrderPrefab!, Identifier.Empty, target: null, orderGiver: null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);

        yield return GameTestWait.Until(
            () => emptyCrate.Removed,
            35f,
            "empty delivery crate deconstructed by deconstructitems order");

        ctx.Assert(!filledCrate.Removed, "Non-empty crate must not be deconstructed.");
        ctx.Assert(!missionCrate.Removed, "Cargo mission crate must not be deconstructed.");
    }

    private static IEnumerable<GameTestWait?> DeconstructStoreCrate(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var decon = FindDeconstructor(ctx, sub);
        var spawnHull = decon.Item.CurrentHull ?? Hull.HullList.Find(h => h.Submarine == sub);
        ctx.Assert(spawnHull != null, "No hull found near deconstructor.");

        var getBot = ctx.SpawnCrewBot("AutoDeconStoreCrateBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");

        var storeCrateRef = ctx.SpawnItem("metalcrate", spawnHull.WorldPosition);
        var storageCrateRef = ctx.SpawnItem("metalcrate", spawnHull.WorldPosition);
        yield return GameTestWait.Until(
            () => storeCrateRef.IsSpawned && storageCrateRef.IsSpawned,
            10f,
            "spawn crates");

        var storeCrate = storeCrateRef.Value!;
        var storageCrate = storageCrateRef.Value!;

        var storeWrenchRef = ctx.SpawnItem("wrench", storeCrate.OwnInventory!);
        var storageWrenchRef = ctx.SpawnItem("wrench", storageCrate.OwnInventory!);
        yield return GameTestWait.Until(
            () => storeWrenchRef.IsSpawned && storageWrenchRef.IsSpawned,
            10f,
            "spawn items inside crates");

        var storeWrench = storeWrenchRef.Value!;
        var storageWrench = storageWrenchRef.Value!;

        storeCrate.AssignCampaignInteractionType(CampaignMode.InteractionType.Cargo);

        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: false);
        AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: true);
        ctx.OnCleanup(() =>
        {
            AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null);
            AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: null);
        });

        ItemIndex.Rebuild();

        yield return GameTestWait.Until(
            () => Item.DeconstructItems.Contains(storeCrate),
            10f,
            "store delivery crate auto-marked for deconstruction");

        ctx.Assert(!Item.DeconstructItems.Contains(storageCrate), "Regular non-empty storage crate must not be marked for deconstruction.");

        var bot = getBot()!;
        var deconOrderPrefab = OrderPrefab.Prefabs["deconstructitems".ToIdentifier()];
        ctx.Assert(deconOrderPrefab != null, "deconstructitems order prefab not found.");
        bot.SetOrder(new Order(deconOrderPrefab!, Identifier.Empty, target: null, orderGiver: null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);

        yield return GameTestWait.Until(
            () => storeCrate.Removed,
            35f,
            "store delivery crate deconstructed by deconstructitems order");

        ctx.Assert(!storeWrench.Removed, "Item inside store delivery crate must be preserved by the deconstructor.");
        ctx.Assert(!storageCrate.Removed, "Regular non-empty storage crate must not be deconstructed.");
        ctx.Assert(!storageWrench.Removed, "Item inside regular storage crate must not be removed.");
    }

    private static IEnumerable<GameTestWait?> DeconstructExcludedCrate(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var decon = FindDeconstructor(ctx, sub);
        var spawnHull = decon.Item.CurrentHull ?? Hull.HullList.Find(h => h.Submarine == sub);
        ctx.Assert(spawnHull != null, "No hull found near deconstructor.");

        var eligibleCrates = AutoDeconstructSettings.GetEligibleCratePrefabs();
        ctx.Assert(eligibleCrates.Count >= 2, $"Expected at least 2 eligible crate prefabs, found {eligibleCrates.Count}.");

        var excludedPrefab = eligibleCrates.Find(p => p.Identifier == "metalcrate".ToIdentifier()) ?? eligibleCrates[0];
        var allowedPrefab = eligibleCrates.Find(p => p.Identifier != excludedPrefab.Identifier)!;

        // Verify default exclusion rule excludes Sarissa items and allows normal crates.
        ctx.Assert(
            ItemExclusionList.IsExcluded("sarissacrate", "Sarissa Crate", isDefaultSentinel: true, explicitExclusions: null),
            "Default exclusion mode must exclude Sarissa items.");
        ctx.Assert(
            !ItemExclusionList.IsExcluded(excludedPrefab.Identifier.Value, excludedPrefab.Name.Value, isDefaultSentinel: true, explicitExclusions: null),
            $"Default exclusion mode must not exclude '{excludedPrefab.Identifier.Value}'.");

        var getBot = ctx.SpawnCrewBot("AutoDeconFilterBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");

        var excludedCrateRef = ctx.SpawnItem(excludedPrefab.Identifier.Value, spawnHull.WorldPosition);
        var allowedCrateRef = ctx.SpawnItem(allowedPrefab.Identifier.Value, spawnHull.WorldPosition);
        yield return GameTestWait.Until(
            () => excludedCrateRef.IsSpawned && allowedCrateRef.IsSpawned,
            10f,
            "spawn excluded and allowed crates");

        var excludedCrate = excludedCrateRef.Value!;
        var allowedCrate = allowedCrateRef.Value!;

        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: false);
        AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: true);
        AutoDeconstructSettings.SetExcludedCratesForTesting([excludedPrefab.Identifier.Value]);
        ctx.OnCleanup(() =>
        {
            AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null);
            AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: null);
            AutoDeconstructSettings.ClearExcludedCratesOverrideForTesting();
        });

        ItemIndex.Rebuild();

        yield return GameTestWait.Until(
            () => Item.DeconstructItems.Contains(allowedCrate),
            10f,
            "allowed crate auto-marked for deconstruction");

        ctx.Assert(
            !Item.DeconstructItems.Contains(excludedCrate),
            $"Excluded crate '{excludedPrefab.Identifier.Value}' must not be marked for deconstruction.");

        var bot = getBot()!;
        var deconOrderPrefab = OrderPrefab.Prefabs["deconstructitems".ToIdentifier()];
        ctx.Assert(deconOrderPrefab != null, "deconstructitems order prefab not found.");
        bot.SetOrder(new Order(deconOrderPrefab!, Identifier.Empty, target: null, orderGiver: null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);

        yield return GameTestWait.Until(
            () => allowedCrate.Removed,
            35f,
            "allowed crate deconstructed by deconstructitems order");

        ctx.Assert(!excludedCrate.Removed, $"Excluded crate '{excludedPrefab.Identifier.Value}' must not be deconstructed.");
        ctx.Assert(!Item.DeconstructItems.Contains(excludedCrate), $"Excluded crate '{excludedPrefab.Identifier.Value}' must remain unmarked.");
    }

    private static IEnumerable<GameTestWait?> DeconstructExcludedAmmoBox(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var decon = FindDeconstructor(ctx, sub);
        var spawnHull = decon.Item.CurrentHull ?? Hull.HullList.Find(h => h.Submarine == sub);
        ctx.Assert(spawnHull != null, "No hull found near deconstructor.");

        var eligibleAmmo = AutoDeconstructSettings.GetEligibleAmmoBoxPrefabs();
        ctx.Assert(eligibleAmmo.Count >= 2, $"Expected at least 2 eligible ammo box prefabs, found {eligibleAmmo.Count}.");

        var excludedPrefab = eligibleAmmo.Find(p => p.Identifier == "coilgunammobox".ToIdentifier()) ?? eligibleAmmo[0];
        var allowedPrefab =
            eligibleAmmo.Find(p => p.Identifier == "coilgunammoboxpiercing".ToIdentifier() && p.Identifier != excludedPrefab.Identifier) ??
            eligibleAmmo.Find(p => p.Identifier != excludedPrefab.Identifier)!;

        var getBot = ctx.SpawnCrewBot("AutoDeconAmmoFilterBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");

        var excludedBoxRef = ctx.SpawnItem(excludedPrefab.Identifier.Value, spawnHull.WorldPosition);
        var allowedBoxRef = ctx.SpawnItem(allowedPrefab.Identifier.Value, spawnHull.WorldPosition);
        yield return GameTestWait.Until(
            () => excludedBoxRef.IsSpawned && allowedBoxRef.IsSpawned,
            10f,
            "spawn excluded and allowed ammo boxes");

        var excludedBox = excludedBoxRef.Value!;
        var allowedBox = allowedBoxRef.Value!;
        excludedBox.Condition = 0f;
        allowedBox.Condition = 0f;

        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: true);
        AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: false);
        AutoDeconstructSettings.SetExcludedAmmoBoxesForTesting([excludedPrefab.Identifier.Value]);
        ctx.OnCleanup(() =>
        {
            AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null);
            AutoDeconstructSettings.SetDeconstructDeliveryCratesForTesting(enabled: null);
            AutoDeconstructSettings.ClearExcludedAmmoBoxesOverrideForTesting();
        });

        ItemIndex.Rebuild();

        yield return GameTestWait.Until(
            () => Item.DeconstructItems.Contains(allowedBox),
            10f,
            "allowed empty ammo box auto-marked for deconstruction");

        ctx.Assert(
            !Item.DeconstructItems.Contains(excludedBox),
            $"Excluded empty ammo box '{excludedPrefab.Identifier.Value}' must not be marked for deconstruction.");

        var bot = getBot()!;
        var deconOrderPrefab = OrderPrefab.Prefabs["deconstructitems".ToIdentifier()];
        ctx.Assert(deconOrderPrefab != null, "deconstructitems order prefab not found.");
        bot.SetOrder(new Order(deconOrderPrefab!, Identifier.Empty, target: null, orderGiver: null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);

        yield return GameTestWait.Until(
            () => allowedBox.Removed,
            35f,
            "allowed empty ammo box deconstructed by deconstructitems order");

        ctx.Assert(!excludedBox.Removed, $"Excluded empty ammo box '{excludedPrefab.Identifier.Value}' must not be deconstructed.");
        ctx.Assert(!Item.DeconstructItems.Contains(excludedBox), $"Excluded empty ammo box '{excludedPrefab.Identifier.Value}' must remain unmarked.");
    }

    private static Deconstructor FindDeconstructor(GameTestContext ctx, Submarine sub)
    {
        var decon = Item.ItemList
            .Where(i => !i.Removed && i.Submarine == sub)
            .Select(i => i.GetComponent<Deconstructor>())
            .FirstOrDefault(d => d != null && d.InputContainer != null);
        ctx.Assert(decon != null, "No onboard Deconstructor found on MainSub.");
        return decon!;
    }
}
#endif