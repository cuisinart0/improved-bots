using ImprovedBots.Loadout;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a heavy diving suit item with indoor-wearability, removal, and locker lookup helpers.
/// </summary>
public readonly struct DivingSuit
{
    public Item Item { get; }

    private DivingSuit(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.HeavyDivingGear);

    public static bool TryFrom(Item? item, out DivingSuit suit)
    {
        if (IsMatch(item))
        {
            suit = new DivingSuit(item!);
            return true;
        }

        suit = default;
        return false;
    }

    public static bool IsAnyDivingGear(Item? item) =>
        item != null &&
        !item.Removed &&
        (item.HasTag(Tags.DivingGear) ||
         item.HasTag(Tags.HeavyDivingGear) ||
         item.HasTag(Tags.LightDivingGear));

    public static bool IsLightDivingHeadgear(Item? item) =>
        item.IsPresent() &&
        (item!.HasTag(Tags.LightDivingGear) || item.HasTag(Tags.DivingGear));

    public bool IsWearableIndoors => Item.HasTag(Tags.DivingGearWearableIndoors);

    public ItemInventory? OwnInventory => Item.OwnInventory;

    public bool ShouldRemoveFor(Character bot, Hull? targetHull)
    {
        if (Item.Removed || !Item.IsInteractable(bot))
        {
            return false;
        }

        if (IsWearableIndoors)
        {
            return false;
        }

        if (LoadoutCoordinator.IsWearingLoadoutDivingGear(bot))
        {
            return false;
        }

        if (targetHull != null &&
            bot.AIController is HumanAIController hai &&
            hai.NeedsDivingGear(targetHull, out _))
        {
            return false;
        }

        return true;
    }

    public Item? FindLocker(Character bot, HashSet<Submarine> allowedSubs)
    {
        Item? bestDedicated = null;
        float bestDedicatedDistSq = float.MaxValue;
        Item? bestAny = null;
        float bestAnyDistSq = float.MaxValue;

        var containers = Item.ContainerItems;
        for (int i = 0; i < containers.Count; i++)
        {
            var item = containers[i];
            if (item == null || item.Removed || item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
            if (!item.IsInteractable(bot) || !item.HasAccess(bot)) { continue; }
            if (!HullSafetyHelpers.IsSafeToStowSuitHull(item.CurrentHull, bot)) { continue; }

            var container = item.GetComponent<ItemContainer>();
            if (container == null || container.Inventory == null) { continue; }
            if (!container.CanBeContained(Item) || !container.Inventory.CanBePut(Item)) { continue; }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, item.WorldPosition);
            bool isDedicated = item.HasTag(ItemTags.DivingLocker) ||
                               item.Prefab.Identifier.Value.Contains("divingsuitlocker", System.StringComparison.OrdinalIgnoreCase);

            if (isDedicated)
            {
                if (distSq < bestDedicatedDistSq)
                {
                    bestDedicatedDistSq = distSq;
                    bestDedicated = item;
                }
            }
            else if (distSq < bestAnyDistSq)
            {
                bestAnyDistSq = distSq;
                bestAny = item;
            }
        }

        return bestDedicated ?? bestAny;
    }

    public static bool TryGetEquipped(Character? bot, out DivingSuit suit)
    {
        Item? equipped = bot?.Inventory?.FindEquippedItemByTag(Tags.HeavyDivingGear);
        if (equipped != null && !equipped.Removed)
        {
            suit = new DivingSuit(equipped);
            return true;
        }

        suit = default;
        return false;
    }

    public static bool TryGetRemovable(Character bot, Hull? targetHull, out DivingSuit suit)
    {
        if (TryGetEquipped(bot, out suit) && suit.ShouldRemoveFor(bot, targetHull))
        {
            return true;
        }

        suit = default;
        return false;
    }

    public static bool BotHasRemovable(Character bot) =>
        TryGetRemovable(bot, targetHull: null, out _);
}