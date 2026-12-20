using System.Collections.Generic;
using FluentAssertions;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.MineResources;
using ImprovedBots.Core.Spatial;
using Xunit;

namespace ImprovedBots.Tests.MineResources;

public sealed class ResourceTargetSelectorTests
{
    private static readonly WorldBounds SubBounds = new(-1000f, -500f, 1000f, 500f);

    [Fact]
    public void IsEligible_FiltersInsideSubPlantsCutterRequirementReservedSkippedAndOutOfRange()
    {
        var reservations = new ResourceReservationManager();
        reservations.TryReserve(10, botId: 99, now: 100.0);
        var skipped = new HashSet<ushort> { 11 };

        var attachedOre = new ResourceCandidateSnapshot(1, 2000f, 0f, RequiresPlasmaCutter: true, IsPlant: false, IsInsideSubOrOutpost: false);
        var looseOre = attachedOre with { ItemId = 2, RequiresPlasmaCutter = false };
        var plant = attachedOre with { ItemId = 3, RequiresPlasmaCutter = false, IsPlant = true };
        var insideSub = attachedOre with { ItemId = 4, IsInsideSubOrOutpost = true };
        var reserved = attachedOre with { ItemId = 10 };
        var skippedItem = attachedOre with { ItemId = 11 };
        var tooFar = attachedOre with { ItemId = 12, WorldX = 12000f };

        ResourceTargetSelector.IsEligible(in attachedOre, SubBounds, 10000f, hasUsableCutter: true, includePlants: true, 1, reservations, skipped, 100.0).Should().BeTrue();
        ResourceTargetSelector.IsEligible(in attachedOre, SubBounds, 10000f, hasUsableCutter: false, includePlants: true, 1, reservations, skipped, 100.0).Should().BeFalse();
        ResourceTargetSelector.IsEligible(in looseOre, SubBounds, 10000f, hasUsableCutter: false, includePlants: true, 1, reservations, skipped, 100.0).Should().BeTrue();
        ResourceTargetSelector.IsEligible(in plant, SubBounds, 10000f, hasUsableCutter: false, includePlants: true, 1, reservations, skipped, 100.0).Should().BeTrue();
        ResourceTargetSelector.IsEligible(in plant, SubBounds, 10000f, hasUsableCutter: true, includePlants: false, 1, reservations, skipped, 100.0).Should().BeFalse();
        ResourceTargetSelector.IsEligible(in insideSub, SubBounds, 10000f, hasUsableCutter: true, includePlants: true, 1, reservations, skipped, 100.0).Should().BeFalse();
        ResourceTargetSelector.IsEligible(in reserved, SubBounds, 10000f, hasUsableCutter: true, includePlants: true, 1, reservations, skipped, 100.0).Should().BeFalse();
        ResourceTargetSelector.IsEligible(in skippedItem, SubBounds, 10000f, hasUsableCutter: true, includePlants: true, 1, reservations, skipped, 100.0).Should().BeFalse();
        ResourceTargetSelector.IsEligible(in tooFar, SubBounds, 10000f, hasUsableCutter: true, includePlants: true, 1, reservations, skipped, 100.0).Should().BeFalse();
    }

    [Fact]
    public void SelectNearest_PicksClosestEligibleResourceFromBotPosition()
    {
        var reservations = new ResourceReservationManager();
        var candidates = new[]
        {
            new ResourceCandidateSnapshot(1, 5000f, 0f, RequiresPlasmaCutter: true, IsPlant: false, IsInsideSubOrOutpost: false),
            new ResourceCandidateSnapshot(2, 2000f, 0f, RequiresPlasmaCutter: false, IsPlant: true, IsInsideSubOrOutpost: false),
            new ResourceCandidateSnapshot(3, 1500f, 0f, RequiresPlasmaCutter: true, IsPlant: false, IsInsideSubOrOutpost: false)
        };

        var selectedNoCutter = ResourceTargetSelector.SelectNearest(
            candidates, botX: 1100f, botY: 0f, SubBounds, 10000f, hasUsableCutter: false, includePlants: true, botId: 1, reservations, skippedIds: null, now: 0.0);

        selectedNoCutter.Should().NotBeNull();
        selectedNoCutter!.Value.ItemId.Should().Be(2);

        var selectedWithCutter = ResourceTargetSelector.SelectNearest(
            candidates, botX: 1100f, botY: 0f, SubBounds, 10000f, hasUsableCutter: true, includePlants: true, botId: 1, reservations, skippedIds: null, now: 0.0);

        selectedWithCutter.Should().NotBeNull();
        selectedWithCutter!.Value.ItemId.Should().Be(3);
    }

    [Fact]
    public void IsStillValidActiveTarget_AppliesHysteresisForBoundaryDrift()
    {
        var reservations = new ResourceReservationManager();
        var drifting = new ResourceCandidateSnapshot(5, 11800f, 0f, RequiresPlasmaCutter: true, IsPlant: false, IsInsideSubOrOutpost: false);

        ResourceTargetSelector.IsEligible(in drifting, SubBounds, 10000f, hasUsableCutter: true, includePlants: true, 1, reservations, null, 0.0).Should().BeFalse();
        ResourceTargetSelector.IsStillValidActiveTarget(in drifting, SubBounds, 10000f, 1500f, hasUsableCutter: true, includePlants: true, 1, reservations, 0.0).Should().BeTrue();
    }
}
