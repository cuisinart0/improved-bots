using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Tests.LootCorpses;

public sealed class LootCorpsesConfigTests
{
    [Fact]
    public void MetersToDisplayUnits_UsesBarotraumaRatio()
    {
        LootCorpsesConfig.MetersToDisplayUnits(100f).Should().Be(10000f);
        LootCorpsesConfig.MetersToDisplayUnits(10f).Should().Be(1000f);
        LootCorpsesConfig.MetersToDisplayUnits(300f).Should().Be(30000f);
    }

    [Fact]
    public void ClampRangeMeters_EnforcesBoundsAndHandlesNaN()
    {
        LootCorpsesConfig.ClampRangeMeters(1f).Should().Be(LootCorpsesConfig.MinRangeMeters);
        LootCorpsesConfig.ClampRangeMeters(999f).Should().Be(LootCorpsesConfig.MaxRangeMeters);
        LootCorpsesConfig.ClampRangeMeters(float.NaN).Should().Be(LootCorpsesConfig.DefaultRangeMeters);
        LootCorpsesConfig.ClampRangeMeters(float.PositiveInfinity).Should().Be(LootCorpsesConfig.DefaultRangeMeters);
    }

    [Fact]
    public void DistanceSquaredToBounds_ComputesZeroInsideAndAccurateOutside()
    {
        var bounds = new WorldBounds(-500f, -200f, 500f, 200f);

        LootCorpsesConfig.DistanceSquaredToBounds(0f, 0f, bounds).Should().Be(0f);
        LootCorpsesConfig.DistanceSquaredToBounds(800f, 0f, bounds).Should().Be(300f * 300f);
        LootCorpsesConfig.DistanceSquaredToBounds(800f, 600f, bounds).Should().Be(300f * 300f + 400f * 400f);

        LootCorpsesConfig.IsWithinRange(800f, 600f, bounds, 500f).Should().BeTrue();
        LootCorpsesConfig.IsWithinRange(801f, 600f, bounds, 500f).Should().BeFalse();
    }

    [Fact]
    public void ScooterDefaults_AreEnabledWithHealthyBatteryThreshold()
    {
        LootCorpsesConfig.DefaultUseDivingScooter.Should().BeTrue();
        LootCorpsesConfig.PreferredScooterBatteryPercent.Should().Be(20f);
    }
}