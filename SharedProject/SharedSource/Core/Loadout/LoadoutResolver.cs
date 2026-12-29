using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// Resolved effective loadout produced by combining zero or more assigned loadouts for one bot.
/// </summary>
public sealed class EffectiveLoadout
{
    public static readonly EffectiveLoadout Empty = new(
        new Dictionary<LoadoutSlot, string>(),
        Array.Empty<LoadoutEntry>());

    public IReadOnlyDictionary<LoadoutSlot, string> Slots { get; }
    public IReadOnlyList<LoadoutEntry> Items { get; }
    public bool IsEmpty => Slots.Count == 0 && Items.Count == 0;

    public EffectiveLoadout(
        IReadOnlyDictionary<LoadoutSlot, string> slots,
        IReadOnlyList<LoadoutEntry> items)
    {
        Slots = slots;
        Items = items;
    }
}

/// <summary>
/// A resolved loadout requirement along with the names of the assigned loadout(s) that contributed it.
/// </summary>
public sealed record AttributedLoadoutItem(
    LoadoutSlot? Slot,
    string PrefabId,
    int Count,
    IReadOnlyList<string> SourceLoadoutNames);

public enum LoadoutItemConflict
{
    None = 0,
    BackpackSlot = 1,
    MultipleTwoHandedWeapons = 2
}

/// <summary>
/// Resolves multiple ordered loadouts into a single <see cref="EffectiveLoadout"/>:
/// earliest-assigned wins conflicting wearable slots; general items are unioned with highest count winning.
/// </summary>
public static class LoadoutResolver
{
    public static LoadoutItemConflict[] GetItemConflicts(
        IReadOnlyDictionary<LoadoutSlot, string>? slots,
        IReadOnlyList<LoadoutEntry>? items,
        Func<string, bool>? isTwoHandedWeapon)
    {
        if (items == null || items.Count == 0)
        {
            return Array.Empty<LoadoutItemConflict>();
        }

        var conflicts = new LoadoutItemConflict[items.Count];
        if (isTwoHandedWeapon == null)
        {
            return conflicts;
        }

        string? backpackId = null;
        bool hasBackpack = slots != null &&
                           slots.TryGetValue(LoadoutSlot.Backpack, out backpackId) &&
                           !string.IsNullOrWhiteSpace(backpackId);
        bool backpackIsTwoHanded = hasBackpack && isTwoHandedWeapon(backpackId!);
        bool seenTwoHanded = false;

        for (int i = 0; i < items.Count; i++)
        {
            var entry = items[i];
            if (entry == null || string.IsNullOrWhiteSpace(entry.PrefabId) || !isTwoHandedWeapon(entry.PrefabId))
            {
                continue;
            }

            if (hasBackpack)
            {
                conflicts[i] = backpackIsTwoHanded
                    ? LoadoutItemConflict.MultipleTwoHandedWeapons
                    : LoadoutItemConflict.BackpackSlot;
            }
            else if (!seenTwoHanded)
            {
                seenTwoHanded = true;
                if (entry.Count > 1)
                {
                    conflicts[i] = LoadoutItemConflict.MultipleTwoHandedWeapons;
                }
            }
            else
            {
                conflicts[i] = LoadoutItemConflict.MultipleTwoHandedWeapons;
            }
        }

        return conflicts;
    }

