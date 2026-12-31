using ImprovedBots.Core.AutoBuild;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class QualityRetryTrackerTests
{
    [Fact]
    public void CapsAt5Failures_Enforces120sCooldown_AndClearsOnSkillChangeOrSuccess()
    {
        var tracker = new QualityRetryTracker();
        const ushort itemId = 100;
        const int sigA = 111;
        const int sigB = 222;

        for (int i = 0; i < 4; i++)
        {
            tracker.RecordFailure(itemId, sigA, nowSeconds: 10.0 + i);
            tracker.IsOnCooldown(itemId, sigA, nowSeconds: 10.0 + i, out _).Should().BeFalse();
        }

        // 5th failure triggers 120s cooldown
        tracker.RecordFailure(itemId, sigA, nowSeconds: 20.0);
        tracker.IsOnCooldown(itemId, sigA, nowSeconds: 50.0, out double rem).Should().BeTrue();
        rem.Should().BeApproximately(90.0, 1e-3);

        // Bot skill/talent change (sigB) clears cooldown immediately
        tracker.IsOnCooldown(itemId, sigB, nowSeconds: 50.0, out _).Should().BeFalse();

        // Re-trigger cooldown for sigB and verify expiry after 120s
        for (int i = 0; i < 5; i++)
        {
            tracker.RecordFailure(itemId, sigB, nowSeconds: 60.0);
        }
        tracker.IsOnCooldown(itemId, sigB, nowSeconds: 179.0, out _).Should().BeTrue();
        tracker.IsOnCooldown(itemId, sigB, nowSeconds: 180.0, out _).Should().BeFalse();
    }

    [Fact]
    public void RecordSuccess_ClearsFailureCount()
    {
        var tracker = new QualityRetryTracker();
        for (int i = 0; i < 4; i++)
        {
            tracker.RecordFailure(42, 1, 10.0);
        }
        tracker.RecordSuccess(42);

        for (int i = 0; i < 4; i++)
        {
            tracker.RecordFailure(42, 1, 20.0);
        }
        tracker.IsOnCooldown(42, 1, 20.0, out _).Should().BeFalse();
    }
}