using System.Collections.Generic;
using ImprovedBots.AutoDeconstruct;
using Barotrauma;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a cargo/delivery crate item.
/// </summary>
public readonly struct DeliveryCrate
{
    public Item Item { get; }

    private DeliveryCrate(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.Crate);

    public static bool TryFrom(Item? item, out DeliveryCrate crate)
    {
        if (IsMatch(item))
        {
            crate = new DeliveryCrate(item!);
            return true;
        }

        crate = default;
        return false;
    }

    public bool IsEmpty => Item.OwnInventory == null || Item.OwnInventory.IsEmpty();

    public bool IsDeconstructEligible(HashSet<ushort> storeDeliveryCrateIds)
    {
        if (Item.Removed ||
            !Item.HasTag(Tags.AllowCleanup) ||
            Item.HasTag(Tags.CargoMissionItem) ||
            AutoDeconstructSettings.IsCrateExcluded(Item.Prefab))
        {
            return false;
        }

        if (Item.CampaignInteractionType == CampaignMode.InteractionType.Cargo ||
            storeDeliveryCrateIds.Contains(Item.ID))
        {
            return true;
        }

        return IsEmpty;
    }
}
