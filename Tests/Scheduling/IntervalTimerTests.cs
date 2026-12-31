using ImprovedBots.Core.Scheduling;

namespace ImprovedBots.Tests.Scheduling;

public sealed class IntervalTimerTests
{
    [Fact]
    public void FiresOnFirstTick_WhenNoInitialDelay()
    {
        var timer = new IntervalTimer(2f);

        timer.Tick(0f).Should().BeTrue();
    }

    [Fact]
    public void FiresEveryInterval()
    {
        var timer = new IntervalTimer(2f);
        var firedAt = new List<float>();

        for (int i = 0; i <= 12; i++)
        {
            float time = i * 0.5f;
            if (timer.Tick(i == 0 ? 0f : 0.5f)) { firedAt.Add(time); }
        }

        firedAt.Should().Equal(0f, 2f, 4f, 6f);
    }

    [Fact]
    public void RespectsInitialDelay()
    {
        var timer = new IntervalTimer(2f, initialDelay: 1f);

        timer.Tick(0.5f).Should().BeFalse();
        timer.Tick(0.5f).Should().BeTrue();
        timer.Tick(1.5f).Should().BeFalse();
        timer.Tick(0.5f).Should().BeTrue();
    }

    [Fact]
    public void InitialDelay_IsClampedToInterval()
    {
        var timer = new IntervalTimer(2f, initialDelay: 10f);

        timer.Tick(1.5f).Should().BeFalse();
        timer.Tick(0.5f).Should().BeTrue();
    }

    [Fact]
    public void LongFrame_FiresOnce_AndDropsBacklog()
    {
        var timer = new IntervalTimer(2f, initialDelay: 2f);

        timer.Tick(11f).Should().BeTrue();
        timer.Accumulated.Should().BeLessThan(2f);
        timer.Tick(0f).Should().BeFalse();
    }

    [Fact]
    public void Wake_ForcesNextTick_ThenRestartsInterval()
    {
        var timer = new IntervalTimer(2f, initialDelay: 2f);
        timer.Tick(0.5f).Should().BeFalse();

        timer.Wake();

        timer.Tick(0f).Should().BeTrue();
        timer.Tick(1.9f).Should().BeFalse();
        timer.Tick(0.1f).Should().BeTrue();
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidDeltaTime_IsIgnored(float deltaTime)
    {
        var timer = new IntervalTimer(2f, initialDelay: 2f);

        timer.Tick(deltaTime).Should().BeFalse();
        timer.Accumulated.Should().Be(0f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-2f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidInterval_Throws(float interval)
    {
        var act = () => new IntervalTimer(interval);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Reset_RestartsFromZero()
    {
        var timer = new IntervalTimer(2f, initialDelay: 2f);
        timer.Tick(1.5f);

        timer.Reset();

        timer.Tick(1.5f).Should().BeFalse();
        timer.Tick(0.5f).Should().BeTrue();
    }
}