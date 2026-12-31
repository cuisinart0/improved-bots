using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Scheduling;

/// <summary>
/// Lightweight snapshot of a pickable item currently aboard a submarine.
/// Rebuilt on a fixed interval (e.g. 2 s) so multiple bots/features can query items without scanning <see cref="Item.ItemList"/> repeatedly.
/// </summary>
public static class ItemIndex
{
    public readonly record struct IndexedItem(
        Item Item,
        Submarine Submarine,
        Hull? Hull,
        Item? Container,
        Entity? RootOwner,
        Vector2 WorldPosition,
        int Quality,
        float ConditionPercentage);

    private static readonly Identifier AmmoBoxTag = "ammobox".ToIdentifier();
    private static readonly Identifier CuttingEquipmentTag = "cuttingequipment".ToIdentifier();

    private sealed class IndexBuffer
    {
        public readonly Dictionary<Identifier, List<IndexedItem>> ByPrefab = new();
        public readonly Dictionary<Identifier, List<IndexedItem>> ByTag = new();
        public readonly List<Item> Reactors = new();
        public readonly List<Item> Fabricators = new();
        public readonly List<Item> Deconstructors = new();
        public readonly List<Item> Turrets = new();

        public void ClearContentsRetainingBuckets()
        {
            foreach (var list in ByPrefab.Values)
            {
                list.Clear();
            }
            foreach (var list in ByTag.Values)
            {
                list.Clear();
            }
            Reactors.Clear();
            Fabricators.Clear();
            Deconstructors.Clear();
            Turrets.Clear();
        }

        public void ResetAll()
        {
            ByPrefab.Clear();
            ByTag.Clear();
            Reactors.Clear();
            Fabricators.Clear();
            Deconstructors.Clear();
            Turrets.Clear();
        }
    }

    private static readonly object SyncRoot = new();
    private static IndexBuffer _front = new();
    private static IndexBuffer _back = new();
    private static HashSet<ushort> _previousIds = new();
    private static HashSet<ushort> _currentIds = new();
    private static readonly HashSet<Identifier> PendingNewPrefabs = new();
    private static readonly Identifier[] TrackedTags =
    {
        AmmoBoxTag,
        Tags.Crate,
        Tags.Scooter,
        Tags.OxygenSource,
        CuttingEquipmentTag,
        Tags.ReactorFuel
    };

    /// <summary>Monotonically incremented each time <see cref="Rebuild"/> completes.</summary>
    public static int Version { get; private set; }

    /// <summary>Unpaused game time (<see cref="Timing.TotalTimeUnpaused"/>) when <see cref="Rebuild"/> last completed.</summary>
    public static double LastRebuildTime { get; private set; }

    /// <summary>Prefab identifiers of items that appeared since the previous <see cref="Rebuild"/>.</summary>
    public static HashSet<Identifier> NewlyAppearedPrefabs { get; } = new();

    /// <summary>Tags of items that appeared since the previous <see cref="Rebuild"/>.</summary>
    public static HashSet<Identifier> NewlyAppearedTags { get; } = new();

    /// <summary>
    /// Rebuilds the index only if it has never been built or is older than <paramref name="maxAgeSeconds"/>.
    /// Returns true if a rebuild occurred.
    /// </summary>
    public static bool EnsureFresh(double maxAgeSeconds)
    {
        double now = Timing.TotalTimeUnpaused;
        lock (SyncRoot)
        {
            if (Version > 0 && now >= LastRebuildTime && (now - LastRebuildTime) < maxAgeSeconds)
            {
                return false;
            }
        }

        Rebuild();
        return true;
    }

    /// <summary>
    /// Drains all newly appeared prefab identifiers accumulated since the last call into <paramref name="destination"/>.
    /// </summary>
    public static bool ConsumePendingNewPrefabs(List<string> destination)
    {
        destination.Clear();
        lock (SyncRoot)
        {
            if (PendingNewPrefabs.Count == 0) { return false; }
            foreach (var id in PendingNewPrefabs)
            {
                destination.Add(id.Value);
            }
            PendingNewPrefabs.Clear();
            return destination.Count > 0;
        }
    }