    public static EffectiveLoadout Resolve(
        IEnumerable<Loadout> assignedLoadoutsInOrder,
        Func<string, bool>? isTwoHandedWeapon = null)
    {
        if (assignedLoadoutsInOrder == null) { return EffectiveLoadout.Empty; }

        var slots = new Dictionary<LoadoutSlot, string>();
        var items = new List<LoadoutEntry>();
        var itemIndexByPrefab = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var loadout in assignedLoadoutsInOrder)
        {
            if (loadout == null) { continue; }

            foreach (var kvp in loadout.Slots)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Value) && !slots.ContainsKey(kvp.Key))
                {
                    string normalized = Loadout.NormalizePrefabId(kvp.Value);
                    if (!Loadout.IsForbiddenPrefabId(normalized))
                    {
                        slots[kvp.Key] = normalized;
                    }
                }
            }

            foreach (var entry in loadout.Items)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.PrefabId)) { continue; }
                string normalized = Loadout.NormalizePrefabId(entry.PrefabId);
                if (Loadout.IsForbiddenPrefabId(normalized)) { continue; }

                if (itemIndexByPrefab.TryGetValue(normalized, out int existingIndex))
                {
                    var existing = items[existingIndex];
                    existing.Count = Math.Max(existing.Count, entry.Count);
                }
                else
                {
                    itemIndexByPrefab[normalized] = items.Count;
                    items.Add(new LoadoutEntry(normalized, entry.Count));
                }
            }
        }

        if (isTwoHandedWeapon != null && items.Count > 0)
        {
            bool hasBackpack = slots.TryGetValue(LoadoutSlot.Backpack, out var backpackId) &&
                               !string.IsNullOrWhiteSpace(backpackId);
            bool seenTwoHanded = false;
            var filtered = new List<LoadoutEntry>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                var entry = items[i];
                if (!isTwoHandedWeapon(entry.PrefabId))
                {
                    filtered.Add(entry);
                    continue;
                }

                if (hasBackpack || seenTwoHanded)
                {
                    continue;
                }

                seenTwoHanded = true;
                filtered.Add(entry.Count > 1 ? new LoadoutEntry(entry.PrefabId, 1) : entry);
            }
            items = filtered;
        }

        return slots.Count == 0 && items.Count == 0
            ? EffectiveLoadout.Empty
            : new EffectiveLoadout(slots, items);
    }

    /// <summary>
    /// Resolves assigned loadouts in fetch order (wearable slots in <see cref="LoadoutSlots.FetchOrder"/>,
    /// then general items), preserving which loadout name(s) each entry came from.
    /// </summary>
    public static IReadOnlyList<AttributedLoadoutItem> ResolveWithSources(
        IEnumerable<Loadout> assignedLoadoutsInOrder,
        Func<string, bool>? isTwoHandedWeapon = null)
    {
        if (assignedLoadoutsInOrder == null) { return Array.Empty<AttributedLoadoutItem>(); }

        var winningSlots = new Dictionary<LoadoutSlot, (string PrefabId, string SourceName)>();
        var items = new List<(string PrefabId, int Count, List<string> Sources)>();
        var itemIndexByPrefab = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var loadout in assignedLoadoutsInOrder)
        {
            if (loadout == null) { continue; }
            string sourceName = string.IsNullOrWhiteSpace(loadout.Name) ? loadout.Id : loadout.Name;

            foreach (var kvp in loadout.Slots)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Value) && !winningSlots.ContainsKey(kvp.Key))
                {
                    string normalized = Loadout.NormalizePrefabId(kvp.Value);
                    if (!Loadout.IsForbiddenPrefabId(normalized))
                    {
                        winningSlots[kvp.Key] = (normalized, sourceName);
                    }
                }
            }

            foreach (var entry in loadout.Items)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.PrefabId)) { continue; }
                string normalized = Loadout.NormalizePrefabId(entry.PrefabId);
                if (Loadout.IsForbiddenPrefabId(normalized)) { continue; }

                if (itemIndexByPrefab.TryGetValue(normalized, out int existingIndex))
                {
                    var existing = items[existingIndex];
                    int count = Math.Max(existing.Count, entry.Count);
                    if (!existing.Sources.Contains(sourceName, StringComparer.OrdinalIgnoreCase))
                    {
                        existing.Sources.Add(sourceName);
                    }
                    items[existingIndex] = (normalized, count, existing.Sources);
                }
                else
                {
                    itemIndexByPrefab[normalized] = items.Count;
                    items.Add((normalized, Math.Max(1, entry.Count), new List<string> { sourceName }));
                }
            }
        }

        var result = new List<AttributedLoadoutItem>(winningSlots.Count + items.Count);
        for (int i = 0; i < LoadoutSlots.FetchOrder.Length; i++)
        {
            var slot = LoadoutSlots.FetchOrder[i];
            if (winningSlots.TryGetValue(slot, out var slotInfo))
            {
                result.Add(new AttributedLoadoutItem(slot, slotInfo.PrefabId, 1, new[] { slotInfo.SourceName }));
            }
        }

        bool hasBackpack = winningSlots.TryGetValue(LoadoutSlot.Backpack, out var backpackInfo) &&
                           !string.IsNullOrWhiteSpace(backpackInfo.PrefabId);
        bool seenTwoHanded = false;

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            int count = item.Count;
            if (isTwoHandedWeapon != null && isTwoHandedWeapon(item.PrefabId))
            {
                if (hasBackpack || seenTwoHanded)
                {
                    continue;
                }
                seenTwoHanded = true;
                count = 1;
            }
            result.Add(new AttributedLoadoutItem(null, item.PrefabId, count, item.Sources));
        }

        return result;
    }
}
