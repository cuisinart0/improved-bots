using System;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// Wearable slots configurable on a bot loadout. Handheld slots and ID card slots are intentionally excluded.
/// </summary>
public enum LoadoutSlot
{
    Backpack = 0,
    Headgear = 1,
    Outer = 2,
    Inner = 3,
    Headset = 4
}

/// <summary>
/// Helper ordering and normalization utilities for <see cref="LoadoutSlot"/>.
/// </summary>
public static class LoadoutSlots
{
    /// <summary>
    /// Fetch evaluation order: Backpack/Toolbelt first so carrying capacity is secured before other items.
    /// </summary>
    public static readonly LoadoutSlot[] FetchOrder =
    {
        LoadoutSlot.Backpack,
        LoadoutSlot.Headgear,
        LoadoutSlot.Outer,
        LoadoutSlot.Inner,
        LoadoutSlot.Headset
    };

    /// <summary>
    /// Display order in the UI editor.
    /// </summary>
    public static readonly LoadoutSlot[] DisplayOrder =
    {
        LoadoutSlot.Headgear,
        LoadoutSlot.Outer,
        LoadoutSlot.Inner,
        LoadoutSlot.Headset,
        LoadoutSlot.Backpack
    };

    public static bool TryParse(string? raw, out LoadoutSlot slot) =>
        Enum.TryParse(raw, ignoreCase: true, out slot);
}
