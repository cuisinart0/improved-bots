using ImprovedBots.Core.AutoBuild;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class BestBotIneligibilityGraceTrackerTests
{
    [Fact]
    public void ShouldWait_WhileWithinGrace_ThenAllowsFallback()
    {
        var tracker = new BestBotIneligibilityGraceTracker();
        tracker.Update("fuelrod", absoluteBestBotId: 10, absoluteBestEligible: false, nowSeconds: 100.0);

        tracker.ShouldWait("fuelrod", 10, nowSeconds: 130.0, graceSeconds: 60f, out double remaining)
            .Should().BeTrue();
        remaining.Should().BeApproximately(30.0, 1e-6);

        tracker.ShouldWait("fuelrod", 10, nowSeconds: 160.0, graceSeconds: 60f, out _)
            .Should().BeFalse();
    }

    [Fact]
    public void Update_ClearsWait_WhenPreferredBecomesEligibleAgain()
    {
        var tracker = new BestBotIneligibilityGraceTracker();
        tracker.Update("fuelrod", 10, absoluteBestEligible: false, nowSeconds: 100.0);
        tracker.Update("fuelrod", 10, absoluteBestEligible: true, nowSeconds: 110.0);

        tracker.ShouldWait("fuelrod", 10, nowSeconds: 120.0, graceSeconds: 60f, out _)
            .Should().BeFalse();
    }

    [Fact]
    public void Update_ResetsTimer_WhenPreferredBotChanges()
    {
        var tracker = new BestBotIneligibilityGraceTracker();
        tracker.Update("fuelrod", 10, absoluteBestEligible: false, nowSeconds: 100.0);
        tracker.Update("fuelrod", 20, absoluteBestEligible: false, nowSeconds: 150.0);

        tracker.ShouldWait("fuelrod", 20, nowSeconds: 180.0, graceSeconds: 60f, out double remaining)
            .Should().BeTrue();
        remaining.Should().BeApproximately(30.0, 1e-6);
    }

    [Fact]
    public void ShouldWait_IsFalse_WhenGraceIsZero()
    {
        var tracker = new BestBotIneligibilityGraceTracker();
        tracker.Update("fuelrod", 10, absoluteBestEligible: false, nowSeconds: 100.0);

        tracker.ShouldWait("fuelrod", 10, nowSeconds: 101.0, graceSeconds: 0f, out _)
            .Should().BeFalse();
    }

    [Fact]
    public void GraceTimers_AreIndependentPerEntryKey()
    {
        var tracker = new BestBotIneligibilityGraceTracker();
        string unpinnedKey = AutoBuildEntry.BuildEntryKey("fuelrod", 0);
        string pinnedKey = AutoBuildEntry.BuildEntryKey("fuelrod", 12345u);

        tracker.Update(unpinnedKey, 10, absoluteBestEligible: false, nowSeconds: 100.0);
        tracker.Update(pinnedKey, 10, absoluteBestEligible: false, nowSeconds: 140.0);
        tracker.Update(unpinnedKey, 10, absoluteBestEligible: true, nowSeconds: 145.0);

        tracker.ShouldWait(unpinnedKey, 10, nowSeconds: 150.0, graceSeconds: 60f, out _)
            .Should().BeFalse();
        tracker.ShouldWait(pinnedKey, 10, nowSeconds: 150.0, graceSeconds: 60f, out double remaining)
            .Should().BeTrue();
        remaining.Should().BeApproximately(50.0, 1e-6);
    }
}
