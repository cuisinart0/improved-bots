using ImprovedBots.Core.AutoBuild;

namespace ImprovedBots.Tests.AutoBuild;

public class AutoBuildRecipeVariantTests
{
    private static readonly string[] UraniumIngredientTags = ["uranium"];
    private static readonly string[] FuelRodIngredientTags = ["fuelrod"];

    [Fact]
    public void ConfigAndXml_PreserveMultipleRecipeVariantsForSamePrefab()
    {
        var config = new AutoBuildConfig();
        config.AddOrUpdateEntry(new AutoBuildEntry("fuelrod", minCount: 4, recipeHash: 1001));
        config.AddOrUpdateEntry(new AutoBuildEntry("fuelrod", minCount: 2, recipeHash: 2002));

        config.Entries.Should().HaveCount(2);
        config.Entries[0].RecipeHash.Should().Be(1001);
        config.Entries[1].RecipeHash.Should().Be(2002);

        var xml = AutoBuildXmlSerializer.ConfigToXml(config);
        var roundTripped = AutoBuildXmlSerializer.ConfigFromXml(xml);

        roundTripped.Entries.Should().HaveCount(2);
        roundTripped.Entries[0].RecipeHash.Should().Be(1001);
        roundTripped.Entries[1].RecipeHash.Should().Be(2002);

        roundTripped.RemoveEntry("fuelrod", 1001).Should().BeTrue();
        roundTripped.Entries.Should().ContainSingle(e => e.RecipeHash == 2002);
    }

    [Fact]
    public void Planner_AllowsSpentSelfPrefabIngredient_ForRecycleRecipe()
    {
        var recycleEntry = new AutoBuildEntry("fuelrod", minCount: 2, recipeHash: 9999);
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(recycleEntry);

        var input = new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 10.0,
            Machines = [new MachineSnapshot(10, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = recycleEntry,
                    IsCraftable = true,
                    CanDeconstruct = true,
                    StorageCount = 1,
                    CandidateFabricatorIds = [10],
                    BuilderBots =
                    [
                        new BuilderBotSnapshot(1, "Althea", new QualityDistribution(SupportsQuality: false, IsDeterministic: true, 0, 0, 1f, 0f, 0f, 0f), 1, 10f, IsBusy: false, CapabilitySignature: 1)
                    ],
                    Requirements =
                    [
                        new RecipeRequirementSnapshot(UraniumIngredientTags, 1, 0.5f, 1.0f, UseCondition: true, "Uranium"),
                        new RecipeRequirementSnapshot(FuelRodIngredientTags, 1, 0.0f, 0.1f, UseCondition: false, "Fuel Rod (<=10%)")
                    ],
                    IngredientPool =
                    [
                        new IngredientCandidateSnapshot(50, "uranium", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 100f, IsAvailable: true),
                        new IngredientCandidateSnapshot(51, "fuelrod", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 50f, IsAvailable: true),  // full rod - must NOT be picked!
                        new IngredientCandidateSnapshot(52, "fuelrod", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 150f, IsAvailable: true)    // empty rod - MUST be picked!
                    ]
                }
            ]
        };

        var result = AutoBuildPlanner.Evaluate(input);
        result.Actions.Should().ContainSingle();
        result.Actions[0].RecipeHash.Should().Be(9999);
        result.Actions[0].IngredientItemIds.Should().BeEquivalentTo(new ushort[] { 50, 52 });
        result.Statuses.Should().ContainSingle(s => s.RecipeHash == 9999 && s.Status == AutoBuildStatusCode.Building);
    }

    private static readonly string[] AmmoBoxTagPrefabs = ["coilgunammobox", "chaingunammobox"];
    private static readonly string[] LeadIngredientTags = ["lead"];

    [Fact]
    public void AmmoBoxRecycle_SelectsEmptySameOrTaggedAmmoBox_AndRejectsFullBox()
    {
        var requirements = new[]
        {
            new RecipeRequirementSnapshot(LeadIngredientTags, 1, 0f, 1f, UseCondition: false, "Lead"),
            new RecipeRequirementSnapshot(AmmoBoxTagPrefabs, 1, 0f, 0.1f, UseCondition: false, "Empty Ammo Box")
        };

        var poolSamePrefab = new[]
        {
            new IngredientCandidateSnapshot(1, "lead", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(2, "coilgunammobox", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(3, "coilgunammobox", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 20f, IsAvailable: true)
        };

        AutoBuildPlanner.TrySelectIngredients(
            "coilgunammobox",
            requirements,
            poolSamePrefab,
            [],
            excludedItemId: null,
            out var selectedSame,
            out _).Should().BeTrue();
        selectedSame.Should().BeEquivalentTo(new ushort[] { 1, 3 });

        var poolCrossPrefab = new[]
        {
            new IngredientCandidateSnapshot(1, "lead", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(2, "coilgunammobox", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(4, "chaingunammobox", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 20f, IsAvailable: true)
        };

        AutoBuildPlanner.TrySelectIngredients(
            "coilgunammobox",
            requirements,
            poolCrossPrefab,
            [],
            excludedItemId: null,
            out var selectedCross,
            out _).Should().BeTrue();
        selectedCross.Should().BeEquivalentTo(new ushort[] { 1, 4 });
    }

    private static readonly string[] WeldingFuelTags = ["weldingfueltank"];
    private static readonly string[] EthanolTags = ["ethanol"];
    private static readonly string[] SmgMagTags = ["smgmagazine"];
    private static readonly string[] UraniumTags = ["uranium"];

    [Fact]
    public void WeldingFuelRecycle_SelectsEmptyTankAndEthanol_AndRejectsFullTank()
    {
        var requirements = new[]
        {
            new RecipeRequirementSnapshot(WeldingFuelTags, 1, 0f, 0.1f, UseCondition: false, "Empty Welding Fuel Tank"),
            new RecipeRequirementSnapshot(EthanolTags, 1, 0f, 1f, UseCondition: false, "Ethanol")
        };

        var pool = new[]
        {
            new IngredientCandidateSnapshot(10, "ethanol", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(11, "weldingfueltank", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(12, "weldingfueltank", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 20f, IsAvailable: true)
        };

        AutoBuildPlanner.TrySelectIngredients(
            "weldingfueltank",
            requirements,
            pool,
            [],
            excludedItemId: null,
            out var selected,
            out _).Should().BeTrue();
        selected.Should().BeEquivalentTo(new ushort[] { 10, 12 });
    }

    [Fact]
    public void CrossPrefabMagazineRecycle_SelectsEmptySmgMagazine_AndRejectsFullMagazine()
    {
        var requirements = new[]
        {
            new RecipeRequirementSnapshot(SmgMagTags, 1, 0f, 0.1f, UseCondition: false, "Empty SMG Magazine"),
            new RecipeRequirementSnapshot(UraniumTags, 1, 0f, 1f, UseCondition: false, "Uranium")
        };

        var pool = new[]
        {
            new IngredientCandidateSnapshot(20, "uranium", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(21, "smgmagazine", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 10f, IsAvailable: true),
            new IngredientCandidateSnapshot(22, "smgmagazine", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 20f, IsAvailable: true)
        };

        AutoBuildPlanner.TrySelectIngredients(
            "smgmagazinedepletedfuel",
            requirements,
            pool,
            [],
            excludedItemId: null,
            out var selected,
            out _).Should().BeTrue();
        selected.Should().BeEquivalentTo(new ushort[] { 20, 22 });
    }
}