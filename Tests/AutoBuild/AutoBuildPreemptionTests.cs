using ImprovedBots.Core.AutoBuild;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class AutoBuildPreemptionTests
{
    private const float EmergencyCap = 89f;

    private static AutoBuildPreemptionScan Scan(params (AutoBuildCompetingObjectiveKind Kind, float Priority)[] objectives)
    {
        var scan = AutoBuildPreemptionScan.Create();
        for (int i = 0; i < objectives.Length; i++)
        {
            scan.Consider(objectives[i].Kind, objectives[i].Priority);
        }
        return scan;
    }

    [Fact]
    public void IdleOrEmpty_IsFree_AtBasePriority()
    {
        var idle = Scan((AutoBuildCompetingObjectiveKind.Idle, 1f));
        idle.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        idle.ResolveRunPriority(EmergencyCap).Should().Be(AutoBuildPreemptionScan.BasePriority);

        var none = AutoBuildPreemptionScan.Create();
        none.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        none.ResolveRunPriority(EmergencyCap).Should().Be(15f);
    }

    [Fact]
    public void LoadoutBackground_IsNotBusy_AndCraftRunsJustAboveIt()
    {
        var scan = Scan((AutoBuildCompetingObjectiveKind.LoadoutBackground, 20f));
        scan.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        scan.ResolveRunPriority(EmergencyCap).Should().Be(21f);
    }

    [Fact]
    public void LoadoutBackground_UsesLivePriorityPlusOne()
    {
        var scan = Scan((AutoBuildCompetingObjectiveKind.LoadoutBackground, 25f));
        scan.ResolveRunPriority(EmergencyCap).Should().Be(26f);
    }

    [Fact]
    public void GearUpAndRepairs_AreBusy_AndDoNotElevate()
    {
        var gearUp = Scan((AutoBuildCompetingObjectiveKind.Other, 60f));
        gearUp.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeTrue();
        gearUp.ResolveRunPriority(EmergencyCap).Should().Be(15f);

        var repair = Scan(
            (AutoBuildCompetingObjectiveKind.LoadoutBackground, 20f),
            (AutoBuildCompetingObjectiveKind.Other, 18f));
        repair.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeTrue();
        repair.ResolveRunPriority(EmergencyCap).Should().Be(15f);
    }

    [Fact]
    public void ObjectiveAtBasePriority_DoesNotBlock()
    {
        var scan = Scan((AutoBuildCompetingObjectiveKind.Other, 15f));
        scan.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        scan.ResolveRunPriority(EmergencyCap).Should().Be(15f);
    }

    [Fact]
    public void SoftObjectiveBelowBase_DoesNotBlockLoadoutPreemption()
    {
        var scan = Scan(
            (AutoBuildCompetingObjectiveKind.Other, 10f),
            (AutoBuildCompetingObjectiveKind.LoadoutBackground, 20f));
        scan.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        scan.ResolveRunPriority(EmergencyCap).Should().Be(21f);
    }

    [Fact]
    public void IdleSafeTurret_IsPreempted_UnlessAHardBlockerExists()
    {
        var turret = Scan((AutoBuildCompetingObjectiveKind.IdleSafeTurret, 62f));
        turret.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        turret.ResolveRunPriority(EmergencyCap).Should().Be(63f);

        var turretAndLoadout = Scan(
            (AutoBuildCompetingObjectiveKind.IdleSafeTurret, 62f),
            (AutoBuildCompetingObjectiveKind.LoadoutBackground, 20f));
        turretAndLoadout.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        turretAndLoadout.ResolveRunPriority(EmergencyCap).Should().Be(63f);

        var turretWithSuppressedAutonomous = Scan(
            (AutoBuildCompetingObjectiveKind.IdleSafeTurret, 62f),
            (AutoBuildCompetingObjectiveKind.Other, 30f));
        turretWithSuppressedAutonomous.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        turretWithSuppressedAutonomous.ResolveRunPriority(EmergencyCap).Should().Be(63f);

        var turretAndHigherBlocker = Scan(
            (AutoBuildCompetingObjectiveKind.IdleSafeTurret, 62f),
            (AutoBuildCompetingObjectiveKind.Other, 75f));
        turretAndHigherBlocker.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeTrue();
        turretAndHigherBlocker.ResolveRunPriority(EmergencyCap).Should().Be(15f);
    }

    [Fact]
    public void IdleSafeReactor_IsPreempted_UnlessAHardBlockerExists()
    {
        var reactor = Scan((AutoBuildCompetingObjectiveKind.IdleSafeReactor, 62f));
        reactor.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        reactor.ResolveRunPriority(EmergencyCap).Should().Be(63f);

        var reactorAndLoadout = Scan(
            (AutoBuildCompetingObjectiveKind.IdleSafeReactor, 62f),
            (AutoBuildCompetingObjectiveKind.LoadoutBackground, 20f));
        reactorAndLoadout.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        reactorAndLoadout.ResolveRunPriority(EmergencyCap).Should().Be(63f);

        var reactorWithSuppressedAutonomous = Scan(
            (AutoBuildCompetingObjectiveKind.IdleSafeReactor, 62f),
            (AutoBuildCompetingObjectiveKind.Other, 30f));
        reactorWithSuppressedAutonomous.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeFalse();
        reactorWithSuppressedAutonomous.ResolveRunPriority(EmergencyCap).Should().Be(63f);

        var reactorAndHigherBlocker = Scan(
            (AutoBuildCompetingObjectiveKind.IdleSafeReactor, 62f),
            (AutoBuildCompetingObjectiveKind.Other, 75f));
        reactorAndHigherBlocker.IsGenuinelyBusy(hasActiveAutoBuildJob: false).Should().BeTrue();
        reactorAndHigherBlocker.ResolveRunPriority(EmergencyCap).Should().Be(15f);
    }

    [Fact]
    public void RunPriority_IsCappedBelowEmergencies()
    {
        var scan = Scan((AutoBuildCompetingObjectiveKind.IdleSafeTurret, 100f));
        scan.ResolveRunPriority(EmergencyCap).Should().Be(EmergencyCap);
    }

    [Fact]
    public void ActiveAutoBuildJob_IsBusy_EvenWhenOtherwiseIdle()
    {
        var scan = Scan((AutoBuildCompetingObjectiveKind.Idle, 1f));
        scan.IsGenuinelyBusy(hasActiveAutoBuildJob: true).Should().BeTrue();
        scan.ResolveRunPriority(EmergencyCap).Should().Be(15f);
    }
}
