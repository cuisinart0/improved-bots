using ImprovedBots.Loadout;
using Barotrauma;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around an identity card item.
/// </summary>
public readonly struct IdCard
{
    public Item Item { get; }

    private IdCard(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item.IsPresent() && LoadoutHelpers.IsIdCard(item!.Prefab);

    public static bool TryFrom(Item? item, out IdCard card)
    {
        if (IsMatch(item))
        {
            card = new IdCard(item!);
            return true;
        }

        card = default;
        return false;
    }
}