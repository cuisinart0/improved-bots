using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a diving scooter item (standard pocketable or two-handed cargo scooter).
/// </summary>
public readonly struct DivingScooter
{
    private static readonly List<InvSlotType> HandSlots = [InvSlotType.RightHand, InvSlotType.LeftHand];

    public Item Item { get; }

    private DivingScooter(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.Scooter);

    public static bool TryFrom(Item? item, out DivingScooter scooter)
    {
        if (IsMatch(item))
        {
            scooter = new DivingScooter(item!);
            return true;
        }

        scooter = default;
        return false;
    }

    public float BestBatteryPercent
    {
        get
        {
            var inv = Item.OwnInventory;
            if (Item.Removed || inv == null) { return 0f; }

            float best = 0f;
            BotInventoryHelpers.WalkInventory(inv, ref best, static (Item contained, Inventory _, ref float maxPercent) =>
            {
                if (contained.HasTag(Tags.MobileBattery) &&
                    contained.Condition > 0f &&
                    contained.ConditionPercentage > maxPercent)
                {
                    maxPercent = contained.ConditionPercentage;
                }
                return BotInventoryHelpers.InventoryWalkAction.SkipChildren;
            }, maxDepth: 0);

            return best;
        }
    }

    public bool IsCharged => BestBatteryPercent > 0f;

    public bool IsPocketable => !Item.Removed && Item.AllowedSlots.Contains(InvSlotType.Any);

    public bool IsNonPocketable => !Item.Removed && !Item.AllowedSlots.Contains(InvSlotType.Any);

    public bool HasCargoSlots
    {
        get
        {
            if (Item.Removed) { return false; }
            var container = Item.GetComponent<ItemContainer>();
            if (container == null || !container.DrawInventory || !container.AllowDragAndDrop || container.AutoInject)
            {
                return false;
            }

            int batterySubSlot = GetBatterySubSlotIndex(container);
            for (int i = 0; i < container.Capacity; i++)
            {
                if (i != batterySubSlot && !BotLootAndReturnHelpers.IsBatteryOnlySlot(container, i))
                {
                    return true;
                }
            }
            return false;
        }
    }

    public static int GetBatterySubSlotIndex(ItemContainer container) =>
        container.HasSubContainers
            ? (container.FindSuitableSubContainerIndex(Tags.MobileBattery) ?? -1)
            : -1;

    public bool TryEquip(Character bot)
    {
        if (bot?.Inventory == null || Item.Removed) { return false; }

        if (bot.HasEquippedItem(Item))
        {
            return true;
        }

        // Free both hands before equipping a two-handed cargo scooter; if pockets are full,
        // the cargo scooter's own cargo slots can safely hold the plasma cutter.
        BotInventoryHelpers.TryStowHandItems(bot, fallbackContainerItem: Item);

        return bot.Inventory.TryPutItem(Item, bot, HandSlots, createNetworkEvent: true);
    }

    public bool TryStowIfPocketable(Character bot)
    {
        if (!IsPocketable) { return false; }
        return bot.TryPutItemInAnySlot(Item);
    }

    public static bool BotHasAny(Character? bot)
    {
        if (bot?.Inventory == null) { return false; }
        return bot.Inventory.FindItem(static i => IsMatch(i), recursive: true) != null;
    }

    public static bool TryFindEquippedNonPocketable(Character? bot, out DivingScooter scooter)
    {
        scooter = default;
        var inv = bot?.Inventory;
        if (inv == null) { return false; }

        Item? right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        if (TryFrom(right, out var candidate) && candidate.IsNonPocketable)
        {
            scooter = candidate;
            return true;
        }

        Item? left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);
        if (TryFrom(left, out candidate) && candidate.IsNonPocketable)
        {
            scooter = candidate;
            return true;
        }

        return false;
    }
}
