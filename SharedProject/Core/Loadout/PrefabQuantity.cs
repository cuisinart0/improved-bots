namespace ImprovedBots.Core.Loadout;

/// <summary>
/// Prefab identifier plus a quantity, used for loadout requirements and missing-item reports.
/// </summary>
public readonly record struct PrefabQuantity(string PrefabId, int Count);