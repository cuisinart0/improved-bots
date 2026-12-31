using ImprovedBots.Core.LootCorpses;

namespace ImprovedBots.Tests.LootCorpses;

public sealed class ScooterSelectorTests
{
    private static ScooterCandidateSnapshot MakeScooter(
        ushort id,
        float x = 0f,
        float y = 0f,
        float batteryPercent = 100f,
        int quality = 0,
        bool fitsInAnySlot = true,
        bool providesCargoSlots = false,
        bool reserved = false) =>
        new(id, x, y, batteryPercent, quality, fitsInAnySlot, providesCargoSlots, reserved);

    [Fact]
    public void SelectBest_SkipsUnchargedAndReservedScooters()
    {
        var candidates = new List<ScooterCandidateSnapshot>
        {
            MakeScooter(1, x: 10f, batteryPercent: 0f),
            MakeScooter(2, x: 20f, batteryPercent: 100f, reserved: true),
            MakeScooter(3, x: 200f, batteryPercent: 80f)
        };

        var chosen = ScooterSelector.SelectBest(candidates, 0f, 0f, botEmptyLootSlots: 4);

        chosen.Should().NotBeNull();
        chosen!.Value.ItemId.Should().Be(3);
    }

    [Fact]
    public void SelectBest_SkipsPocketScooterWhenBotHasLessThanTwoEmptySlots_UnlessCargoScooter()
    {
        var pocketOnly = new List<ScooterCandidateSnapshot>
        {
            MakeScooter(1, x: 10f, batteryPercent: 100f, providesCargoSlots: false)
        };

        ScooterSelector.SelectBest(pocketOnly, 0f, 0f, botEmptyLootSlots: 1).Should().BeNull();
        ScooterSelector.SelectBest(pocketOnly, 0f, 0f, botEmptyLootSlots: 2).Should().NotBeNull();

        var withCargo = new List<ScooterCandidateSnapshot>
        {
            MakeScooter(2, x: 10f, batteryPercent: 100f, fitsInAnySlot: false, providesCargoSlots: true)
        };

        var chosenCargo = ScooterSelector.SelectBest(withCargo, 0f, 0f, botEmptyLootSlots: 1);
        chosenCargo.Should().NotBeNull();
        chosenCargo!.Value.ItemId.Should().Be(2);
    }

    [Fact]
    public void SelectBest_PrefersHealthyBatteryOverCloserLowBattery()
    {
        var candidates = new List<ScooterCandidateSnapshot>
        {
            MakeScooter(1, x: 10f, batteryPercent: 15f),
            MakeScooter(2, x: 500f, batteryPercent: 25f)
        };

        var chosen = ScooterSelector.SelectBest(candidates, 0f, 0f, botEmptyLootSlots: 4);

        chosen.Should().NotBeNull();
        chosen!.Value.ItemId.Should().Be(2);
    }

    [Fact]
    public void SelectBest_PicksNearestWithinSameBatteryTier_AndBreaksTiesDeterministically()
    {
        var candidates = new List<ScooterCandidateSnapshot>
        {
            MakeScooter(10, x: 300f, batteryPercent: 90f, quality: 2),
            MakeScooter(11, x: 100f, batteryPercent: 60f, quality: 0),
            MakeScooter(12, x: 100f, batteryPercent: 80f, quality: 0),
            MakeScooter(13, x: 100f, batteryPercent: 80f, quality: 1)
        };

        var chosen = ScooterSelector.SelectBest(candidates, 0f, 0f, botEmptyLootSlots: 4);

        chosen.Should().NotBeNull();
        chosen!.Value.ItemId.Should().Be(13);
    }
}