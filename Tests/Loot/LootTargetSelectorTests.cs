using ImprovedBots.Core.Common;
using ImprovedBots.Core.Loot;
using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Tests.Loot;

public sealed class LootTargetSelectorTests
{
    private static readonly WorldBounds SubBounds = new(-1000f, -500f, 1000f, 500f);

    [Fact]
    public void IsEligible_RejectsOnSubEmptyUnfittingReservedSkippedAndOutOfRange()
    {
        var reservations = new EntityReservationManager();
        reservations.TryReserve(5, botId: 99, now: 10.0);
        var skipped = new HashSet<ushort> { 6 };

        LootTargetSelector.IsEligible(new LootTargetSnapshot(1, 2000f, 0f, IsOnAllowedSub: true, HasLootableItems: true, CanFitInBotInventory: true), SubBounds, 5000f, 1, reservations, skipped, 10.0).Should().BeFalse();
        LootTargetSelector.IsEligible(new LootTargetSnapshot(2, 2000f, 0f, IsOnAllowedSub: false, HasLootableItems: false, CanFitInBotInventory: true), SubBounds, 5000f, 1, reservations, skipped, 10.0).Should().BeFalse();
        LootTargetSelector.IsEligible(new LootTargetSnapshot(3, 2000f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: false), SubBounds, 5000f, 1, reservations, skipped, 10.0).Should().BeFalse();
        LootTargetSelector.IsEligible(new LootTargetSnapshot(4, 7000f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: true), SubBounds, 5000f, 1, reservations, skipped, 10.0).Should().BeFalse();
        LootTargetSelector.IsEligible(new LootTargetSnapshot(5, 2000f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: true), SubBounds, 5000f, 1, reservations, skipped, 10.0).Should().BeFalse();
        LootTargetSelector.IsEligible(new LootTargetSnapshot(6, 2000f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: true), SubBounds, 5000f, 1, reservations, skipped, 10.0).Should().BeFalse();
        LootTargetSelector.IsEligible(new LootTargetSnapshot(7, 2000f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: true), SubBounds, 5000f, 1, reservations, skipped, 10.0).Should().BeTrue();
    }

    [Fact]
    public void SelectNearest_PrefersUnreservedAndFallsBackToSharedMultiItemContainer()
    {
        var reservations = new EntityReservationManager();
        reservations.TryReserve(10, botId: 99, now: 10.0);

        var candidates = new[]
        {
            new LootTargetSnapshot(10, 1200f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: true, IsSharedContainerFallback: true),
            new LootTargetSnapshot(11, 2500f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: true, IsSharedContainerFallback: false),
        };

        // Unreserved target 11 wins over reserved target 10 even though 10 is closer
        var chosen = LootTargetSelector.SelectNearest(candidates, 1000f, 0f, SubBounds, 5000f, botId: 1, reservations, skippedIds: null, now: 10.0);
        chosen.Should().NotBeNull();
        chosen!.Value.TargetId.Should().Be(11);

        // When only the shared container remains, bot 1 can help empty it
        var sharedOnly = new[] { candidates[0] };
        var fallback = LootTargetSelector.SelectNearest(sharedOnly, 1000f, 0f, SubBounds, 5000f, botId: 1, reservations, skippedIds: null, now: 10.0);
        fallback.Should().NotBeNull();
        fallback!.Value.TargetId.Should().Be(10);
    }

    [Fact]
    public void IsStillValidActiveTarget_AppliesHysteresis()
    {
        var reservations = new EntityReservationManager();
        var edge = new LootTargetSnapshot(20, 6800f, 0f, IsOnAllowedSub: false, HasLootableItems: true, CanFitInBotInventory: true); // 5800 display units from SubBounds.MaxX (1000)

        LootTargetSelector.IsEligible(in edge, SubBounds, 5000f, 1, reservations, skippedIds: null, 10.0).Should().BeFalse();
        LootTargetSelector.IsStillValidActiveTarget(in edge, SubBounds, 5000f, 1500f, 1, reservations, 10.0).Should().BeTrue();
    }
}