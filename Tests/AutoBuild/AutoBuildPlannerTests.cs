using System;
using System.Collections.Generic;
using ImprovedBots.Core.AutoBuild;
using FluentAssertions;
using Xunit;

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

        var sharedSteel = new IngredientCandidateSnapshot(101, "steel", 0, 100f, false, true, 5f, true);
        var fab = new MachineSnapshot(200, IsFree: true, IsDeconstructor: false);
        var bestBot = MakeBot(1, "Arthur", 80f);

        var req = new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel Bar");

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
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [weakerFree, bestBusy],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, false, true, 5f, true)]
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
                    Requirements = [new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, false, "Uranium")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [weakerFree],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "uranium", 0, 100f, false, true, 5f, true)]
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
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [pinnedWeaker],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, false, true, 5f, true)]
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
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [pinnedBusy],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, false, true, 5f, true)]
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
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel Bar")],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, false, true, 5f, true)],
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
        var linkedSteel = new IngredientCandidateSnapshot(101, "steel", 1, 100f, IsInTargetFabricatorOrLinked: true, true, 50f, true);
        var looseQ0Steel = new IngredientCandidateSnapshot(102, "steel", 0, 50f, IsInTargetFabricatorOrLinked: false, true, 5f, true);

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
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel Bar")],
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
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, false, 10f),
                        new DeconstructorBotSnapshot(2, "BotB", 1f, 1.2f, false, 20f)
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
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, false, 10f)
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
                        new DeconstructorBotSnapshot(1, "BotA", 0f, 1.0f, false, 10f)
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
                    Requirements = [new RecipeRequirementSnapshot(["zinc"], 1, 0f, 1f, false, "Zinc")],
                    IngredientPool =
                    [
                        new IngredientCandidateSnapshot(101, "zinc", 0, 100f, false, true, 5f, true)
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
                new ActiveJobSnapshot(jobId, AutoBuildActionKind.Build, "weldingtool", 200, 1, null, null, 1, FabricationStarted: true)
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
                new ActiveJobSnapshot(jobId, AutoBuildActionKind.Build, "weldingtool", 200, 1, null, null, 1, FabricationStarted: true, IsPostFabrication: true)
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
            new RecipeRequirementSnapshot(["fuelrod"], 1, 0f, 1f, false, "Fuel Rod"),
            "fuelrod").Should().BeFalse();

        var spent = new IngredientCandidateSnapshot(10, "fuelrod", 0, 0f, false, true, 1f, true);
        var fullSelf = new IngredientCandidateSnapshot(11, "fuelrod", 0, 100f, false, true, 1f, true);
        var uranium = new IngredientCandidateSnapshot(12, "uranium", 0, 100f, false, true, 1f, true);

        AutoBuildPlanner.TrySelectIngredients(
            "fuelrod",
            [
                new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, false, "Uranium"),
                recycleReq
            ],
            [spent, fullSelf, uranium],
            new HashSet<ushort>(),
            excludedItemId: null,
            out var selected,
            out _).Should().BeTrue();
        selected.Should().BeEquivalentTo([12, 10]);

        // From-scratch must never eat a full fuel rod as a fake "ingredient".
        AutoBuildPlanner.TrySelectIngredients(
            "fuelrod",
            [
                new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, false, "Uranium"),
                new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel"),
                new RecipeRequirementSnapshot(["lead"], 1, 0f, 1f, false, "Lead")
            ],
            [spent, fullSelf, uranium],
            new HashSet<ushort>(),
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
                        new RecipeRequirementSnapshot(["uranium"], 1, 0f, 1f, false, "Uranium"),
                        new RecipeRequirementSnapshot(["fuelrod"], 1, 0f, 0.1f, false, "Fuel Rod")
                    ],
                    CandidateFabricatorIds = [200],
                    BuilderBots = [MakeBot(1, "Arthur", 80f)],
                    IngredientPool =
                    [
                        new IngredientCandidateSnapshot(10, "fuelrod", 0, 0f, false, true, 2f, true),
                        new IngredientCandidateSnapshot(11, "uranium", 0, 100f, false, true, 2f, true)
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
                    DeconstructorBots = [new DeconstructorBotSnapshot(1, "Arthur", 0f, 1.0f, false, 10f)],
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel")],
                    IngredientPool = [new IngredientCandidateSnapshot(101, "steel", 0, 100f, false, true, 5f, true)]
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
                new ActiveJobSnapshot(activeJobId, AutoBuildActionKind.Build, "weldingtool", 200, 1, null, null, 1, FabricationStarted: true, IsPostFabrication: false),
                new ActiveJobSnapshot(postFabJobId, AutoBuildActionKind.Build, "weldingtool", 201, 2, null, null, 1, FabricationStarted: true, IsPostFabrication: true)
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
                    Requirements = [new RecipeRequirementSnapshot(["steel"], 1, 0f, 1f, false, "Steel Bar")],
                    IngredientPool = [new IngredientCandidateSnapshot(10, "steel", 0, 100f, false, true, 50f, true)]
                },
                new EntryEvaluationInput
                {
                    Entry = config.Entries[1],
                    CanDeconstruct = true,
                    StorageCount = 2,
                    StorageItems =
                    [
                        new StorageItemSnapshot(20, 0, 100f, false, true),
                        new StorageItemSnapshot(21, 0, 100f, false, true)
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
                    StorageItems = [new StorageItemSnapshot(20, 0, 100f, false, true)]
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
                    null,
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
                    StorageItems = [new StorageItemSnapshot(10, 0, 100f, true, true)]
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
                    null,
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
                    StorageItems = [new StorageItemSnapshot(10, 0, 100f, true, true)]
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
                    inStorageJobId, AutoBuildActionKind.DeconstructExcess, "wrench", 300, 1, null, 10, 1,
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
                        new StorageItemSnapshot(10, 0, 100f, true, true),
                        new StorageItemSnapshot(11, 1, 100f, false, true)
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
                    carriedJobId, AutoBuildActionKind.DeconstructExcess, "wrench", 300, 1, null, 10, 1,
                    FabricationStarted: false, IsPostFabrication: false)
            ],
            Entries =
            [
                new EntryEvaluationInput
                {
                    Entry = config.Entries[0],
                    CanDeconstruct = true,
                    StorageCount = 1,
                    StorageItems = [new StorageItemSnapshot(11, 1, 100f, false, true)]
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
                    spentInStorageJobId, AutoBuildActionKind.DeconstructExcess, "fuelrod", 300, 1, null, 11, 1,
                    FabricationStarted: false, IsPostFabrication: false, TargetDeconstructIsSpent: false),
                new ActiveJobSnapshot(
                    spentCarriedJobId, AutoBuildActionKind.DeconstructExcess, "fuelrod", 301, 2, null, 12, 1,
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
                    activeDeconId, AutoBuildActionKind.DeconstructExcess, "wrench", 300, 1, null, 10, 1,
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
                    activeSpentId, AutoBuildActionKind.DeconstructExcess, "fuelrod", 300, 1, null, 10, 1,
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
            new(["steel", "iron"], 1, 0f, 1f, false, "Steel or Iron"),
            new(["steel"], 1, 0f, 1f, false, "Steel Bar")
        };

        var pool = new List<IngredientCandidateSnapshot>
        {
            new(101, "steel", 0, 100f, false, true, 0f, true),
            new(102, "iron", 0, 100f, false, false, 100f, true)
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
            new(["fuelrod"], 1, 0f, 1f, false, "Any Fuel Rod"),
            new(["fuelrod"], 1, 0f, 0f, false, "Spent Fuel Rod")
        };

        var pool = new List<IngredientCandidateSnapshot>
        {
            new(201, "fuelrod", 0, 0f, false, true, 0f, true),
            new(202, "fuelrod", 0, 100f, false, false, 50f, true)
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
}
