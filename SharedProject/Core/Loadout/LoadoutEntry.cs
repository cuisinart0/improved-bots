using System;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// General item requirement within a <see cref="Loadout"/>.
/// </summary>
public sealed class LoadoutEntry
{
    private string _prefabId = string.Empty;
    private int _count = 1;

    public string PrefabId
    {
        get => _prefabId;
        set => _prefabId = (value ?? string.Empty).Trim().ToLowerInvariant();
    }

    public int Count
    {
        get => _count;
        set => _count = Math.Max(1, value);
    }

    public LoadoutEntry() { }

    public LoadoutEntry(string prefabId, int count = 1)
    {
        PrefabId = prefabId;
        Count = count;
    }

    public LoadoutEntry Clone() => new(PrefabId, Count);
}
