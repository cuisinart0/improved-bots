using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// Single target entry in an Auto-build configuration or preset.
/// </summary>
public sealed class AutoBuildEntry
{
    private static readonly HashSet<string> ForbiddenIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "idcard",
        "identitycard"
    };

    public string PrefabId { get; set; } = string.Empty;
    public int MinCount { get; set; }
    public int? MaxCount { get; set; }
    public bool IncludeEquipped { get; set; }
    public bool ReplaceLowerQuality { get; set; }

    /// <summary>
    /// Preferred builder for this entry, keyed by
    /// <c>CharacterInfo.GetIdentifierUsingOriginalName()</c>.
    /// <see langword="null"/> means Auto (rank the best available bot).
    /// </summary>
    public int? PreferredBotCharacterId { get; set; }

    public AutoBuildEntry()
    {
    }

    public AutoBuildEntry(
        string prefabId,
        int minCount = 0,
        int? maxCount = null,
        bool includeEquipped = false,
        bool replaceLowerQuality = false,
        int? preferredBotCharacterId = null)
    {
        PrefabId = NormalizeId(prefabId);
        MinCount = minCount;
        MaxCount = maxCount;
        IncludeEquipped = includeEquipped;
        ReplaceLowerQuality = replaceLowerQuality;
        PreferredBotCharacterId = preferredBotCharacterId;
        Normalize();
    }

    public static string NormalizeId(string? id) =>
        string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim().ToLowerInvariant();

    public static bool IsForbiddenPrefabId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && ForbiddenIds.Contains(id.Trim());

    public void Normalize(bool isCraftable = true, bool supportsQualityReplace = true)
    {
        PrefabId = NormalizeId(PrefabId);

        if (!isCraftable)
        {
            MinCount = 0;
            ReplaceLowerQuality = false;
        }
        else if (MinCount < 0)
        {
            MinCount = 0;
        }

        if (!supportsQualityReplace)
        {
            ReplaceLowerQuality = false;
        }

        if (MaxCount.HasValue && MaxCount.Value < MinCount)
        {
            MaxCount = MinCount;
        }
    }

    public AutoBuildEntry Clone() => new()
    {
        PrefabId = PrefabId,
        MinCount = MinCount,
        MaxCount = MaxCount,
        IncludeEquipped = IncludeEquipped,
        ReplaceLowerQuality = ReplaceLowerQuality,
        PreferredBotCharacterId = PreferredBotCharacterId
    };
}
