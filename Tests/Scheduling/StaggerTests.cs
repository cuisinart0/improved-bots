using ImprovedBots.Core.Scheduling;

namespace ImprovedBots.Tests.Scheduling;

public sealed class StaggerTests
{
    [Fact]
    public void Offset_IsWithinInterval()
    {
        for (uint key = 0; key < 10_000; key++)
        {
            Stagger.PhaseOffset(key, 2f).Should().BeInRange(0f, 1.99999f);
        }
    }

    [Fact]
    public void Offset_IsDeterministic()
    {
        Stagger.PhaseOffset(1234, 2f).Should().Be(Stagger.PhaseOffset(1234, 2f));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(100u)]
    [InlineData(4000u)]
    public void ConsecutiveKeys_AreSpreadAcrossInterval(uint firstKey)
    {
        const int count = 10;
        const float interval = 2f;
        var buckets = new int[count];

        for (uint i = 0; i < count; i++)
        {
            float offset = Stagger.PhaseOffset(firstKey + i, interval);
            buckets[(int)(offset / interval * count)]++;
        }

        // 10 bots on a 2 s interval: no 0.2 s window gets more than 2 of them.
        buckets.Should().OnlyContain(n => n <= 2);
    }

    [Fact]
    public void InvalidInterval_Throws()
    {
        var act = () => Stagger.PhaseOffset(1, 0f);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}