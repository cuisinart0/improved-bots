using ImprovedBots.Core.AutoBuild;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class AutoBuildPlannerTests
{
    private static BuilderBotSnapshot MakeBot(ushort id, string name, float skill, bool busy = false)
    {
        var dist = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 0f,
            Skills: [new QualitySkillRequirement("mechanical", 20f, skill)]));
        return new BuilderBotSnapshot(id, name, dist, 1, 10f, busy, (int)skill, skill);
    }

    [Fact]
    public void PriorityOrder_GivesHigherEntryFirstClaimOnIngredientsAndFabricator()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1));
        config.Entries.Add(new AutoBuildEntry("plasmacutter", minCount: 1));

        var sharedSteel = new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true);
        var fab = new MachineSnapshot(200, IsFree: true, IsDeconstructor: false);
        var bestBot = MakeBot(1, "Arthur", 80f);

        var req = new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar");

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [fab],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    Requirements = [req],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [bestBot],
                    IngredientPool = [sharedSteel]
                },
                new EntryEvaluationInput
                {
                    Entry = config.Entries[1],
                    IsCraftable = true,
                    Requirements = [req],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [bestBot],
                    IngredientPool = [sharedSteel]
                }
            ]
        });

        result.Actions.Should().ContainSingle();
        result.Actions[0].PrefabId.Should().Be("weldingtool");
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Building);
        result.Statuses[1].Status.Should().Be(AutoBuildStatusCode.MissingMaterials);
    }

    [Fact]
    public void StrictSingleBestBot_WaitsForBusyBestBot_NeverFallsBackToWeakerBot()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1));

        var bestBusy = MakeBot(1, "Arthur", 90f, busy: true);
        var weakerFree = MakeBot(2, "Bea", 30f, busy: false);

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [weakerFree, bestBusy],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true)]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.WaitingForBot);
        result.Statuses[0].BestBuilderName.Should().Be("Arthur");
    }

    [Fact]
    public void PreferWaitForPreferredBest_BlocksWeakerBotAssignment()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 1));

        var weakerFree = MakeBot(2, "Gunner", 20f, busy: false);

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    PreferWaitForPreferredBest = true,
                    PreferredBestBuilderName = "Engineer",
                    Requirements = [new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, UseCondition: false, "Uranium")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [weakerFree],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "uranium", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true)]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.WaitingForBot);
        result.Statuses[0].StatusArg.Should().Be("Engineer");
    }

    [Fact]
    public void PinnedBuilderOnly_AssignsPinnedBotEvenWhenWeaker()
    {
        // Coordinator filters BuilderBots to the per-item pin before Evaluate.
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1, preferredBotCharacterId: 99));

        var pinnedWeaker = MakeBot(2, "Gunner", 20f, busy: false);

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [pinnedWeaker],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true)]
                }
            ]
        });

        result.Actions.Should().ContainSingle();
        result.Actions[0].BotId.Should().Be(2);
        result.Statuses[0].BestBuilderName.Should().Be("Gunner");
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Building);
    }

    [Fact]
    public void PinnedBuilderOnly_WaitsWhenPinnedBotBusy()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1, preferredBotCharacterId: 99));

        var pinnedBusy = MakeBot(2, "Gunner", 20f, busy: true);

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [pinnedBusy],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true)]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.WaitingForBot);
        result.Statuses[0].StatusArg.Should().Be("Gunner");
    }

    [Fact]
    public void PinnedBuilderIneligible_NeverFallsBackToOtherIdleBot()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1, preferredBotCharacterId: 99));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true)],
                    PreferWaitForPreferredBest = true,
                    PreferredBestBuilderName = "Gunner"
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.WaitingForBot);
        result.Statuses[0].StatusArg.Should().Be("Gunner");
    }

    [Fact]
    public void IngredientPreference_AndSelfConsumePrevention_AndDipBelowOtherMin()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("steel", minCount: 2));
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1));

        // 2 steel bars in storage (at steel Min), plus a weldingtool in pool (must never self-consume)
        var linkedSteel = new IngredientCandidateSnapshot(101, "steel", 1, 100f, IsInTargetFabricatorOrLinked: true, IsEmptyContainer: true, 50f, IsAvailable: true);
        var looseQ0Steel = new IngredientCandidateSnapshot(102, "steel", 0, 50f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true);

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    StorageCount = 2,
                    BuilderBots = [MakeBot(1, "Arthur", 80f)]
                },
                new EntryEvaluationInput
                {
                    Entry = config.Entries[1],
                    IsCraftable = true,
                    StorageCount = 0,
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [MakeBot(1, "Arthur", 80f)],
                    IngredientPool = [looseQ0Steel, linkedSteel]
                }
            ]
        });

        result.Actions.Should().ContainSingle();
        result.Actions[0].PrefabId.Should().Be("weldingtool");
        // Linked container item wins over non-linked
        result.Actions[0].IngredientItemIds.Should().Equal(101);
    }

    [Fact]
    public void MaxDeconstruction_CountsStorageOnly_AndPicksLowestQualityThenCondition()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 2, includeEquipped: true));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(300, IsFree: true, IsDeconstructor: true)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 3,
                    EquippedCount = 5, // ignored for Max
                    StorageItems =
                    [
                        new StorageItemSnapshot(10, Quality: 2, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(11, Quality: 0, ConditionPercentage: 80f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(12, Quality: 0, ConditionPercentage: 30f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots =
                    [
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, IsBusy: false, 10f),
                        new DeconstructorBotSnapshot(2, "BotB", 1f, 1.2f, IsBusy: false, 20f)
                    ]
                }
            ]
        });

        result.Actions.Should().ContainSingle();
        var action = result.Actions[0];
        action.Kind.Should().Be(AutoBuildActionKind.DeconstructExcess);
        action.BotId.Should().Be(2);
        action.TargetDeconstructItemId.Should().Be(12); // Q0, 30% condition
    }

    [Fact]
    public void MaxDeconstruction_RecyclesSpentZeroCondition_EvenWhenUsableCountAtMax()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 0, maxCount: 1, replaceLowerQuality: true));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(300, IsFree: true, IsDeconstructor: true)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    SupportsQuality = true,
                    IsCraftable = true,
                    StorageCount = 1, // usable only; spent excluded from count
                    StorageItems =
                    [
                        new StorageItemSnapshot(10, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(11, Quality: 2, ConditionPercentage: 0f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots =
                    [
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, IsBusy: false, 10f)
                    ]
                }
            ]
        });

        result.Actions.Should().ContainSingle();
        result.Actions[0].Kind.Should().Be(AutoBuildActionKind.DeconstructExcess);
        result.Actions[0].TargetDeconstructItemId.Should().Be(11); // spent rod, not the usable one
    }

    [Fact]
    public void MaxDeconstruction_DoesNotTouchUsableStock_WhenAtMaxAndNoSpent()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 0, maxCount: 1));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(300, IsFree: true, IsDeconstructor: true)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems =
                    [
                        new StorageItemSnapshot(10, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots =
                    [
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, IsBusy: false, 10f)
                    ]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Stocked);
    }

    [Fact]
    public void QualityReplace_SkipsSpentZeroConditionItems()
    {
        var config = new AutoBuildConfig { QualityThresholdPercent = 1 };
        config.Entries.Add(new AutoBuildEntry("batterycell", minCount: 1, replaceLowerQuality: true));
        var bot = MakeBot(1, "Arthur", 100f);

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    CanDeconstruct = true,
                    SupportsQuality = true,
                    StorageCount = 1,
                    StorageItems =
                    [
                        new StorageItemSnapshot(11, Quality: 0, ConditionPercentage: 0f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(10, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [bot],
                    Requirements = [new RecipeRequirementSnapshot(["zinc"], 1, 0f, 1f, UseCondition: false, "Zinc")],
                    IngredientPool =
                    [
                        new IngredientCandidateSnapshot(101, "zinc", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true)
                    ]
                }
            ]
        });

        // With Min satisfied by usable count, Q+ may upgrade the usable Q0 cell — never the spent one.
        if (result.Actions.Count > 0)
        {
            result.Actions[0].Kind.Should().Be(AutoBuildActionKind.QualityReplace);
            result.Actions[0].TargetOldItemId.Should().Be(10);
        }
    }

    [Fact]
    public void LiveCancellation_CancelsBuildJobWhenEffectiveCountSatisfied()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 2, includeEquipped: true));
        var jobId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(jobId, AutoBuildActionKind.Build, "weldingtool", 200, 1, TargetOldItemId: null, TargetDeconstructItemId: null, 1, FabricationStarted: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    StorageCount = 1,
                    EquippedCount = 1 // 1 + 1 >= 2
                }
            ]
        });

        result.JobIdsToCancel.Should().Equal(jobId);
    }

    [Fact]
    public void LiveCancellation_DoesNotCancelPostFabricationBuildJob()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 2, includeEquipped: true));
        var jobId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(jobId, AutoBuildActionKind.Build, "weldingtool", 200, 1, TargetOldItemId: null, TargetDeconstructItemId: null, 1, FabricationStarted: true, IsPostFabrication: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    StorageCount = 2,
                    EquippedCount = 0
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
    }

    [Fact]
    public void LiveCancellation_DoesNotCancelQualityReplaceDuringDeconstructPhase()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1, replaceLowerQuality: true));
        var jobId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(jobId, AutoBuildActionKind.QualityReplace, "weldingtool", 200, 1, TargetOldItemId: null, TargetDeconstructItemId: 42, BatchOutputAmount: 1, FabricationStarted: true, IsPostFabrication: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    CanDeconstruct = true,
                    SupportsQuality = true,
                    StorageCount = 2
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
    }

    [Fact]
    public void RecycleSelfConsume_AllowsSpentTargetPrefab_BlocksFullConditionSelfConsume()
    {
        var recycleReq = new RecipeRequirementSnapshot(
            ["fuelrod"], Amount: 1, MinCondition: 0f, MaxCondition: 0.1f, UseCondition: false, DisplayLabel: "Fuel Rod");
        var fromScratchSteel = new RecipeRequirementSnapshot(
            ["steel"], Amount: 1, MinCondition: 0f, MaxCondition: 1f, UseCondition: false, DisplayLabel: "Steel");

        AutoBuildPlanner.AllowsRecycleSelfConsume(recycleReq, "fuelrod").Should().BeTrue();
        AutoBuildPlanner.AllowsRecycleSelfConsume(fromScratchSteel, "fuelrod").Should().BeFalse();
        AutoBuildPlanner.AllowsRecycleSelfConsume(
            new RecipeRequirementSnapshot(["fuelrod"], 1, 0f, 1f, UseCondition: false, "Fuel Rod"),
            "fuelrod").Should().BeFalse();

        var spent = new IngredientCandidateSnapshot(10, "fuelrod", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 1f, IsAvailable: true);
        var fullSelf = new IngredientCandidateSnapshot(11, "fuelrod", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 1f, IsAvailable: true);
        var uranium = new IngredientCandidateSnapshot(12, "uranium", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 1f, IsAvailable: true);

        AutoBuildPlanner.TrySelectIngredients(
            "fuelrod",
            [
                new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, UseCondition: false, "Uranium"),
                recycleReq
            ],
            [spent, fullSelf, uranium],
            [],
            excludedItemId: null,
            out var selected,
            out _).Should().BeTrue();
        selected.Should().BeEquivalentTo([12, 10]);

        // From-scratch must never eat a full fuel rod as a fake "ingredient".
        AutoBuildPlanner.TrySelectIngredients(
            "fuelrod",
            [
                new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, UseCondition: false, "Uranium"),
                new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel"),
                new RecipeRequirementSnapshot(["lead"], 1, 0f, 1f, UseCondition: false, "Lead")
            ],
            [spent, fullSelf, uranium],
            [],
            excludedItemId: null,
            out _,
            out _).Should().BeFalse();
    }

    [Fact]
    public void Build_UsesRecycleIngredients_WhenSelectedRecipeRequiresSpentPrefab()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 1));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(200, IsFree: true, IsDeconstructor: false)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    StorageCount = 0,
                    SelectedRecipeHash = 42,
                    Requirements =
                    [
                        new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, UseCondition: false, "Uranium"),
                        new RecipeRequirementSnapshot(["fuelrod"], 1, 0f, 0.1f, UseCondition: false, "Fuel Rod")
                    ],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [MakeBot(1, "Arthur", 80f)],
                    IngredientPool =
                    [
                        new IngredientCandidateSnapshot(10, "fuelrod", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 2f, IsAvailable: true),
                        new IngredientCandidateSnapshot(11, "uranium", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 2f, IsAvailable: true)
                    ]
                }
            ]
        });

        result.Actions.Should().ContainSingle();
        result.Actions[0].Kind.Should().Be(AutoBuildActionKind.Build);
        result.Actions[0].RecipeHash.Should().Be(42u);
        result.Actions[0].IngredientItemIds.Should().BeEquivalentTo([11, 10]);
    }

    [Fact]
    public void SuspendedEntry_ReturnsSuspendedStatusAndPlansNoActions()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 2, maxCount: 1, replaceLowerQuality: true, suspended: true));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines =
            [
                new MachineSnapshot(200, IsFree: true, IsDeconstructor: false),
                new MachineSnapshot(300, IsFree: true, IsDeconstructor: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    CanDeconstruct = true,
                    SupportsQuality = true,
                    StorageCount = 0,
                    CandidateFabricatorIds = [200],
                    BuilderBots = [MakeBot(1, "Arthur", 80f)],
                    DeconstructorBots = [new DeconstructorBotSnapshot(1, "Arthur", 0f, 1.0f, IsBusy: false, 10f)],
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel")],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true)]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Suspended);
    }

    [Fact]
    public void SuspendedEntry_CancelsActivePreFabricationJob_ButAllowsPostFabricationToFinish()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 2, suspended: true));
        var activeJobId = Guid.NewGuid();
        var postFabJobId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(activeJobId, AutoBuildActionKind.Build, "weldingtool", 200, 1, TargetOldItemId: null, TargetDeconstructItemId: null, 1, FabricationStarted: true, IsPostFabrication: false),
                new ActiveJobSnapshot(postFabJobId, AutoBuildActionKind.Build, "weldingtool", 201, 2, TargetOldItemId: null, TargetDeconstructItemId: null, 1, FabricationStarted: true, IsPostFabrication: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    StorageCount = 0
                }
            ]
        });

        result.JobIdsToCancel.Should().Equal(activeJobId);
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Suspended);
    }

    [Fact]
    public void BusyMachines_ReportFabricatorBusyAndDeconstructorBusy_InsteadOfNoMachine()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 2));
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 1));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines =
            [
                new MachineSnapshot(200, IsFree: false, IsDeconstructor: false),
                new MachineSnapshot(201, IsFree: false, IsDeconstructor: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    StorageCount = 0,
                    CandidateFabricatorIds = [200],
                    BuilderBots = [MakeBot(1, "Arthur", 80f)],
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar")],
                    IngredientPool = [new IngredientCandidateSnapshot(10, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 50f, IsAvailable: true)]
                },
                new EntryEvaluationInput
                {
                    Entry = config.Entries[1],
                    CanDeconstruct = true,
                    StorageCount = 2,
                    StorageItems =
                    [
                        new StorageItemSnapshot(20, 0, 100f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(21, 0, 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots = [new DeconstructorBotSnapshot(1, "Arthur", 0f, 1f, IsBusy: false, 50f)]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses.Should().HaveCount(2);
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.FabricatorBusy);
        result.Statuses[1].Status.Should().Be(AutoBuildStatusCode.DeconstructorBusy);
    }

    [Fact]
    public void MissingMachines_ReportNoFabricatorAndNoDeconstructor()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 1));
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 0));

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    IsCraftable = true,
                    StorageCount = 0,
                    CandidateFabricatorIds = []
                },
                new EntryEvaluationInput
                {
                    Entry = config.Entries[1],
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems = [new StorageItemSnapshot(20, 0, 100f, IsReserved: false, CanSafelyDeconstruct: true)]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses.Should().HaveCount(2);
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.NoFabricator);
        result.Statuses[1].Status.Should().Be(AutoBuildStatusCode.NoDeconstructor);
    }

    [Fact]
    public void DeconstructExcess_ActiveJob_DoesNotDispatchSecondJob_AndReportsDeconstructing()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 1));
        var activeDeconId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines =
            [
                new MachineSnapshot(300, IsFree: false, IsDeconstructor: true),
                new MachineSnapshot(301, IsFree: true, IsDeconstructor: true)
            ],
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    activeDeconId,
                    AutoBuildActionKind.DeconstructExcess,
                    "wrench",
                    MachineItemId: 300,
                    AssignedBotId: 1,
                    TargetOldItemId: null,
                    TargetDeconstructItemId: 10,
                    BatchOutputAmount: 1,
                    FabricationStarted: false,
                    IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 2,
                    StorageItems =
                    [
                        new StorageItemSnapshot(10, Quality: 0, ConditionPercentage: 50f, IsReserved: true, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(11, Quality: 2, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots =
                    [
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, IsBusy: true, 10f),
                        new DeconstructorBotSnapshot(2, "BotB", 0f, 1.0f, IsBusy: false, 20f)
                    ]
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
        result.Actions.Should().BeEmpty();
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Deconstructing);
    }

    [Fact]
    public void DeconstructExcess_ActiveJob_WhenHaulingAndStorageDroppedToMax_ReportsDeconstructing_AndIsNotCancelled()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 1));
        var activeDeconId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(300, IsFree: false, IsDeconstructor: true)],
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    activeDeconId,
                    AutoBuildActionKind.DeconstructExcess,
                    "wrench",
                    MachineItemId: 300,
                    AssignedBotId: 1,
                    TargetOldItemId: null,
                    TargetDeconstructItemId: 10, // picked up by bot, no longer in StorageItems
                    BatchOutputAmount: 1,
                    FabricationStarted: false,
                    IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 1, // dropped to Max because bot picked up item 10
                    StorageItems =
                    [
                        new StorageItemSnapshot(11, Quality: 2, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots = [new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, IsBusy: true, 10f)]
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
        result.Actions.Should().BeEmpty();
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Deconstructing);
    }

    [Fact]
    public void DeconstructExcess_ActiveJob_Suspended_CancelsJob()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 1, suspended: true));
        var activeDeconId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    activeDeconId,
                    AutoBuildActionKind.DeconstructExcess,
                    "wrench",
                    300,
                    1,
