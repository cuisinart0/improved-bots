using Barotrauma;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a mobile battery item used by scooters, headsets, and loadouts.
/// </summary>
public readonly struct MobileBattery
{
    public Item Item { get; }

    private MobileBattery(Item item)
    {
        Item = item;
    }

    public static bool IsMatch(Item? item) =>
        item.IsPresent() && item!.HasTag(Tags.MobileBattery);

    public static bool TryFrom(Item? item, out MobileBattery battery)
    {
        if (IsMatch(item))
        {
            battery = new MobileBattery(item!);
            return true;
        }

        battery = default;
        return false;
    }

    public bool HasCharge => Item.HasCondition();

    public float ConditionPercent => Item.ConditionPercentage;
}