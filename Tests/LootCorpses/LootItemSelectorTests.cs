using ImprovedBots.Core.Looting;

namespace ImprovedBots.Tests.LootCorpses;

public sealed class LootItemSelectorTests
{
    private static BotSlotState MakeSlot(
        ushort containerId,
        int slotIndex,
        bool isStorage,
        string? prefab = null,
        int count = 0,
        int maxStack = 8,
        int? quality = null,
        float? cond = null,
        System.Func<ushort, bool>? canAccept = null) =>
        new()
        {
            ContainerId = containerId,
            SlotIndex = slotIndex,
            IsStorageContainer = isStorage,
            ExistingPrefabId = prefab,
            ExistingCount = count,
            MaxStackSize = maxStack,
            ExistingQuality = quality,
            ExistingConditionRatio = cond,
            CanAcceptItem = canAccept
        };

    [Fact]
    public void PlanLooting_PrefersPartialStacksThenCarriedPrefabsThenOtherItems()
    {
        var botSlots = new List<BotSlotState>
        {
            MakeSlot(100, 0, isStorage: true, prefab: "titaniumaluminiumalloy", count: 2, maxStack: 8, quality: 0, cond: 1f),
            MakeSlot(100, 1, isStorage: true), // 1 empty backpack slot
            MakeSlot(0, 0, isStorage: false, prefab: "revolverround", count: 6, maxStack: 6, quality: 0, cond: 1f) // full stack carried
        };

        var corpseItems = new List<LootCandidateItem>
        {
            new(1, "wrench", Quality: 2, ConditionRatio: 1f, MaxStackSize: 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true),
            new(2, "revolverround", Quality: 0, ConditionRatio: 1f, MaxStackSize: 6, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true),
            new(3, "titaniumaluminiumalloy", Quality: 0, ConditionRatio: 1f, MaxStackSize: 8, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true)
        };

        var plan = LootItemSelector.PlanLooting(corpseItems, botSlots);

        plan.RanOutOfSpace.Should().BeTrue();
        plan.Placements.Should().HaveCount(2);
        // Tier 0: tops off existing partial stack of titaniumaluminiumalloy
        plan.Placements[0].ItemId.Should().Be(3);
        plan.Placements[0].StacksOntoExisting.Should().BeTrue();
        plan.Placements[0].TargetContainerId.Should().Be(100);
        // Tier 1: carried stackable prefab revolverround beats non-stackable wrench even with higher quality
        plan.Placements[1].ItemId.Should().Be(2);
        plan.Placements[1].TargetContainerId.Should().Be(100);
        plan.Placements[1].TargetSlotIndex.Should().Be(1);
    }

    [Fact]
    public void PlanLooting_PlacesInStorageContainerBeforePockets()
    {
        var botSlots = new List<BotSlotState>
        {
            MakeSlot(0, 0, isStorage: false), // pocket first in list
            MakeSlot(200, 0, isStorage: true) // backpack second in list
        };

        var corpseItems = new List<LootCandidateItem>
        {
            new(10, "antibleeding1", 0, 1f, 8, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true)
        };

        var plan = LootItemSelector.PlanLooting(corpseItems, botSlots);

        plan.RanOutOfSpace.Should().BeFalse();
        plan.Placements.Should().ContainSingle();
        plan.Placements[0].TargetContainerId.Should().Be(200);
    }

    [Fact]
    public void PlanLooting_SkipsIdCardsEmptyItemsAndBulkyWithoutFalseOutOfSpace()
    {
        var botSlots = new List<BotSlotState>
        {
            MakeSlot(0, 0, isStorage: false)
        };

        var corpseItems = new List<LootCandidateItem>
        {
            new(1, "idcard", 0, 1f, 1, IsIdCard: true, IsUnstorableOrBulky: false, CanFitInAnyPocket: true),
            new(2, "oxygentank", 0, 0f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true),
            new(3, "divingsuit", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: true, CanFitInAnyPocket: false),
            new(4, "metalcrate", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: true, CanFitInAnyPocket: false),
            new(5, "bandage", 0, 1f, 8, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true)
        };

        var plan = LootItemSelector.PlanLooting(corpseItems, botSlots);

        plan.RanOutOfSpace.Should().BeFalse();
        plan.SkippedUnstorableCount.Should().Be(4);
        plan.Placements.Should().ContainSingle(p => p.ItemId == 5);
    }

    [Fact]
    public void CanAnyItemFit_DetectsPartialStackOpportunityWhenZeroEmptySlots()
    {
        var fullSlotsWithPartialStack = new List<BotSlotState>
        {
            MakeSlot(0, 0, isStorage: false, prefab: "steel", count: 1, maxStack: 8, quality: 0, cond: 1f)
        };

        var matching = new List<LootCandidateItem>
        {
            new(1, "steel", 0, 1f, 8, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true)
        };
        var nonMatching = new List<LootCandidateItem>
        {
            new(2, "iron", 0, 1f, 8, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true)
        };

        LootItemSelector.HasAnyEmptySlot(fullSlotsWithPartialStack).Should().BeFalse();
        LootItemSelector.CanAnyItemFit(matching, fullSlotsWithPartialStack).Should().BeTrue();
        LootItemSelector.CanAnyItemFit(nonMatching, fullSlotsWithPartialStack).Should().BeFalse();
    }

    [Fact]
    public void PlanLooting_RespectsSpecializedContainerPredicate()
    {
        var botSlots = new List<BotSlotState>
        {
            MakeSlot(300, 0, isStorage: true, canAccept: id => id == 1), // toolbelt accepts item 1 only
            MakeSlot(0, 0, isStorage: false) // pocket accepts item 2
        };

        var corpseItems = new List<LootCandidateItem>
        {
            new(1, "screwdriver", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true),
            new(2, "oxygentank", 0, 1f, 1, IsIdCard: false, IsUnstorableOrBulky: false, CanFitInAnyPocket: true)
        };

        var plan = LootItemSelector.PlanLooting(corpseItems, botSlots);

        plan.RanOutOfSpace.Should().BeFalse();
        plan.Placements.Should().Contain(p => p.ItemId == 1 && p.TargetContainerId == 300);
        plan.Placements.Should().Contain(p => p.ItemId == 2 && p.TargetContainerId == 0);
    }
}