    /// <summary>Rebuilds the index from <see cref="Item.ItemList"/> for player-relevant submarines.</summary>
    public static void Rebuild()
    {
        lock (SyncRoot)
        {
            _back.ClearContentsRetainingBuckets();
            NewlyAppearedPrefabs.Clear();
            NewlyAppearedTags.Clear();
            _currentIds.Clear();

            bool hadPrevious = Version > 0;
            var mainSub = Submarine.MainSub;
            var items = Item.ItemList;

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || item.Removed) { continue; }

                var sub = item.Submarine;
                if (sub == null) { continue; }
                // Skip outposts, wrecks, ruins, beacon stations, and AI-controlled enemy subs.
                if (sub != mainSub && (!sub.Info.IsPlayer || sub.Info.IsOutpost)) { continue; }

                if (item.Prefab == null || item.Prefab.Identifier.IsEmpty) { continue; }

                // Record onboard machine/turret fixtures before the Pickable skip since they are non-pickable.
                var itemComps = item.Components;
                bool addedReactor = false;
                bool addedFabricator = false;
                bool addedDeconstructor = false;
                bool addedTurret = false;
                for (int c = 0; c < itemComps.Count; c++)
                {
                    switch (itemComps[c])
                    {
                        case ReactorBase when !addedReactor:
                            _back.Reactors.Add(item);
                            addedReactor = true;
                            break;
                        case Fabricator when !addedFabricator:
                            _back.Fabricators.Add(item);
                            addedFabricator = true;
                            break;
                        case Deconstructor when !addedDeconstructor:
                            _back.Deconstructors.Add(item);
                            addedDeconstructor = true;
                            break;
                        case Turret when !addedTurret:
                            _back.Turrets.Add(item);
                            addedTurret = true;
                            break;
                    }
                }

                // Skip structural/non-pickable fixtures from the general pickable item index.
                var pickable = item.GetComponent<Pickable>();
                if (pickable == null || !pickable.CanBePicked || pickable.IsAttached) { continue; }

                Entity? rootOwner = item.GetRootInventoryOwner();
                Vector2 worldPos = (rootOwner ?? item).WorldPosition;
                Hull? hull = (rootOwner as Item)?.CurrentHull ?? (rootOwner as Character)?.CurrentHull ?? item.CurrentHull;

                var indexed = new IndexedItem(
                    Item: item,
                    Submarine: sub,
                    Hull: hull,
                    Container: item.Container,
                    RootOwner: rootOwner,
                    WorldPosition: worldPos,
                    Quality: item.Quality,
                    ConditionPercentage: item.ConditionPercentage);

                var prefabId = item.Prefab.Identifier;
                AddToBucket(_back.ByPrefab, prefabId, indexed);

                bool isAvailableSource =
                    rootOwner is not Character &&
                    item.ConditionPercentage > 0f &&
                    (item.Container == null ||
                     (item.Container.GetComponent<Fabricator>() == null &&
                      item.Container.GetComponent<Deconstructor>() == null));
                bool isNew = isAvailableSource && _currentIds.Add(item.ID) && hadPrevious && !_previousIds.Contains(item.ID);
                if (isNew)
                {
                    NewlyAppearedPrefabs.Add(prefabId);
                    PendingNewPrefabs.Add(prefabId);
                }

                // Only index tags actually queried by mod features (avoids inserting tens of thousands of generic tags like "smallitem").
                for (int t = 0; t < TrackedTags.Length; t++)
                {
                    var tag = TrackedTags[t];
                    if (!item.HasTag(tag)) { continue; }
                    AddToBucket(_back.ByTag, tag, indexed);
                    if (isNew)
                    {
                        NewlyAppearedTags.Add(tag);
                    }
                }
            }

            (_front, _back) = (_back, _front);
            (_previousIds, _currentIds) = (_currentIds, _previousIds);
            Version++;
            LastRebuildTime = Timing.TotalTimeUnpaused;
        }
    }

    public static IReadOnlyList<IndexedItem> FindByPrefab(Identifier prefabId)
    {
        if (prefabId.IsEmpty) { return Array.Empty<IndexedItem>(); }
        lock (SyncRoot)
        {
            return _front.ByPrefab.TryGetValue(prefabId, out var list) && list.Count > 0
                ? list
                : Array.Empty<IndexedItem>();
        }
    }

    public static IReadOnlyList<IndexedItem> FindByTag(Identifier tag)
    {
        if (tag.IsEmpty) { return Array.Empty<IndexedItem>(); }
        lock (SyncRoot)
        {
            return _front.ByTag.TryGetValue(tag, out var list) && list.Count > 0
                ? list
                : Array.Empty<IndexedItem>();
        }
    }

    public static IReadOnlyList<Item> FindReactors()
    {
        lock (SyncRoot)
        {
            return _front.Reactors.Count > 0 ? _front.Reactors : Array.Empty<Item>();
        }
    }

    public static IReadOnlyList<Item> FindFabricators()
    {
        lock (SyncRoot)
        {
            return _front.Fabricators.Count > 0 ? _front.Fabricators : Array.Empty<Item>();
        }
    }

    public static IReadOnlyList<Item> FindDeconstructors()
    {
        lock (SyncRoot)
        {
            return _front.Deconstructors.Count > 0 ? _front.Deconstructors : Array.Empty<Item>();
        }
    }

    public static IReadOnlyList<Item> FindTurrets()
    {
        lock (SyncRoot)
        {
            return _front.Turrets.Count > 0 ? _front.Turrets : Array.Empty<Item>();
        }
    }

    public static void Clear()
    {
        lock (SyncRoot)
        {
            _front.ResetAll();
            _back.ResetAll();
            _previousIds.Clear();
            _currentIds.Clear();
            NewlyAppearedPrefabs.Clear();
            NewlyAppearedTags.Clear();
            PendingNewPrefabs.Clear();
            Version = 0;
            LastRebuildTime = 0.0;
        }
    }

    private static void AddToBucket(Dictionary<Identifier, List<IndexedItem>> map, Identifier key, IndexedItem entry)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = new List<IndexedItem>(4);
            map[key] = list;
        }
        list.Add(entry);
    }
}
