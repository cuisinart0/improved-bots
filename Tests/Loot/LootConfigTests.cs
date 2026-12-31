using ImprovedBots.Core.Loot;
using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Tests.Loot;

public sealed class LootConfigTests
{
    [Fact]
    public void MetersToDisplayUnits_UsesBarotraumaRatioAndClamps()
    {
        LootConfig.MetersToDisplayUnits(100f).Should().Be(10000f);
        LootConfig.MetersToDisplayUnits(10f).Should().Be(1000f);
        LootConfig.MetersToDisplayUnits(300f).Should().Be(30000f);
        LootConfig.ClampRangeMeters(1f).Should().Be(10f);
        LootConfig.ClampRangeMeters(999f).Should().Be(300f);
        LootConfig.ClampRangeMeters(float.NaN).Should().Be(LootConfig.DefaultRangeMeters);
    }

    [Fact]
    public void IsWithinRange_MeasuresFromSubAabbBorders()
    {
        var bounds = new WorldBounds(-500f, -200f, 500f, 200f);
        LootConfig.DistanceSquaredToBounds(0f, 0f, bounds).Should().Be(0f);
        LootConfig.IsWithinRange(1500f, 0f, bounds, 1000f).Should().BeTrue();
        LootConfig.IsWithinRange(1501f, 0f, bounds, 1000f).Should().BeFalse();
    }
}