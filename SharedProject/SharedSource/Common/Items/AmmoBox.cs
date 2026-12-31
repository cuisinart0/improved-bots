using ImprovedBots.AutoDeconstruct;
using Barotrauma;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a turret/weapon ammo box item.
/// </summary>
public readonly struct AmmoBox
{
    public static readonly Identifier Tag = "ammobox".ToIdentifier();

    public Item Item { get; }

    private AmmoBox(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tag);

    public static bool TryFrom(Item? item, out AmmoBox ammoBox)
    {
        if (IsMatch(item))
        {
            ammoBox = new AmmoBox(item!);
            return true;
        }

        ammoBox = default;
        return false;
    }

    public bool IsEmpty => !Item.Removed && Item.Condition <= 0f;

    public bool IsDeconstructEligible =>
        IsEmpty && !AutoDeconstructSettings.IsAmmoBoxExcluded(Item.Prefab);
}
