using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around an onboard turret item and its Turret component.
/// </summary>
public readonly struct OnboardTurretMount
{
    public Item Item { get; }
    public Turret Turret { get; }

    private OnboardTurretMount(Item item, Turret turret)
    {
        Item = item;
        Turret = turret;
    }

    public static bool TryFrom(Item? item, out OnboardTurretMount mount)
    {
        if (item.IsPresent())
        {
            var turret = item!.GetComponent<Turret>();
            if (turret != null)
            {
                mount = new OnboardTurretMount(item, turret);
                return true;
            }
        }

        mount = default;
        return false;
    }
}