TargetOldItemId: null,
                    10,
                    1,
                    FabricationStarted: false,
                    IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 2,
                    StorageItems = [new StorageItemSnapshot(10, 0, 100f, IsReserved: true, CanSafelyDeconstruct: true)]
                }
            ]
        });

        result.JobIdsToCancel.Should().Equal(activeDeconId);
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Suspended);
    }

    [Fact]
    public void DeconstructExcess_ActiveJob_MaxCleared_CancelsJob()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: null));
        var activeDeconId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    activeDeconId,
                    AutoBuildActionKind.DeconstructExcess,
                    "wrench",
                    300,
                    1,
TargetOldItemId: null,
                    10,
                    1,
                    FabricationStarted: false,
                    IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 2,
                    StorageItems = [new StorageItemSnapshot(10, 0, 100f, IsReserved: true, CanSafelyDeconstruct: true)]
                }
            ]
        });

        result.JobIdsToCancel.Should().Equal(activeDeconId);
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Stocked);
    }

    [Fact]
    public void DeconstructExcess_ActiveJob_MaxRaised_CancelsWhetherTargetInStorageOrCarried()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 2));
        var inStorageJobId = Guid.NewGuid();

        // Target still in storage: StorageCount == 2 == Max
        var inStorageResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    inStorageJobId, AutoBuildActionKind.DeconstructExcess, "wrench", 300, 1, TargetOldItemId: null, 10, 1,
                    FabricationStarted: false, IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 2,
                    StorageItems =
                    [
                        new StorageItemSnapshot(10, 0, 100f, IsReserved: true, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(11, 1, 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ]
                }
            ]
        });

        inStorageResult.JobIdsToCancel.Should().Equal(inStorageJobId);

        // Target already picked up by bot: StorageCount == 1, plus carried item 10 == 2 == Max
        var carriedJobId = Guid.NewGuid();
        var carriedResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    carriedJobId, AutoBuildActionKind.DeconstructExcess, "wrench", 300, 1, TargetOldItemId: null, 10, 1,
                    FabricationStarted: false, IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems = [new StorageItemSnapshot(11, 1, 100f, IsReserved: false, CanSafelyDeconstruct: true)]
                }
            ]
        });

        carriedResult.JobIdsToCancel.Should().Equal(carriedJobId);
    }

    [Fact]
    public void DeconstructExcess_ActiveSpentRecycleJob_NotCancelledWhenStorageAtOrBelowMax()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 0, maxCount: 2));
        var spentInStorageJobId = Guid.NewGuid();
        var spentCarriedJobId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    spentInStorageJobId, AutoBuildActionKind.DeconstructExcess, "fuelrod", 300, 1, TargetOldItemId: null, 11, 1,
                    FabricationStarted: false, IsPostFabrication: false, TargetDeconstructIsSpent: false),
                new ActiveJobSnapshot(
                    spentCarriedJobId, AutoBuildActionKind.DeconstructExcess, "fuelrod", 301, 2, TargetOldItemId: null, 12, 1,
                    FabricationStarted: false, IsPostFabrication: false, TargetDeconstructIsSpent: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 1, // usable only; below Max of 2
                    StorageItems =
                    [
                        new StorageItemSnapshot(10, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(11, Quality: 0, ConditionPercentage: 0f, IsReserved: true, CanSafelyDeconstruct: true)
                    ]
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Deconstructing);
    }

    [Fact]
    public void DeconstructExcess_CarriedUsableItem_DoesNotDoubleSubtractFromStorageCount()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: 1));
        var activeDeconId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines =
            [
                new MachineSnapshot(300, IsFree: false, IsDeconstructor: true),
                new MachineSnapshot(301, IsFree: true, IsDeconstructor: true)
            ],
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    activeDeconId, AutoBuildActionKind.DeconstructExcess, "wrench", 300, 1, TargetOldItemId: null, 10, 1,
                    FabricationStarted: false, IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 2, // items 11 and 12 still in storage; item 10 already picked up by BotA
                    StorageItems =
                    [
                        new StorageItemSnapshot(11, Quality: 0, ConditionPercentage: 50f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(12, Quality: 2, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots =
                    [
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, IsBusy: true, 10f),
                        new DeconstructorBotSnapshot(2, "BotB", 0f, 1.0f, IsBusy: false, 20f)
                    ]
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
        result.Actions.Should().ContainSingle();
        result.Actions[0].Kind.Should().Be(AutoBuildActionKind.DeconstructExcess);
        result.Actions[0].TargetDeconstructItemId.Should().Be(11);
        result.Actions[0].BotId.Should().Be(2);
    }

    [Fact]
    public void DeconstructExcess_SpentRecycleJob_DoesNotSubtractFromUsableStorageCount()
    {
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 0, maxCount: 1));
        var activeSpentId = Guid.NewGuid();

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines =
            [
                new MachineSnapshot(300, IsFree: false, IsDeconstructor: true),
                new MachineSnapshot(301, IsFree: true, IsDeconstructor: true)
            ],
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    activeSpentId, AutoBuildActionKind.DeconstructExcess, "fuelrod", 300, 1, TargetOldItemId: null, 10, 1,
                    FabricationStarted: false, IsPostFabrication: false, TargetDeconstructIsSpent: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 2, // 2 usable rods above Max=1
                    StorageItems =
                    [
                        new StorageItemSnapshot(11, Quality: 0, ConditionPercentage: 50f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(12, Quality: 2, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots =
                    [
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, IsBusy: true, 10f),
                        new DeconstructorBotSnapshot(2, "BotB", 0f, 1.0f, IsBusy: false, 20f)
                    ]
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
        result.Actions.Should().ContainSingle();
        result.Actions[0].Kind.Should().Be(AutoBuildActionKind.DeconstructExcess);
        result.Actions[0].TargetDeconstructItemId.Should().Be(11);
        result.Actions[0].BotId.Should().Be(2);
    }

    [Fact]
    public void Evaluate_UnpinnedBuildJobRunningConcreteRecipe_NotCancelledBySuspendedPinnedSibling()
    {
        const uint concreteHash = 12345u;
        var unpinned = new AutoBuildEntry("fuelrod", minCount: 2, recipeHash: 0);
        var pinned = new AutoBuildEntry("fuelrod", minCount: 1, recipeHash: concreteHash) { Suspended = true };
        var config = new AutoBuildConfig { Enabled = true };
        config.Entries.Add(unpinned);
        config.Entries.Add(pinned);

        var activeJobId = Guid.NewGuid();
        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(100, IsFree: false, IsDeconstructor: false)],
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    activeJobId,
                    AutoBuildActionKind.Build,
                    "fuelrod",
                    MachineItemId: 100,
                    AssignedBotId: 1,
                    TargetOldItemId: null,
                    TargetDeconstructItemId: null,
                    BatchOutputAmount: 1,
                    FabricationStarted: false,
                    IsPostFabrication: false,
                    RecipeHash: concreteHash,
                    TargetDeconstructIsSpent: false,
                    SourceEntryKey: unpinned.EntryKey)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = unpinned,
                    IsCraftable = true,
                    StorageCount = 1,
                    CandidateFabricatorIds = [100]
                },
                new EntryEvaluationInput
                {
                    Entry = pinned,
                    IsCraftable = true,
                    StorageCount = 1,
                    CandidateFabricatorIds = [100]
                }
            ]
        });

        result.JobIdsToCancel.Should().BeEmpty();
        result.Statuses.Should().HaveCount(2);
        result.Statuses[0].RecipeHash.Should().Be(0u);
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Building);
        result.Statuses[1].RecipeHash.Should().Be(concreteHash);
        result.Statuses[1].Status.Should().Be(AutoBuildStatusCode.Suspended);
    }

    [Fact]
    public void Evaluate_PreferWaitAndDeconstruct_PreserveRecipeHashAndSourceEntryKey()
    {
        const uint pinnedHash = 777u;

        // 1. PreferWaitForPreferredBest preserves entry.RecipeHash.
        var waitEntry = new AutoBuildEntry("fuelrod", minCount: 2, recipeHash: pinnedHash);
        var waitConfig = new AutoBuildConfig { Enabled = true };
        waitConfig.Entries.Add(waitEntry);

        var waitResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = waitConfig,
            NowSeconds = 100.0,
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = waitEntry,
                    IsCraftable = true,
                    StorageCount = 0,
                    PreferWaitForPreferredBest = true,
                    PreferredBestBuilderName = "Eng"
                }
            ]
        });

        waitResult.Statuses.Should().ContainSingle();
        waitResult.Statuses[0].Status.Should().Be(AutoBuildStatusCode.WaitingForBot);
        waitResult.Statuses[0].RecipeHash.Should().Be(pinnedHash);

        // 2. TryPlanDeconstruct preserves entry.RecipeHash and SourceEntryKey.
        var deconEntry = new AutoBuildEntry("fuelrod", minCount: 0, maxCount: 1, recipeHash: pinnedHash);
        var deconConfig = new AutoBuildConfig { Enabled = true };
        deconConfig.Entries.Add(deconEntry);

        var deconResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = deconConfig,
            NowSeconds = 100.0,
            Machines = [new MachineSnapshot(300, IsFree: true, IsDeconstructor: true)],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = deconEntry,
                    CanDeconstruct = true,
                    StorageCount = 2,
                    StorageItems =
                    [
                        new StorageItemSnapshot(11, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true),
                        new StorageItemSnapshot(12, Quality: 1, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
                    ],
                    DeconstructorBots = [new DeconstructorBotSnapshot(2, "BotB", 0f, 1.0f, IsBusy: false, 20f)]
                }
            ]
        });

        deconResult.Actions.Should().ContainSingle();
        deconResult.Actions[0].Kind.Should().Be(AutoBuildActionKind.DeconstructExcess);
        deconResult.Actions[0].RecipeHash.Should().Be(pinnedHash);
        deconResult.Actions[0].SourceEntryKey.Should().Be(deconEntry.EntryKey);
        deconResult.Statuses.Should().ContainSingle();
        deconResult.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Deconstructing);
        deconResult.Statuses[0].RecipeHash.Should().Be(pinnedHash);
    }

    [Fact]
    public void TrySelectIngredients_MostRestrictiveRequirementFirst_FindsValidAssignment()
    {
        // Req 1 accepts ["steel", "iron"] (broad); Req 2 accepts only ["steel"] (narrow).
        // Pool has 1 steel (ranked first / higher priority) + 1 iron.
        // Without most-restrictive-first ordering, Req 1 consumes steel and Req 2 fails with MissingMaterials.
        var requirements = new List<RecipeRequirementSnapshot>
        {
            new(["steel", "iron"], 1, 0f, 1f, UseCondition: false, "Steel or Iron"),
            new(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar")
        };

        var pool = new List<IngredientCandidateSnapshot>
        {
            new(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 0f, IsAvailable: true),
            new(102, "iron", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: false, 100f, IsAvailable: true)
        };

        bool ok = AutoBuildPlanner.TrySelectIngredients(
            targetPrefabId: "testgadget",
            requirements,
            pool,
            claimedItems: [],
            excludedItemId: null,
            out var selectedIds,
            out var missingSummary);

        ok.Should().BeTrue($"expected iron->Req1 and steel->Req2 assignment, got missing: {missingSummary}");
        selectedIds.Should().BeEquivalentTo([101, 102]);
    }

    [Fact]
    public void TrySelectIngredients_NarrowerConditionRangeFirst_FindsValidAssignment()
    {
        // Both requirements accept only ["fuelrod"], but Req 2 requires a narrower condition range (0%..0%).
        // Pool has one 0% spent rod (ranked first by distance) and one 100% rod.
        var requirements = new List<RecipeRequirementSnapshot>
        {
            new(["fuelrod"], 1, 0f, 1f, UseCondition: false, "Any Fuel Rod"),
            new(["fuelrod"], 1, 0f, 0f, UseCondition: false, "Spent Fuel Rod")
        };

        var pool = new List<IngredientCandidateSnapshot>
        {
            new(201, "fuelrod", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 0f, IsAvailable: true),
            new(202, "fuelrod", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: false, 50f, IsAvailable: true)
        };

        bool ok = AutoBuildPlanner.TrySelectIngredients(
            targetPrefabId: "testrefill",
            requirements,
            pool,
            claimedItems: [],
            excludedItemId: null,
            out var selectedIds,
            out var missingSummary);

        ok.Should().BeTrue($"expected 100%->Req1 and 0%->Req2 assignment, got missing: {missingSummary}");
        selectedIds.Should().BeEquivalentTo([201, 202]);
    }

    [Fact]
    public void QualityReplace_ThresholdExactBoundary_ReplacesAtThresholdAndSkipsBelow()
    {
        var botDist = new QualityDistribution(
            SupportsQuality: true,
            IsDeterministic: false,
            MinQuality: 0,
            MaxQuality: 1,
            ProbQ0: 0.5f,
            ProbQ1: 0.5f,
            ProbQ2: 0f,
            ProbQ3: 0f);
        var bot = new BuilderBotSnapshot(1, "Arthur", botDist, 1, 10f, IsBusy: false, 42, 50f);
        var fab = new MachineSnapshot(200, IsFree: true, IsDeconstructor: false);
        var req = new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar");
        var steel = new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true);
        var storage = new List<StorageItemSnapshot>
        {
            new(50, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)
        };

        // P(Q > 0) == 50, Threshold == 50 -> proceeds to QualityReplace.
        var atConfig = new AutoBuildConfig { Enabled = true, QualityThresholdPercent = 50 };
        var entry = new AutoBuildEntry("weldingtool", minCount: 1) { ReplaceLowerQuality = true };
        atConfig.Entries.Add(entry);

        var atResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = atConfig,
            NowSeconds = 100.0,
            Machines = [fab],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = entry,
                    IsCraftable = true,
                    SupportsQuality = true,
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems = storage,
                    CandidateFabricatorIds = [fab.MachineItemId],
                    Requirements = [req],
                    IngredientPool = [steel],
                    BuilderBots = [bot]
                }
            ]
        });

        atResult.Actions.Should().ContainSingle();
        atResult.Actions[0].Kind.Should().Be(AutoBuildActionKind.QualityReplace);
        atResult.Actions[0].TargetOldItemId.Should().Be(50);

        // P(Q > 0) == 50, Threshold == 51 -> skips QualityReplace (reports Stocked).
        var belowConfig = new AutoBuildConfig { Enabled = true, QualityThresholdPercent = 51 };
        var belowEntry = new AutoBuildEntry("weldingtool", minCount: 1) { ReplaceLowerQuality = true };
        belowConfig.Entries.Add(belowEntry);

        var belowResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = belowConfig,
            NowSeconds = 100.0,
            Machines = [fab],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = belowEntry,
                    IsCraftable = true,
                    SupportsQuality = true,
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems = storage,
                    CandidateFabricatorIds = [fab.MachineItemId],
                    Requirements = [req],
                    IngredientPool = [steel],
                    BuilderBots = [bot]
                }
            ]
        });

        belowResult.Actions.Should().BeEmpty();
        belowResult.Statuses.Should().ContainSingle();
        belowResult.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Stocked);
    }

    [Fact]
    public void QualityReplace_RetryCooldown_ReportsRetryCooldownWithRemainingSeconds()
    {
        var bot = MakeBot(1, "Arthur", 80f);
        var fab = new MachineSnapshot(200, IsFree: true, IsDeconstructor: false);
        var req = new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, UseCondition: false, "Steel Bar");
        var steel = new IngredientCandidateSnapshot(101, "steel", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true);
        var retryTracker = new QualityRetryTracker();
        // Record 5 failures to trigger cooldown.
        for (int i = 0; i < QualityRetryTracker.MaxConsecutiveFailures; i++)
        {
            retryTracker.RecordFailure(50, bot.CapabilitySignature, nowSeconds: 100.0);
        }

        var config = new AutoBuildConfig { Enabled = true, QualityThresholdPercent = 1 };
        var entry = new AutoBuildEntry("weldingtool", minCount: 1) { ReplaceLowerQuality = true };
        config.Entries.Add(entry);

        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 110.0,
            Machines = [fab],
            RetryTracker = retryTracker,
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = entry,
                    IsCraftable = true,
                    SupportsQuality = true,
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems = [new StorageItemSnapshot(50, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)],
                    CandidateFabricatorIds = [fab.MachineItemId],
                    Requirements = [req],
                    IngredientPool = [steel],
                    BuilderBots = [bot]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.RetryCooldown);
        int.TryParse(result.Statuses[0].StatusArg, out int remainingSeconds).Should().BeTrue();
        remainingSeconds.Should().BeGreaterThan(0);
    }

    [Fact]
    public void RecipeLocked_ReportsRecipeLocked_ForBothBuildAndQualityReplace()
    {
        var bot = MakeBot(1, "Arthur", 80f);
        var fab = new MachineSnapshot(200, IsFree: true, IsDeconstructor: false);

        // Build case (shortfall > 0).
        var buildConfig = new AutoBuildConfig { Enabled = true };
        var buildEntry = new AutoBuildEntry("weldingtool", minCount: 1);
        buildConfig.Entries.Add(buildEntry);

        var buildResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = buildConfig,
            NowSeconds = 100.0,
            Machines = [fab],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = buildEntry,
                    IsCraftable = true,
                    RecipeLocked = true,
                    StorageCount = 0,
                    CandidateFabricatorIds = [fab.MachineItemId],
                    BuilderBots = [bot]
                }
            ]
        });

        buildResult.Actions.Should().BeEmpty();
        buildResult.Statuses.Should().ContainSingle();
        buildResult.Statuses[0].Status.Should().Be(AutoBuildStatusCode.RecipeLocked);

        // QualityReplace case (stocked, ReplaceLowerQuality enabled).
        var replaceConfig = new AutoBuildConfig { Enabled = true, QualityThresholdPercent = 1 };
        var replaceEntry = new AutoBuildEntry("weldingtool", minCount: 1) { ReplaceLowerQuality = true };
        replaceConfig.Entries.Add(replaceEntry);

        var replaceResult = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = replaceConfig,
            NowSeconds = 100.0,
            Machines = [fab],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = replaceEntry,
                    IsCraftable = true,
                    RecipeLocked = true,
                    SupportsQuality = true,
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems = [new StorageItemSnapshot(50, Quality: 0, ConditionPercentage: 100f, IsReserved: false, CanSafelyDeconstruct: true)],
                    CandidateFabricatorIds = [fab.MachineItemId],
                    BuilderBots = [bot]
                }
            ]
        });

        replaceResult.Actions.Should().BeEmpty();
        replaceResult.Statuses.Should().ContainSingle();
        replaceResult.Statuses[0].Status.Should().Be(AutoBuildStatusCode.RecipeLocked);
    }

    [Fact]
    public void MultiOutputBatch_InFlightBuildCoversShortfall_DoesNotDispatchSecondJob()
    {
        var config = new AutoBuildConfig { Enabled = true };
        var entry = new AutoBuildEntry("bandages", minCount: 2);
        config.Entries.Add(entry);

        var fab2 = new MachineSnapshot(201, IsFree: true, IsDeconstructor: false);
        var bot2 = MakeBot(2, "Bella", 80f);
        var req = new RecipeRequirementSnapshot(["organicfiber"], 1, 0f, 1f, UseCondition: false, "Organic Fiber");
        var fiber = new IngredientCandidateSnapshot(101, "organicfiber", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true);

        // Shortfall == 2, one in-flight Build job produces batch of 2 -> covered, no 2nd job.
        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [fab2],
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    Guid.NewGuid(), AutoBuildActionKind.Build, "bandages", 200, 1, TargetOldItemId: null, TargetDeconstructItemId: null,
                    BatchOutputAmount: 2, FabricationStarted: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = entry,
                    IsCraftable = true,
                    RecipeBatchAmount = 2,
                    StorageCount = 0,
                    CandidateFabricatorIds = [fab2.MachineItemId],
                    Requirements = [req],
                    IngredientPool = [fiber],
                    BuilderBots = [bot2]
                }
            ]
        });

        result.Actions.Should().BeEmpty();
        result.Statuses.Should().ContainSingle();
        result.Statuses[0].Status.Should().Be(AutoBuildStatusCode.Building);
    }

    [Fact]
    public void MultiOutputBatch_ShortfallExceedsInFlightBatch_DispatchesSecondJob()
    {
        var config = new AutoBuildConfig { Enabled = true };
        var entry = new AutoBuildEntry("bandages", minCount: 3);
        config.Entries.Add(entry);

        var fab2 = new MachineSnapshot(201, IsFree: true, IsDeconstructor: false);
        var bot2 = MakeBot(2, "Bella", 80f);
        var req = new RecipeRequirementSnapshot(["organicfiber"], 1, 0f, 1f, UseCondition: false, "Organic Fiber");
        var fiber = new IngredientCandidateSnapshot(101, "organicfiber", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true);

        // Shortfall == 3, one in-flight Build job produces batch of 2 -> 1 still needed, dispatches 2nd job.
        var result = AutoBuildPlanner.Evaluate(new AutoBuildPlanInput
        {
            Config = config,
            NowSeconds = 100.0,
            Machines = [fab2],
            ActiveJobs =
            [
                new ActiveJobSnapshot(
                    Guid.NewGuid(), AutoBuildActionKind.Build, "bandages", 200, 1, TargetOldItemId: null, TargetDeconstructItemId: null,
                    BatchOutputAmount: 2, FabricationStarted: true)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = entry,
                    IsCraftable = true,
                    RecipeBatchAmount = 2,
                    StorageCount = 0,
                    CandidateFabricatorIds = [fab2.MachineItemId],
                    Requirements = [req],
                    IngredientPool = [fiber],
                    BuilderBots = [bot2]
                }
            ]
        });

        result.Actions.Should().ContainSingle();
        result.Actions[0].Kind.Should().Be(AutoBuildActionKind.Build);
        result.Actions[0].MachineItemId.Should().Be(fab2.MachineItemId);
    }

    [Fact]
    public void TrySelectIngredients_ConditionBoundTolerance_MatchesNearMinAndMax()
    {
        // 0.99995 * 100 = 99.995% is within 1e-4f of MinCondition = 1f.
        var minReq = new List<RecipeRequirementSnapshot>
        {
            new(["batterycell"], 1, 1f, 1f, UseCondition: false, "Full Battery")
        };
        var nearMinPool = new List<IngredientCandidateSnapshot>
        {
            new(1, "batterycell", 0, 99.995f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 0f, IsAvailable: true)
        };
        AutoBuildPlanner.TrySelectIngredients("target", minReq, nearMinPool, [], excludedItemId: null, out var minIds, out _)
            .Should().BeTrue();
        minIds.Should().Equal([1]);

        // 0.00005 * 100 = 0.005% is within 1e-4f of MaxCondition = 0f.
        var maxReq = new List<RecipeRequirementSnapshot>
        {
            new(["fuelrod"], 1, 0f, 0f, UseCondition: false, "Empty Fuel Rod")
        };
        var nearMaxPool = new List<IngredientCandidateSnapshot>
        {
            new(2, "fuelrod", 0, 0.005f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 0f, IsAvailable: true)
        };
        AutoBuildPlanner.TrySelectIngredients("target", maxReq, nearMaxPool, [], excludedItemId: null, out var maxIds, out _)
            .Should().BeTrue();
        maxIds.Should().Equal([2]);
    }

    [Fact]
    public void TrySelectIngredients_UseCondition_AcceptsSufficientAndRejectsInsufficient()
    {
        var req = new List<RecipeRequirementSnapshot>
        {
            new(["weldingfueltank"], 1, 0.5f, 1f, UseCondition: true, "Half+ Fuel Tank")
        };

        var sufficientPool = new List<IngredientCandidateSnapshot>
        {
            new(10, "weldingfueltank", 0, 60f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 0f, IsAvailable: true)
        };
        AutoBuildPlanner.TrySelectIngredients("target", req, sufficientPool, [], excludedItemId: null, out var okIds, out _)
            .Should().BeTrue();
        okIds.Should().Equal([10]);

        var insufficientPool = new List<IngredientCandidateSnapshot>
        {
            new(11, "weldingfueltank", 0, 40f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 0f, IsAvailable: true)
        };
        AutoBuildPlanner.TrySelectIngredients("target", req, insufficientPool, [], excludedItemId: null, out _, out var missing)
            .Should().BeFalse();
        missing.Should().Be("Half+ Fuel Tank");
    }

    [Fact]
    public void TrySelectIngredients_FilteredMultiChoiceSlot_UsesAllowedOrReportsMissing()
    {
        // Simulates BuildRequirementSnapshots having filtered out "coilgunammoboxpiercing".
        var req = new List<RecipeRequirementSnapshot>
        {
            new(["coilgunammobox"], 1, 0f, 0f, UseCondition: false, "Coilgun Ammunition Box"),
            new(["lead"], 1, 0f, 1f, UseCondition: false, "Lead")
        };

        // Only excluded box + lead available -> MissingMaterials.
        var onlyExcludedPool = new List<IngredientCandidateSnapshot>
        {
            new(1, "coilgunammoboxpiercing", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 1f, IsAvailable: true),
            new(2, "lead", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 1f, IsAvailable: true)
        };
        AutoBuildPlanner.TrySelectIngredients("coilgunammobox", req, onlyExcludedPool, [], excludedItemId: null, out _, out var missing)
            .Should().BeFalse();
        missing.Should().Be("Coilgun Ammunition Box");

        // Both excluded (closer / in fab) and allowed available -> picks allowed only.
        var mixedPool = new List<IngredientCandidateSnapshot>
        {
            new(1, "coilgunammoboxpiercing", 0, 0f, IsInTargetFabricatorOrLinked: true, IsEmptyContainer: true, 0f, IsAvailable: true),
            new(2, "coilgunammobox", 0, 0f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 5f, IsAvailable: true),
            new(3, "lead", 0, 100f, IsInTargetFabricatorOrLinked: false, IsEmptyContainer: true, 1f, IsAvailable: true)
        };
        AutoBuildPlanner.TrySelectIngredients("coilgunammobox", req, mixedPool, [], excludedItemId: null, out var selected, out _)
            .Should().BeTrue();
        selected.Should().Contain(2).And.Contain(3).And.NotContain(1);
    }
}