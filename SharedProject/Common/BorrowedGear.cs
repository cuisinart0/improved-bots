using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Tracks a borrowed submarine item (scooter, cutter, oxygen tank) and where it should be returned.
/// </summary>
public struct BorrowedGear
{
    public Item? Item { readonly get; set; }
    public Item? OriginContainer { readonly get; set; }
    public Submarine? OriginSubmarine { readonly get; set; }
    public Hull? OriginHull { readonly get; set; }
    public Vector2 OriginLocalPos { readonly get; set; }
    public bool Attempted { readonly get; set; }
    public bool HoldingReservation { readonly get; set; }

    public readonly bool HasItem => Item.IsPresent();

    public void CaptureOrigin(Item item)
    {
        Item = item;
        OriginContainer = item.Container;
        OriginSubmarine = item.Submarine;
        OriginHull = item.CurrentHull;
        OriginLocalPos = item.Position;
        Attempted = true;
    }

    public void Clear()
    {
        Item = null;
        OriginContainer = null;
        OriginSubmarine = null;
        OriginHull = null;
        OriginLocalPos = Vector2.Zero;
        HoldingReservation = false;
    }
}