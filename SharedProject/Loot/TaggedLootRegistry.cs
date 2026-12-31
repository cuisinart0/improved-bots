using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Common;
using Barotrauma;

namespace ImprovedBots.Loot;

/// <summary>
/// Thread-safe registry of tagged item IDs for looting (authoritative on SP/Server,
/// mirrored via <see cref="LootNetworking"/> on MP clients). Whole containers/corpses are not valid tags.
/// </summary>
public static class TaggedLootRegistry
{
    private static readonly object StateLock = new();
    private static readonly HashSet<ushort> TaggedIds = new();
    private static ushort[] _cachedSnapshot = Array.Empty<ushort>();
    private static bool _snapshotDirty;

    public static event Action? Changed;

    public static int Count
    {
        get
        {
            lock (StateLock)
            {
                return TaggedIds.Count;
            }
        }
    }

    public static bool IsTagged(ushort itemId)
    {
        if (itemId == 0) { return false; }
        lock (StateLock)
        {
            return TaggedIds.Contains(itemId);
        }
    }

    public static bool IsTagged(Item? item) =>
        item != null && !item.Removed && IsTagged(item.ID);

    public static bool IsTagged(Character? character) =>
        character != null && !character.Removed && IsTagged(character.ID);

    public static bool Tag(ushort itemId)
    {
        if (itemId == 0) { return false; }
        bool added;
        lock (StateLock)
        {
            added = TaggedIds.Add(itemId);
            if (added) { _snapshotDirty = true; }
        }
        if (added)
        {
            Changed?.Invoke();
        }
        return added;
    }

    public static bool Untag(ushort itemId)
    {
        if (itemId == 0) { return false; }
        bool removed;
        lock (StateLock)
        {
            removed = TaggedIds.Remove(itemId);
            if (removed) { _snapshotDirty = true; }
        }
        if (removed)
        {
            Changed?.Invoke();
        }
        return removed;
    }

    public static bool SetTaggedMany(IEnumerable<ushort> itemIds, bool tag)
    {
        bool anyChanged = false;
        lock (StateLock)
        {
            foreach (ushort id in itemIds)
            {
                if (id == 0) { continue; }
                bool changed = tag ? TaggedIds.Add(id) : TaggedIds.Remove(id);
                if (changed) { anyChanged = true; }
            }
            if (anyChanged) { _snapshotDirty = true; }
        }

        if (anyChanged)
        {
            Changed?.Invoke();
        }
        return anyChanged;
    }

    public static void ReplaceAll(IEnumerable<ushort> itemIds)
    {
        lock (StateLock)
        {
            TaggedIds.Clear();
            foreach (ushort id in itemIds)
            {
                if (id != 0)
                {
                    TaggedIds.Add(id);
                }
            }
            _snapshotDirty = true;
        }
        Changed?.Invoke();
    }

    public static ushort[] GetSnapshot()
    {
        lock (StateLock)
        {
            if (_snapshotDirty)
            {
                _cachedSnapshot = TaggedIds.Count > 0 ? TaggedIds.ToArray() : Array.Empty<ushort>();
                _snapshotDirty = false;
            }
            return _cachedSnapshot;
        }
    }

    public static bool PruneInvalid(HashSet<Submarine> allowedSubs)
    {
        List<ushort>? toRemove = null;
        ushort[] snapshot = GetSnapshot();

        for (int i = 0; i < snapshot.Length; i++)
        {
            ushort id = snapshot[i];
            Entity? entity = Entity.FindEntityByID(id);
            // Whole corpses / storage containers are never valid tags anymore.
            if (entity is Character)
            {
                toRemove ??= new List<ushort>();
                toRemove.Add(id);
                continue;
            }

            if (entity is not Item item ||
                item.Removed ||
                LootHelpers.IsItemOnAllowedSub(item, allowedSubs) ||
                LootHelpers.IsOwnedByLivingCharacter(item) ||
                BotLootAndReturnHelpers.IsStorageContainerItem(item, out _))
            {
                toRemove ??= new List<ushort>();
                toRemove.Add(id);
            }
        }

        if (toRemove == null || toRemove.Count == 0)
        {
            return false;
        }

        bool anyRemoved = false;
        lock (StateLock)
        {
            for (int i = 0; i < toRemove.Count; i++)
            {
                if (TaggedIds.Remove(toRemove[i]))
                {
                    anyRemoved = true;
                }
            }
            if (anyRemoved) { _snapshotDirty = true; }
        }

        if (anyRemoved)
        {
            Changed?.Invoke();
        }
        return anyRemoved;
    }

    public static void Clear()
    {
        bool hadItems;
        lock (StateLock)
        {
            hadItems = TaggedIds.Count > 0;
            TaggedIds.Clear();
            _cachedSnapshot = Array.Empty<ushort>();
            _snapshotDirty = false;
        }
        if (hadItems)
        {
            Changed?.Invoke();
        }
    }
}
