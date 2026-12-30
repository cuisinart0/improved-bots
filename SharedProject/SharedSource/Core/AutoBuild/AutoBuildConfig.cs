using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// Active campaign-level Auto-build configuration.
/// </summary>
public sealed class AutoBuildConfig
{
    public const int DefaultQualityThresholdPercent = 50;

    public bool Enabled { get; set; } = true;
    public int QualityThresholdPercent { get; set; } = DefaultQualityThresholdPercent;
    public List<AutoBuildEntry> Entries { get; } = new();

    public void Normalize()
    {
        QualityThresholdPercent = Math.Clamp(QualityThresholdPercent, 1, 100);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            var entry = Entries[i];
            if (entry == null)
            {
                Entries.RemoveAt(i);
                continue;
            }

            entry.Normalize();
            if (string.IsNullOrEmpty(entry.PrefabId) || AutoBuildEntry.IsForbiddenPrefabId(entry.PrefabId))
            {
                Entries.RemoveAt(i);
            }
        }

        // Deduplicate preserving top-to-bottom priority (first occurrence wins).
        for (int i = 0; i < Entries.Count; i++)
        {
            if (!seen.Add(Entries[i].EntryKey))
            {
                Entries.RemoveAt(i);
                i--;
            }
        }
    }

    public AutoBuildEntry AddOrUpdateEntry(AutoBuildEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var copy = entry.Clone();
        copy.Normalize();
        if (string.IsNullOrEmpty(copy.PrefabId) || AutoBuildEntry.IsForbiddenPrefabId(copy.PrefabId))
        {
            return copy;
        }

        int existingIndex = Entries.FindIndex(e => string.Equals(e.EntryKey, copy.EntryKey, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            Entries[existingIndex] = copy;
        }
        else
        {
            Entries.Add(copy);
        }

        return copy;
    }

    public bool RemoveEntry(string prefabId, uint? recipeHash = null)
    {
        string normalized = AutoBuildEntry.NormalizeId(prefabId);
        if (recipeHash.HasValue)
        {
            string key = AutoBuildEntry.BuildEntryKey(normalized, recipeHash.Value);
            return Entries.RemoveAll(e => string.Equals(e.EntryKey, key, StringComparison.OrdinalIgnoreCase)) > 0;
        }
        return Entries.RemoveAll(e => string.Equals(e.PrefabId, normalized, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    public bool MoveEntry(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= Entries.Count ||
            toIndex < 0 || toIndex >= Entries.Count ||
            fromIndex == toIndex)
        {
            return false;
        }

        var item = Entries[fromIndex];
        Entries.RemoveAt(fromIndex);
        Entries.Insert(toIndex, item);
        return true;
    }

    public AutoBuildConfig Clone()
    {
        var copy = new AutoBuildConfig
        {
            Enabled = Enabled,
            QualityThresholdPercent = QualityThresholdPercent
        };
        for (int i = 0; i < Entries.Count; i++)
        {
            copy.Entries.Add(Entries[i].Clone());
        }
        copy.Normalize();
        return copy;
    }
}

/// <summary>
/// Named global Auto-build preset reusable across campaigns.
/// </summary>
public sealed class AutoBuildPreset
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int QualityThresholdPercent { get; set; } = AutoBuildConfig.DefaultQualityThresholdPercent;
    public List<AutoBuildEntry> Entries { get; } = new();

    public AutoBuildPreset()
    {
    }

    public AutoBuildPreset(string id, string name, int qualityThresholdPercent = AutoBuildConfig.DefaultQualityThresholdPercent)
    {
        Id = id?.Trim() ?? string.Empty;
        Name = name?.Trim() ?? string.Empty;
        QualityThresholdPercent = Math.Clamp(qualityThresholdPercent, 1, 100);
    }

    public AutoBuildConfig ToConfig(bool enabled = true)
    {
        var config = new AutoBuildConfig
        {
            Enabled = enabled,
            QualityThresholdPercent = QualityThresholdPercent
        };
        for (int i = 0; i < Entries.Count; i++)
        {
            config.Entries.Add(Entries[i].Clone());
        }
        config.Normalize();
        return config;
    }

    public static AutoBuildPreset FromConfig(string id, string name, AutoBuildConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var preset = new AutoBuildPreset(id, name, config.QualityThresholdPercent);
        for (int i = 0; i < config.Entries.Count; i++)
        {
            preset.Entries.Add(config.Entries[i].Clone());
        }
        return preset;
    }

    public AutoBuildPreset Clone()
    {
        var copy = new AutoBuildPreset(Id, Name, QualityThresholdPercent);
        for (int i = 0; i < Entries.Count; i++)
        {
            copy.Entries.Add(Entries[i].Clone());
        }
        return copy;
    }
}

/// <summary>
/// XML serializer for active Auto-build configs and global named presets.
/// </summary>
public static class AutoBuildXmlSerializer
{
    public const string ConfigElementName = "ImprovedBotsAutoBuildConfig";
    public const string PresetsElementName = "ImprovedBotsAutoBuildPresets";

    public static XElement ConfigToXml(AutoBuildConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var normalized = config.Clone();

        var root = new XElement(ConfigElementName,
            new XAttribute("enabled", normalized.Enabled ? "true" : "false"),
            new XAttribute("qualitythreshold", normalized.QualityThresholdPercent.ToString(CultureInfo.InvariantCulture)));

        for (int i = 0; i < normalized.Entries.Count; i++)
        {
            root.Add(EntryToXml(normalized.Entries[i]));
        }

        return root;
    }

    public static AutoBuildConfig ConfigFromXml(XElement? element)
    {
        var config = new AutoBuildConfig();
        if (element == null) { return config; }

        if (bool.TryParse(element.Attribute("enabled")?.Value, out bool enabled))
        {
            config.Enabled = enabled;
        }

        if (int.TryParse(element.Attribute("qualitythreshold")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int threshold))
        {
            config.QualityThresholdPercent = threshold;
        }

        foreach (var entryEl in element.Elements("Entry"))
        {
            var entry = EntryFromXml(entryEl);
            if (entry != null)
            {
                config.Entries.Add(entry);
            }
        }

        config.Normalize();
        return config;
    }

    public static XElement PresetsToXml(IEnumerable<AutoBuildPreset> presets)
    {
        var root = new XElement(PresetsElementName);
        if (presets != null)
        {
            foreach (var preset in presets)
            {
                if (preset != null && !string.IsNullOrWhiteSpace(preset.Id))
                {
                    root.Add(PresetToXml(preset));
                }
            }
        }
        return root;
    }

    public static List<AutoBuildPreset> PresetsFromXml(XElement? root)
    {
        var list = new List<AutoBuildPreset>();
        if (root == null) { return list; }

        foreach (var el in root.Elements("Preset"))
        {
            var preset = PresetFromXml(el);
            if (preset != null)
            {
                list.Add(preset);
            }
        }
        return list;
    }

    public static XElement PresetToXml(AutoBuildPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        var config = preset.ToConfig();

        var el = new XElement("Preset",
            new XAttribute("id", preset.Id.Trim()),
            new XAttribute("name", preset.Name.Trim()),
            new XAttribute("qualitythreshold", config.QualityThresholdPercent.ToString(CultureInfo.InvariantCulture)));

        for (int i = 0; i < config.Entries.Count; i++)
        {
            el.Add(EntryToXml(config.Entries[i]));
        }

        return el;
    }

    public static AutoBuildPreset? PresetFromXml(XElement? el)
    {
        if (el == null) { return null; }

        string? id = el.Attribute("id")?.Value?.Trim();
        if (string.IsNullOrWhiteSpace(id)) { return null; }

        string name = el.Attribute("name")?.Value?.Trim() ?? id;
        int threshold = AutoBuildConfig.DefaultQualityThresholdPercent;
        if (int.TryParse(el.Attribute("qualitythreshold")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedThreshold))
        {
            threshold = parsedThreshold;
        }

        var preset = new AutoBuildPreset(id, name, threshold);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entryEl in el.Elements("Entry"))
        {
            var entry = EntryFromXml(entryEl);
            if (entry != null && seen.Add(entry.EntryKey))
            {
                preset.Entries.Add(entry);
            }
        }

        return preset;
    }

    private static XElement EntryToXml(AutoBuildEntry entry)
    {
        var el = new XElement("Entry",
            new XAttribute("prefab", entry.PrefabId),
            new XAttribute("min", entry.MinCount.ToString(CultureInfo.InvariantCulture)));

        if (entry.RecipeHash != 0)
        {
            el.Add(new XAttribute("recipehash", entry.RecipeHash.ToString(CultureInfo.InvariantCulture)));
        }
        if (entry.MaxCount.HasValue)
        {
            el.Add(new XAttribute("max", entry.MaxCount.Value.ToString(CultureInfo.InvariantCulture)));
        }
        if (entry.IncludeEquipped)
        {
            el.Add(new XAttribute("equipped", "true"));
        }
        if (entry.ReplaceLowerQuality)
        {
            el.Add(new XAttribute("replacequality", "true"));
        }
        if (entry.PreferredBotCharacterId.HasValue)
        {
            el.Add(new XAttribute(
                "preferredbot",
                entry.PreferredBotCharacterId.Value.ToString(CultureInfo.InvariantCulture)));
        }
        if (entry.Suspended)
        {
            el.Add(new XAttribute("suspended", "true"));
        }
        if (entry.ExcludedIngredientIds.Count > 0)
        {
            var sorted = new List<string>(entry.ExcludedIngredientIds);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sorted.Count; i++)
            {
                el.Add(new XElement("Exclude", new XAttribute("prefab", sorted[i])));
            }
        }

        return el;
    }

    private static AutoBuildEntry? EntryFromXml(XElement? el)
    {
        if (el == null) { return null; }

        string prefabId = AutoBuildEntry.NormalizeId(el.Attribute("prefab")?.Value);
        if (string.IsNullOrEmpty(prefabId) || AutoBuildEntry.IsForbiddenPrefabId(prefabId))
        {
            return null;
        }

        int min = 0;
        if (int.TryParse(el.Attribute("min")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedMin))
        {
            min = Math.Max(0, parsedMin);
        }

        int? max = null;
        if (int.TryParse(el.Attribute("max")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedMax))
        {
            max = Math.Max(min, parsedMax);
        }

        uint recipeHash = 0;
        if (uint.TryParse(el.Attribute("recipehash")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedHash))
        {
            recipeHash = parsedHash;
        }

        bool equipped = bool.TryParse(el.Attribute("equipped")?.Value, out bool parsedEquipped) && parsedEquipped;
        bool replaceQuality = bool.TryParse(el.Attribute("replacequality")?.Value, out bool parsedReplaceQuality) && parsedReplaceQuality;
        bool suspended = bool.TryParse(el.Attribute("suspended")?.Value, out bool parsedSuspended) && parsedSuspended;

        int? preferredBot = null;
        if (int.TryParse(
                el.Attribute("preferredbot")?.Value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int parsedPreferredBot))
        {
            preferredBot = parsedPreferredBot;
        }

        List<string>? excludedIngredients = null;
        foreach (var excludeEl in el.Elements("Exclude"))
        {
            string excludedId = AutoBuildEntry.NormalizeId(excludeEl.Attribute("prefab")?.Value);
            if (excludedId.Length > 0)
            {
                excludedIngredients ??= new List<string>();
                excludedIngredients.Add(excludedId);
            }
        }

        return new AutoBuildEntry(prefabId, min, max, equipped, replaceQuality, preferredBot, recipeHash, suspended, excludedIngredients);
    }
}
