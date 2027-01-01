using ImprovedBots.Common.Items;
using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Shared outside-mission abort, drop, and oxygen helpers used by Loot, Loot Corpses, and Mine Resources.
/// </summary>
public static class OutsideMissionHelpers
{
    public const float DefaultMinHealthAbortPercent = 40f;
    public const float DefaultMinOxygenAbortRatio = 0.25f;

    public static bool IsLowOxygenOrHealth(Character bot) =>
        BotLootAndReturnHelpers.IsLowOxygenOrHealth(
            bot,
            DefaultMinHealthAbortPercent,
            DefaultMinOxygenAbortRatio);

    public static bool IsLowOxygenOrHealth(Character bot, float minHealthPercent, float minOxygenRatio) =>
        BotLootAndReturnHelpers.IsLowOxygenOrHealth(bot, minHealthPercent, minOxygenRatio);

    public static int DropTrackedItems(Character bot, HashSet<ushort> trackedIds, bool createNetworkEvent = false)
    {
        if (bot.Inventory == null || trackedIds.Count == 0) { return 0; }

        var toDrop = bot.Inventory
            .FindAllItems(it => it.IsPresentWithId(trackedIds), recursive: true)
            .ToList();

        int dropped = 0;
        for (int i = 0; i < toDrop.Count; i++)
        {
            Item item = toDrop[i];
            if (!item.IsPresent()) { continue; }
            if (createNetworkEvent)
            {
                item.Drop(bot, createNetworkEvent: true, setTransform: true);
            }
            else
            {
                item.Drop(bot);
            }
            dropped++;
        }

        return dropped;
    }

    public static bool TryDropRemovableDivingSuit(Character bot, bool keepSuit)
    {
        if (keepSuit) { return false; }
        if (!DivingSuit.TryGetRemovable(bot, bot.CurrentHull, out var leftoverSuit))
        {
            return false;
        }

        leftoverSuit.Item.Drop(bot);
        bot.AIController?.ReequipUnequipped();
        return true;
    }
}