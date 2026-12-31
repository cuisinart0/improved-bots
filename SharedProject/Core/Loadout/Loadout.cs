using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// Named collection of wearable slots and general inventory item entries assignable to bots.
/// </summary>
/// <remarks>Lives in <c>Core</c>: must not reference Barotrauma or Harmony so it can be unit-tested.</remarks>
public sealed class Loadout
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Dictionary<LoadoutSlot, string> Slots { get; } = new();
    public List<LoadoutEntry> Items { get; } = new();

    public Loadout() { }

    public Loadout(string id, string name)
    {
        Id = (id ?? string.Empty).Trim();
        Name = (name ?? string.Empty).Trim();
    }

    public string? GetSlot(LoadoutSlot slot) =>
        Slots.TryGetValue(slot, out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;

    public void SetSlot(LoadoutSlot slot, string? prefabId)
    {
        string normalized = NormalizePrefabId(prefabId);
        if (string.IsNullOrEmpty(normalized) || IsForbiddenPrefabId(normalized))
        {
            Slots.Remove(slot);
        }
        else
        {
            Slots[slot] = normalized;
        }
    }

    public void AddOrUpdateItem(string prefabId, int count)
    {
        string normalized = NormalizePrefabId(prefabId);
        if (string.IsNullOrEmpty(normalized) || IsForbiddenPrefabId(normalized)) { return; }

        var existing = Items.FirstOrDefault(e => string.Equals(e.PrefabId, normalized, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Count = Math.Max(1, count);
        }
        else
        {
            Items.Add(new LoadoutEntry(normalized, count));
        }
    }

    public bool AddItemIfMissing(string prefabId, int defaultCount = 1)
    {
        string normalized = NormalizePrefabId(prefabId);
        if (string.IsNullOrEmpty(normalized) || IsForbiddenPrefabId(normalized)) { return false; }

        if (Items.Any(e => string.Equals(e.PrefabId, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        Items.Add(new LoadoutEntry(normalized, Math.Max(1, defaultCount)));
        return true;
    }

    public Loadout Clone()
    {
        var copy = new Loadout(Id, Name);
        foreach (var kvp in Slots)
        {
            copy.Slots[kvp.Key] = kvp.Value;
        }
        foreach (var entry in Items)
        {
            copy.Items.Add(entry.Clone());
        }
        return copy;
    }

    public static string NormalizePrefabId(string? prefabId) =>
        (prefabId ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>ID cards are never allowed in loadouts.</summary>
    public static bool IsForbiddenPrefabId(string? prefabId)
    {
        if (string.IsNullOrWhiteSpace(prefabId)) { return false; }
        string n = NormalizePrefabId(prefabId);
        return n is "idcard" or "identitycard";
    }
}

/// <summary>
/// XML (de)serialization for <see cref="Loadout"/> presets and assignment maps.
/// </summary>
public static class LoadoutXmlSerializer
{
    public static XElement ToXml(IEnumerable<Loadout> loadouts)
    {
        var root = new XElement("Loadouts");
        if (loadouts == null) { return root; }

        foreach (var loadout in loadouts)
        {
            if (loadout == null || string.IsNullOrWhiteSpace(loadout.Id)) { continue; }
            root.Add(ToXml(loadout));
        }
        return root;
    }

    public static XElement ToXml(Loadout loadout)
    {
        var el = new XElement("Loadout",
            new XAttribute("id", loadout.Id.Trim()),
            new XAttribute("name", string.IsNullOrWhiteSpace(loadout.Name) ? loadout.Id.Trim() : loadout.Name.Trim()));

        var slotsEl = new XElement("Slots");
        foreach (var slot in LoadoutSlots.DisplayOrder)
        {
            string? prefab = loadout.GetSlot(slot);
            if (!string.IsNullOrEmpty(prefab) && !Loadout.IsForbiddenPrefabId(prefab))
            {
                slotsEl.Add(new XElement("Slot",
                    new XAttribute("type", slot.ToString()),
                    new XAttribute("item", prefab)));
            }
        }
        if (slotsEl.HasElements)
        {
            el.Add(slotsEl);
        }

        var itemsEl = new XElement("Items");
        foreach (var entry in loadout.Items)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.PrefabId)) { continue; }
            string normalized = Loadout.NormalizePrefabId(entry.PrefabId);
            if (Loadout.IsForbiddenPrefabId(normalized)) { continue; }

            var itemEl = new XElement("Item",
                new XAttribute("id", normalized),
                new XAttribute("count", Math.Max(1, entry.Count)));
            itemsEl.Add(itemEl);
        }
        if (itemsEl.HasElements)
        {
            el.Add(itemsEl);
        }

        return el;
    }

    public static List<Loadout> FromXml(XElement? root)
    {
        var result = new List<Loadout>();
        if (root == null) { return result; }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var child in root.Elements("Loadout"))
        {
            var loadout = FromXmlSingle(child);
            if (loadout != null && seenIds.Add(loadout.Id))
            {
                result.Add(loadout);
            }
        }
        return result;
    }

    public static Loadout? FromXmlSingle(XElement? el)
    {
        if (el == null) { return null; }

        string id = (el.Attribute("id")?.Value ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(id)) { return null; }

        string name = (el.Attribute("name")?.Value ?? id).Trim();
        var loadout = new Loadout(id, name);

        var slotsEl = el.Element("Slots");
        if (slotsEl != null)
        {
            foreach (var slotEl in slotsEl.Elements("Slot"))
            {
                if (LoadoutSlots.TryParse(slotEl.Attribute("type")?.Value, out var slot))
                {
                    loadout.SetSlot(slot, slotEl.Attribute("item")?.Value);
                }
            }
        }

        var itemsEl = el.Element("Items");
        if (itemsEl != null)
        {
            foreach (var itemEl in itemsEl.Elements("Item"))
            {
                string itemId = itemEl.Attribute("id")?.Value ?? string.Empty;
                int count = int.TryParse(itemEl.Attribute("count")?.Value, out int parsedCount) ? parsedCount : 1;
                loadout.AddOrUpdateItem(itemId, count);
            }
        }

        return loadout;
    }

    public static XElement AssignmentsToXml(IReadOnlyDictionary<int, List<string>> assignments)
    {
        var root = new XElement("ImprovedBotsLoadoutAssignments");
        if (assignments == null) { return root; }

        foreach (var kvp in assignments.OrderBy(k => k.Key))
        {
            if (kvp.Value == null || kvp.Value.Count == 0) { continue; }
            string joined = string.Join(",", kvp.Value.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (string.IsNullOrEmpty(joined)) { continue; }

            root.Add(new XElement("Assignment",
                new XAttribute("charId", kvp.Key),
                new XAttribute("loadouts", joined)));
        }
        return root;
    }

    public static Dictionary<int, List<string>> AssignmentsFromXml(XElement? root)
    {
        var map = new Dictionary<int, List<string>>();
        if (root == null) { return map; }

        foreach (var el in root.Elements("Assignment"))
        {
            if (!int.TryParse(el.Attribute("charId")?.Value, out int charId)) { continue; }
            string raw = el.Attribute("loadouts")?.Value ?? string.Empty;
            var list = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (list.Count > 0)
            {
                map[charId] = list;
            }
        }
        return map;
    }
}
