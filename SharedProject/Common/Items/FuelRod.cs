using System.Collections.Generic;
using ImprovedBots.Core.AutoRefillReactor;
using Barotrauma;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a reactor fuel rod item.
/// </summary>
public readonly struct FuelRod
{
    public Item Item { get; }

    private FuelRod(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.ReactorFuel);

    public static bool TryFrom(Item? item, out FuelRod rod)
    {
        if (IsMatch(item))
        {
            rod = new FuelRod(item!);
            return true;
        }

        rod = default;
        return false;
    }

    public float ConditionPercent => Item.ConditionPercentage;

    public bool IsUsableForRefill =>
        !Item.Removed &&
        Item.ConditionPercentage >= AutoRefillReactorConfig.MinReplacementRodConditionPercent &&
        !Item.OrderedToBeIgnored &&
        !Item.NonInteractable &&
        !Item.NonPlayerTeamInteractable &&
        !Item.IsHidden;

    public bool MatchesPreferred(HashSet<Identifier> preferred) =>
        preferred.Count > 0 && Item.Prefab != null && preferred.Contains(Item.Prefab.Identifier);
}
