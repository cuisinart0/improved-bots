using Barotrauma;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a non-explosive oxygen source item (excluding welding fuel tanks).
/// </summary>
public readonly struct OxygenTank
{
    public Item Item { get; }

    private OxygenTank(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.OxygenSource) &&
        !item.HasTag(WeldingTool.FuelTag);

    public static bool TryFrom(Item? item, out OxygenTank tank)
    {
        if (IsMatch(item))
        {
            tank = new OxygenTank(item!);
            return true;
        }

        tank = default;
        return false;
    }

    public bool HasOxygen => !Item.Removed && Item.Condition > 0f;

    public float ConditionPercent => Item.ConditionPercentage;

    public float OxygenRatio => HasOxygen ? Item.ConditionPercentage / 100f : 0f;

    /// <summary>
    /// Finds the highest-condition spare non-empty oxygen tank in the bot's inventory
    /// (excluding the worn diving suit's active tank and tanks inside plasma cutters).
    /// </summary>
    public static bool TryFindBestSpareInInventory(Character? bot, out OxygenTank tank)
    {
        tank = default;
        if (bot?.Inventory == null) { return false; }

        Inventory? wornSuitInv = DivingSuit.TryGetEquipped(bot, out var suit) ? suit.OwnInventory : null;
        (Inventory? WornSuitInv, Item? Best, float BestCondition) state = (wornSuitInv, null, 0f);

        BotInventoryHelpers.WalkInventory(bot.Inventory, ref state, static (Item item, Inventory parentInv, ref (Inventory? WornSuitInv, Item? Best, float BestCondition) s) =>
        {
            if (PlasmaCutter.IsMatch(item))
            {
                return BotInventoryHelpers.InventoryWalkAction.SkipChildren;
            }

            if (TryFrom(item, out var candidate) &&
                candidate.HasOxygen &&
                parentInv != s.WornSuitInv &&
                candidate.ConditionPercent > s.BestCondition)
            {
                s.Best = candidate.Item;
                s.BestCondition = candidate.ConditionPercent;
            }

            return BotInventoryHelpers.InventoryWalkAction.Continue;
        });

        if (state.Best != null)
        {
            tank = new OxygenTank(state.Best);
            return true;
        }

        return false;
    }
}
