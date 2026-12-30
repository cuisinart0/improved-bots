using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.Common;

/// <summary>
/// Pure helper for serializing, normalizing, and matching item-prefab exclusion lists
/// shared across Auto-Build ingredient filters and Auto-Deconstruct crate filters.
/// </summary>
public static class ItemExclusionList
{
    public const string DefaultSentinel = "__default__";

    public static string NormalizeId(string? id) =>
        string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim().ToLowerInvariant();

    /// <summary>
    /// True when an item should be excluded by default (currently Sarissa items).
    /// </summary>
    public static bool IsDefaultExcluded(string? prefabId, string? displayName) =>
        (prefabId != null && prefabId.Contains("sarissa", StringComparison.OrdinalIgnoreCase)) ||
        (displayName != null && displayName.Contains("sarissa", StringComparison.OrdinalIgnoreCase));

    public static HashSet<string> ParseSerialized(string? raw, out bool isDefaultSentinel)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (raw == null || string.Equals(raw.Trim(), DefaultSentinel, StringComparison.OrdinalIgnoreCase))
        {
            isDefaultSentinel = true;
            return result;
        }

        isDefaultSentinel = false;
        string[] parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string normalized = NormalizeId(parts[i]);
            if (normalized.Length > 0)
            {
                result.Add(normalized);
            }
        }
        return result;
    }

    public static string Serialize(IEnumerable<string>? excludedIds)
    {
        if (excludedIds == null) { return string.Empty; }

        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in excludedIds)
        {
            string normalized = NormalizeId(raw);
            if (normalized.Length > 0)
            {
                unique.Add(normalized);
            }
        }

        if (unique.Count == 0) { return string.Empty; }

        var sorted = new List<string>(unique);
        sorted.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join(",", sorted);
    }

    public static bool IsExcluded(
        string? prefabId,
        string? displayName,
        bool isDefaultSentinel,
        IReadOnlySet<string>? explicitExclusions)
    {
        if (isDefaultSentinel)
        {
            return IsDefaultExcluded(prefabId, displayName);
        }

        if (explicitExclusions == null || explicitExclusions.Count == 0)
        {
            return false;
        }

        string normalized = NormalizeId(prefabId);
        return normalized.Length > 0 && explicitExclusions.Contains(normalized);
    }
}
