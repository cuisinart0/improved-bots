using FluentAssertions;
using ImprovedBots.Core.RepairSafety;
using Xunit;

namespace ImprovedBots.Tests.RepairSafety;

public class RepairRiskEvaluatorTests
{
    [Fact]
    public void GuaranteedSuccess_IsNeverBlocked_EvenAtVeryLowHealth()
    {
        bool blocked = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 5f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.5f,
            estimatedFailVitalityLoss: 50f,
            minPostFailureHealthPercent: 15f,
            out float projected,
            out _);

        blocked.Should().BeFalse();
        projected.Should().Be(5f);
    }

    [Fact]
    public void ZeroFailDamage_IsNeverBlocked_EvenWhenUnskilled()
    {
        bool blocked = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 10f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.1f,
            estimatedFailVitalityLoss: 0f,
            minPostFailureHealthPercent: 15f,
            out _,
            out _);

        blocked.Should().BeFalse();
    }

    [Fact]
    public void Abyssal5xFailure_AllowedAtFullHealth_BlockedAfterFirstShock()
    {
        // Abyssal (5x): ~50 HP burn per failed electrical repair.
        // At 100 HP: 100 - 50 = 50 > 15 -> allowed to attempt once.
        bool firstAttemptBlocked = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 100f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.35f,
            estimatedFailVitalityLoss: 50f,
            minPostFailureHealthPercent: 15f,
            out float projected1,
            out float floor);

        firstAttemptBlocked.Should().BeFalse();
        projected1.Should().Be(50f);
        floor.Should().Be(15f);

        // After taking 50 HP burn: 50 - 50 = 0 <= 15 -> blocked!
        bool secondAttemptBlocked = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 50f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.35f,
            estimatedFailVitalityLoss: 50f,
            minPostFailureHealthPercent: 15f,
            out float projected2,
            out _);

        secondAttemptBlocked.Should().BeTrue();
        projected2.Should().Be(0f);
    }

    [Fact]
    public void Normal1xFailure_AllowsRetriesUntilNearSafetyFloor()
    {
        // Normal (1x): ~10 HP burn per failed repair.
        // At 40 HP: 40 - 10 = 30 > 15 -> allowed.
        bool at40Blocked = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 40f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.3f,
            estimatedFailVitalityLoss: 10f,
            minPostFailureHealthPercent: 15f,
            out _,
            out _);

        at40Blocked.Should().BeFalse();

        // At 25 HP: 25 - 10 = 15 <= 15 -> blocked.
        bool at25Blocked = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 25f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.3f,
            estimatedFailVitalityLoss: 10f,
            minPostFailureHealthPercent: 15f,
            out float projected,
            out _);

        at25Blocked.Should().BeTrue();
        projected.Should().Be(15f);
    }

    [Fact]
    public void ZeroPercentMargin_BlocksExactlyAtUnconsciousness()
    {
        bool survivesWith1Hp = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 51f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.25f,
            estimatedFailVitalityLoss: 50f,
            minPostFailureHealthPercent: 0f,
            out _,
            out _);

        survivesWith1Hp.Should().BeFalse();

        bool knocksOut = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality: 50f,
            maxVitality: 100f,
            repairDegreeOfSuccess: 0.25f,
            estimatedFailVitalityLoss: 50f,
            minPostFailureHealthPercent: 0f,
            out _,
            out _);

        knocksOut.Should().BeTrue();
    }

    [Fact]
    public void ComputeEffectiveStrength_AppliesArmorAndResistance()
    {
        // 25 base burn * 0.5 suit armor * (1 - 0.2 talent resistance) = 10
        float eff = RepairRiskEvaluator.ComputeEffectiveStrength(25f, 0.5f, 0.2f);
        eff.Should().BeApproximately(10f, 0.001f);
    }

    [Fact]
    public void ClampMinPostFailureHealthPercent_RespectsBounds()
    {
        RepairSafetyConfig.ClampMinPostFailureHealthPercent(-10f).Should().Be(0f);
        RepairSafetyConfig.ClampMinPostFailureHealthPercent(80f).Should().Be(50f);
        RepairSafetyConfig.ClampMinPostFailureHealthPercent(float.NaN).Should().Be(RepairSafetyConfig.DefaultMinPostFailureHealthPercent);
    }
}
