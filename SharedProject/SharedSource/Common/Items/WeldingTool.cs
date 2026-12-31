using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a welding tool item and shared welding-fuel predicates.
/// </summary>
public readonly struct WeldingTool
{
    public static readonly Identifier WeldingEquipmentTag = "weldingequipment".ToIdentifier();
    public static readonly Identifier FuelTag = "weldingtoolfuel".ToIdentifier();

    private static readonly Identifier WeldingToolPrefabId = "weldingtool".ToIdentifier();
    private static readonly Identifier WeldingFuelTankPrefabId = "weldingfueltank".ToIdentifier();
    private static readonly List<InvSlotType> HandSlots = [InvSlotType.RightHand, InvSlotType.LeftHand];

    public Item Item { get; }

    private WeldingTool(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        (item.HasTag(WeldingEquipmentTag) || item.Prefab?.Identifier == WeldingToolPrefabId) &&
        item.GetComponent<RepairTool>() != null;

    public static bool TryFrom(Item? item, out WeldingTool tool)
    {
        if (IsMatch(item))
        {
            tool = new WeldingTool(item!);
            return true;
        }

        tool = default;
        return false;
    }

    public static bool IsFuelTank(Item? item) =>
        item != null &&
        !item.Removed &&
        (item.HasTag(FuelTag) || item.Prefab?.Identifier == WeldingFuelTankPrefabId);

    public static bool IsWeldingEquipmentOrFuel(Item? item) =>
        item != null &&
        !item.Removed &&
        (item.HasTag(WeldingEquipmentTag) ||
         item.Prefab?.Identifier == WeldingToolPrefabId ||
         item.HasTag(FuelTag) ||
         item.Prefab?.Identifier == WeldingFuelTankPrefabId);

    /// <summary>
    /// Returns true if the welding tool contains a non-empty welding fuel tank
    /// and no non-empty oxygen tank (which would explode in a welding tool).
    /// </summary>
    public bool IsFueled
    {
        get
        {
            var inv = Item.OwnInventory;
            if (Item.Removed || inv == null) { return false; }

            (bool HasFuel, bool HasOxygen) state = (false, false);
            BotInventoryHelpers.WalkInventory(inv, ref state, static (Item contained, Inventory _, ref (bool HasFuel, bool HasOxygen) s) =>
            {
                if (OxygenTank.TryFrom(contained, out var oxy) && oxy.HasOxygen)
                {
                    s.HasOxygen = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }

                if (IsFuelTank(contained) && contained.Condition > 0f)
                {
                    s.HasFuel = true;
                }

                return BotInventoryHelpers.InventoryWalkAction.SkipChildren;
            }, maxDepth: 0);

            return !state.HasOxygen && state.HasFuel;
        }
    }

    public bool TryEquip(Character bot)
    {
        if (bot?.Inventory == null || Item.Removed) { return false; }

        if (bot.HasEquippedItem(Item))
        {
            return true;
        }

        BotInventoryHelpers.TryStowHandItems(bot);

        if (BotInventoryHelpers.HasUnstowableHeldItem(bot))
        {
            return false;
        }

        return bot.Inventory.TryPutItem(Item, bot, HandSlots, createNetworkEvent: true);
    }
}
