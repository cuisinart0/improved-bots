using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a plasma cutter item with fuel, refuel, inventory lookup, and equip helpers.
/// </summary>
public readonly struct PlasmaCutter
{
    public static readonly Identifier CuttingEquipmentTag = "cuttingequipment".ToIdentifier();

    private static readonly List<InvSlotType> HandSlots = [InvSlotType.RightHand, InvSlotType.LeftHand];

    public Item Item { get; }

    private PlasmaCutter(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(CuttingEquipmentTag) &&
        item.GetComponent<RepairTool>() != null;

    public static bool TryFrom(Item? item, out PlasmaCutter cutter)
    {
        if (IsMatch(item))
        {
            cutter = new PlasmaCutter(item!);
            return true;
        }

        cutter = default;
        return false;
    }

    /// <summary>
    /// Returns true if the plasma cutter contains a non-empty oxygen tank (and not explosive welding fuel).
    /// </summary>
    public bool IsFueled
    {
        get
        {
            var inv = Item.OwnInventory;
            if (Item.Removed || inv == null) { return false; }

            (bool HasOxygen, bool HasWeldingFuel) state = (false, false);
            BotInventoryHelpers.WalkInventory(inv, ref state, static (Item contained, Inventory _, ref (bool HasOxygen, bool HasWeldingFuel) s) =>
            {
                if (WeldingTool.IsFuelTank(contained) && contained.Condition > 0f)
                {
                    s.HasWeldingFuel = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }

                if (OxygenTank.TryFrom(contained, out var oxy) && oxy.HasOxygen)
                {
                    s.HasOxygen = true;
                }

                return BotInventoryHelpers.InventoryWalkAction.SkipChildren;
            }, maxDepth: 0);

            return !state.HasWeldingFuel && state.HasOxygen;
        }
    }

    public bool TryRefuelFrom(Character bot)
    {
        if (bot?.Inventory == null || Item.Removed || Item.OwnInventory == null) { return false; }
        if (IsFueled) { return true; }

        if (!OxygenTank.TryFindBestSpareInInventory(bot, out var spareTank)) { return false; }

        // Remove any empty or unsafe tank currently inside the cutter first.
        var cutterInv = Item.OwnInventory;
        for (int i = 0; i < cutterInv.Capacity; i++)
        {
            while (cutterInv.GetItemAt(i) is Item tank)
            {
                if (tank.Removed) { break; }
                if (!bot.Inventory.TryPutItem(tank, bot, CharacterInventory.AnySlot, createNetworkEvent: true))
                {
                    tank.Drop(bot);
                }
                if (cutterInv.GetItemAt(i) == tank) { break; }
            }
        }

        return cutterInv.TryPutItem(spareTank.Item, bot, createNetworkEvent: true) && IsFueled;
    }

    public bool TryEquip(Character bot)
    {
        if (bot?.Inventory == null || Item.Removed) { return false; }

        if (bot.HasEquippedItem(Item))
        {
            return true;
        }

        // Stow any pocketable or Bag-eligible held item first so equipping the cutter never drops it.
        BotInventoryHelpers.TryStowHandItems(bot);

        if (BotInventoryHelpers.HasUnstowableHeldItem(bot))
        {
            return false;
        }

        return bot.Inventory.TryPutItem(Item, bot, HandSlots, createNetworkEvent: true);
    }

    public static bool TryFindInInventory(Character? bot, bool requireFueled, out PlasmaCutter cutter)
    {
        cutter = default;
        if (bot?.Inventory == null) { return false; }

        (Item? Fueled, Item? FallbackUnfueled) state = (null, null);
        BotInventoryHelpers.WalkInventory(bot.Inventory, ref state, static (Item item, Inventory _, ref (Item? Fueled, Item? FallbackUnfueled) s) =>
        {
            if (TryFrom(item, out var candidate))
            {
                if (candidate.IsFueled)
                {
                    s.Fueled = candidate.Item;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
                s.FallbackUnfueled ??= candidate.Item;
            }
            return BotInventoryHelpers.InventoryWalkAction.Continue;
        });

        Item? found = state.Fueled ?? (requireFueled ? null : state.FallbackUnfueled);
        if (found != null)
        {
            cutter = new PlasmaCutter(found);
            return true;
        }

        return false;
    }

    public static bool BotHasUsable(Character? bot)
    {
        if (bot?.Inventory == null || bot.Removed) { return false; }

        Inventory? wornSuitInv = DivingSuit.TryGetEquipped(bot, out var suit) ? suit.OwnInventory : null;
        (Inventory? WornSuitInv, bool HasUnfueledCutter, bool HasSpareOxygen, bool FoundUsable) state =
            (wornSuitInv, false, false, false);

        BotInventoryHelpers.WalkInventory(bot.Inventory, ref state, static (Item item, Inventory parentInv, ref (Inventory? WornSuitInv, bool HasUnfueledCutter, bool HasSpareOxygen, bool FoundUsable) s) =>
        {
            if (TryFrom(item, out var candidate))
            {
                if (candidate.IsFueled)
                {
                    s.FoundUsable = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
                s.HasUnfueledCutter = true;
                if (s.HasSpareOxygen)
                {
                    s.FoundUsable = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
                // Do not treat oxygen tanks inside a plasma cutter as spare oxygen.
                return BotInventoryHelpers.InventoryWalkAction.SkipChildren;
            }

            if (!s.HasSpareOxygen &&
                OxygenTank.TryFrom(item, out var tank) &&
                tank.HasOxygen &&
                parentInv != s.WornSuitInv)
            {
                s.HasSpareOxygen = true;
                if (s.HasUnfueledCutter)
                {
                    s.FoundUsable = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
            }

            return BotInventoryHelpers.InventoryWalkAction.Continue;
        });

        return state.FoundUsable;
    }
}
