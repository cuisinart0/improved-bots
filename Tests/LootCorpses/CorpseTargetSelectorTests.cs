using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Tests.LootCorpses;

public sealed class CorpseTargetSelectorTests
{
    private static readonly WorldBounds SubBounds = new(-1000f, -500f, 1000f, 500f);

    [Fact]
    public void IsEligible_FiltersEmptyFriendlyOutpostReservedSkippedAndOutOfRange()
    {
        var reservations = new CorpseReservationManager();
        reservations.TryReserve(10, botId: 99, now: 100.0);
        var skipped = new HashSet<ushort> { 11 };

        var valid = new CorpseCandidateSnapshot(1, 2000f, 0f, HasLootableItems: true, IsFriendlyCrewOrOutpostNpc: false, IsInAllowedSubOrOutpost: false);
        var empty = valid with { CharacterId = 2, HasLootableItems = false };
        var friendly = valid with { CharacterId = 3, IsFriendlyCrewOrOutpostNpc = true };
        var inOutpost = valid with { CharacterId = 4, IsInAllowedSubOrOutpost = true };
        var reserved = valid with { CharacterId = 10 };
        var skippedItem = valid with { CharacterId = 11 };
        var tooFar = valid with { CharacterId = 12, WorldX = 12000f };

        CorpseTargetSelector.IsEligible(in valid, SubBounds, 10000f, 1, reservations, skipped, 100.0).Should().BeTrue();
        CorpseTargetSelector.IsEligible(in empty, SubBounds, 10000f, 1, reservations, skipped, 100.0).Should().BeFalse();
        CorpseTargetSelector.IsEligible(in friendly, SubBounds, 10000f, 1, reservations, skipped, 100.0).Should().BeFalse();
        CorpseTargetSelector.IsEligible(in inOutpost, SubBounds, 10000f, 1, reservations, skipped, 100.0).Should().BeFalse();
        CorpseTargetSelector.IsEligible(in reserved, SubBounds, 10000f, 1, reservations, skipped, 100.0).Should().BeFalse();
        CorpseTargetSelector.IsEligible(in skippedItem, SubBounds, 10000f, 1, reservations, skipped, 100.0).Should().BeFalse();
        CorpseTargetSelector.IsEligible(in tooFar, SubBounds, 10000f, 1, reservations, skipped, 100.0).Should().BeFalse();
    }

    [Fact]
    public void SelectNearest_PicksClosestEligibleCorpseFromBotPosition()
    {
        var reservations = new CorpseReservationManager();
        var candidates = new[]
        {
            new CorpseCandidateSnapshot(1, 5000f, 0f, HasLootableItems: true, IsFriendlyCrewOrOutpostNpc: false, IsInAllowedSubOrOutpost: false),
            new CorpseCandidateSnapshot(2, 2000f, 0f, HasLootableItems: true, IsFriendlyCrewOrOutpostNpc: false, IsInAllowedSubOrOutpost: false),
            new CorpseCandidateSnapshot(3, 1500f, 0f, HasLootableItems: false, IsFriendlyCrewOrOutpostNpc: false, IsInAllowedSubOrOutpost: false) // empty
        };

        var selected = CorpseTargetSelector.SelectNearest(
            candidates, botX: 1100f, botY: 0f, SubBounds, 10000f, botId: 1, reservations, skippedIds: null, now: 0.0);

        selected.Should().NotBeNull();
        selected!.Value.CharacterId.Should().Be(2);
    }

    [Fact]
    public void IsStillValidActiveTarget_AppliesHysteresisForBoundaryDrift()
    {
        var reservations = new CorpseReservationManager();
        // MaxX = 1000, range = 10000 => boundary at X = 11000; hysteresis = 1500 => valid up to 12500.
        var drifting = new CorpseCandidateSnapshot(5, 11800f, 0f, HasLootableItems: true, IsFriendlyCrewOrOutpostNpc: false, IsInAllowedSubOrOutpost: false);

        CorpseTargetSelector.IsEligible(in drifting, SubBounds, 10000f, 1, reservations, skippedIds: null, 0.0).Should().BeFalse();
        CorpseTargetSelector.IsStillValidActiveTarget(in drifting, SubBounds, 10000f, 1500f, 1, reservations, 0.0).Should().BeTrue();
    }
}