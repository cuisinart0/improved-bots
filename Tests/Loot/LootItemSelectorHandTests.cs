using ImprovedBots.Core.Looting;

namespace ImprovedBots.Tests.Loot;

public sealed class LootItemSelectorHandTests
{
    private static BotSlotState MakeSlot(ushort containerId, int slotIndex, BotSlotKind kind, string? prefab = null, int count = 0) =>
        new()
        {
            ContainerId = containerId,
            SlotIndex = slotIndex,
            Kind = kind,
            ExistingPrefabId = prefab,
            ExistingCount = count,
            MaxStackSize = 8
        };

    [Fact]
    public void PlanLooting_FillsWearablesThenPocketsThenBothHands()
    {
        var slots = new List<BotSlotState>
        {
            MakeSlot(100, 0, BotSlotKind.StorageContainer),
            MakeSlot(0, 0, BotSlotKind.AnyPocket),
            MakeSlot(0, 10, BotSlotKind.RightHand),
            MakeSlot(0, 11, BotSlotKind.LeftHand),
        };

        var items = new List<LootCandidateItem>
        {
            new(1, "wrench", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true, FitsInSingleHand: true),
            new(2, "screwdriver", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true, FitsInSingleHand: true),
            new(3, "coilgunammobox", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: true, CanFitInAnyPocket: false, FitsInSingleHand: true),
            new(4, "coilgunammobox", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: true, CanFitInAnyPocket: false, FitsInSingleHand: true),
        };

        var plan = LootItemSelector.PlanLooting(items, slots, allowHandSlots: true);
        plan.RanOutOfSpace.Should().BeFalse();
        plan.Placements.Should().HaveCount(4);

        // Regular items fill storage container and Any pocket first
        plan.Placements[0].TargetSlotKind.Should().Be(BotSlotKind.StorageContainer);
        plan.Placements[1].TargetSlotKind.Should().Be(BotSlotKind.AnyPocket);

        // Two one-handed ammo boxes fill RightHand and LeftHand
        plan.Placements[2].ItemId.Should().Be(3);
        plan.Placements[2].TargetSlotKind.Should().Be(BotSlotKind.RightHand);
        plan.Placements[3].ItemId.Should().Be(4);
        plan.Placements[3].TargetSlotKind.Should().Be(BotSlotKind.LeftHand);
    }

    [Fact]
    public void PlanLooting_BothHandsItemRequiresBothHandsEmpty()
    {
        var bothEmpty = new List<BotSlotState>
        {
            MakeSlot(0, 10, BotSlotKind.RightHand),
            MakeSlot(0, 11, BotSlotKind.LeftHand),
        };

        var shell = new List<LootCandidateItem>
        {
            new(10, "railgunshell", 1, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: true, CanFitInAnyPocket: false, FitsInSingleHand: false, RequiresBothHands: true),
            new(11, "coilgunammobox", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: true, CanFitInAnyPocket: false, FitsInSingleHand: true),
        };

        var plan = LootItemSelector.PlanLooting(shell, bothEmpty, allowHandSlots: true);
        plan.Placements.Should().ContainSingle();
        plan.Placements[0].ItemId.Should().Be(10);
        plan.Placements[0].UsesBothHands.Should().BeTrue();
        plan.RanOutOfSpace.Should().BeTrue();

        // With one hand already occupied, railgun shell cannot fit, but 1-handed ammo box fits in the remaining hand
        var oneHandOccupied = new List<BotSlotState>
        {
            MakeSlot(0, 10, BotSlotKind.RightHand, prefab: "coilgunammobox", count: 1),
            MakeSlot(0, 11, BotSlotKind.LeftHand),
        };

        var plan2 = LootItemSelector.PlanLooting(shell, oneHandOccupied, allowHandSlots: true);
        plan2.Placements.Should().ContainSingle();
        plan2.Placements[0].ItemId.Should().Be(11);
        plan2.Placements[0].TargetSlotKind.Should().Be(BotSlotKind.LeftHand);
        plan2.RanOutOfSpace.Should().BeTrue();
    }

    [Fact]
    public void PlanLooting_RegularItemsOverflowIntoEmptyHandsWhenBagsAndPocketsFull()
    {
        var slots = new List<BotSlotState>
        {
            MakeSlot(0, 0, BotSlotKind.AnyPocket, prefab: "titanium", count: 8),
            MakeSlot(0, 10, BotSlotKind.RightHand),
            MakeSlot(0, 11, BotSlotKind.LeftHand),
        };

        var items = new List<LootCandidateItem>
        {
            new(20, "wrench", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true, FitsInSingleHand: true),
            new(21, "crowbar", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true, FitsInSingleHand: true),
        };

        var plan = LootItemSelector.PlanLooting(items, slots, allowHandSlots: true);
        plan.RanOutOfSpace.Should().BeFalse();
        plan.Placements.Should().HaveCount(2);
        plan.Placements[0].TargetSlotKind.Should().Be(BotSlotKind.RightHand);
        plan.Placements[1].TargetSlotKind.Should().Be(BotSlotKind.LeftHand);

        // With allowHandSlots: false (LootCorpses), hands are never used
        var corpsePlan = LootItemSelector.PlanLooting(items, slots, allowHandSlots: false);
        corpsePlan.Placements.Should().BeEmpty();
        corpsePlan.RanOutOfSpace.Should().BeTrue();
    }

    [Fact]
    public void PlanLooting_AllowZeroConditionPermitsExplicitlyTaggedEmptyItemsWhileSkippingUntaggedJunk()
    {
        var slots = new List<BotSlotState>
        {
            MakeSlot(0, 0, BotSlotKind.AnyPocket),
            MakeSlot(0, 1, BotSlotKind.AnyPocket),
        };

        var items = new List<LootCandidateItem>
        {
            new(30, "oxygentank", 0, 0f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true, AllowZeroCondition: false), // untagged container junk -> skipped
            new(31, "oxygentank", 0, 0f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true, AllowZeroCondition: true),  // explicitly tagged -> taken
        };

        var plan = LootItemSelector.PlanLooting(items, slots, allowHandSlots: true);
        plan.SkippedUnstorableCount.Should().Be(1);
        plan.Placements.Should().ContainSingle().Which.ItemId.Should().Be(31);
        plan.RanOutOfSpace.Should().BeFalse();
    }
}