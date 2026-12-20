using FluentAssertions;
using ImprovedBots.Core.MineResources;
using ImprovedBots.Core.Spatial;
using Xunit;

namespace ImprovedBots.Tests.MineResources;

public sealed class MineResourcesConfigTests
{
    [Theory]
    [InlineData(float.NaN, MineResourcesConfig.DefaultRangeMeters)]
    [InlineData(float.PositiveInfinity, MineResourcesConfig.DefaultRangeMeters)]
    [InlineData(float.NegativeInfinity, MineResourcesConfig.DefaultRangeMeters)]
    [InlineData(0f, MineResourcesConfig.MinRangeMeters)]
    [InlineData(5f, MineResourcesConfig.MinRangeMeters)]
    [InlineData(125f, 125f)]
    [InlineData(500f, MineResourcesConfig.MaxRangeMeters)]
    public void ClampRangeMeters_ClampsAndHandlesNonFiniteValues(float input, float expected)
    {
        MineResourcesConfig.ClampRangeMeters(input).Should().Be(expected);
    }

    [Fact]
    public void MetersToDisplayUnits_UsesClampAndScale()
    {
        MineResourcesConfig.MetersToDisplayUnits(100f).Should().Be(10000f);
        MineResourcesConfig.MetersToDisplayUnits(500f).Should().Be(MineResourcesConfig.MaxRangeMeters * MineResourcesConfig.DisplayUnitsPerMeter);
    }
}
