using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Root-container location of an item: the outermost container (or the item itself),
/// plus the submarine, hull, world position, and inventory owner of that root.
/// </summary>
public readonly struct ItemRootLocation
{
    public Item Item { get; }
    public Item RootItem { get; }
    public Submarine? Submarine { get; }
    public Hull? Hull { get; }
    public Vector2 WorldPosition { get; }
    public Entity? Owner { get; }

    private ItemRootLocation(
        Item item,
        Item rootItem,
        Submarine? submarine,
        Hull? hull,
        Vector2 worldPosition,
        Entity? owner)
    {
        Item = item;
        RootItem = rootItem;
        Submarine = submarine;
        Hull = hull;
        WorldPosition = worldPosition;
        Owner = owner;
    }

    public static bool TryFrom(Item? item, out ItemRootLocation location)
    {
        if (!item.IsPresent())
        {
            location = default;
            return false;
        }

        Item root = item!.RootContainer ?? item;
        location = new ItemRootLocation(
            item,
            root,
            root.Submarine ?? item.Submarine,
            root.CurrentHull ?? item.CurrentHull,
            root.WorldPosition,
            root.ParentInventory?.Owner);
        return true;
    }

    public bool IsOwnedByLivingCharacter =>
        Owner is Character character && character.IsAliveAndPresent();

    public Character? OwningDeadCharacter =>
        Owner is Character character && character.IsPresent() && character.IsDead
            ? character
            : null;
}