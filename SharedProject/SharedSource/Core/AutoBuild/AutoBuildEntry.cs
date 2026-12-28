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
    /// <summary>
    /// Optional specific <c>FabricationRecipe.RecipeHash</c> variant (0 = legacy/default first recipe for <see cref="PrefabId"/>).
    /// </summary>
    public uint RecipeHash { get; set; }
    public int MinCount { get; set; }
    public int? MaxCount { get; set; }
    public bool IncludeEquipped { get; set; }
    public bool ReplaceLowerQuality { get; set; }
    public bool Suspended { get; set; }

    /// <summary>
    /// Preferred builder for this entry, keyed by
    /// <c>CharacterInfo.GetIdentifierUsingOriginalName()</c>.
    /// <see langword="null"/> means Auto (rank the best available bot).
    /// </summary>
    public int? PreferredBotCharacterId { get; set; }

    private string? _cachedEntryKey;
    private string? _cachedKeyPrefabId;
    private uint _cachedKeyRecipeHash;

    /// <summary>
    /// Unique rule key combining <see cref="PrefabId"/> and <see cref="RecipeHash"/> so multiple
    /// recipe variants of the same item (e.g. Fuel Rod vs Recycle Fuel Rod) can coexist in a config.
    /// </summary>
    public string EntryKey
    {
        get
        {
            if (_cachedEntryKey == null ||
                !string.Equals(_cachedKeyPrefabId, PrefabId, StringComparison.Ordinal) ||
                _cachedKeyRecipeHash != RecipeHash)
            {
                _cachedKeyPrefabId = PrefabId;
                _cachedKeyRecipeHash = RecipeHash;
                _cachedEntryKey = BuildEntryKey(PrefabId, RecipeHash);
            }
            return _cachedEntryKey;
        }
    }

    public AutoBuildEntry()
    {
    }

    public AutoBuildEntry(
        string prefabId,
        int minCount = 0,
        int? maxCount = null,
        bool includeEquipped = false,
        bool replaceLowerQuality = false,
        int? preferredBotCharacterId = null,
        uint recipeHash = 0,
        bool suspended = false)
    {
        PrefabId = NormalizeId(prefabId);
        RecipeHash = recipeHash;
        MinCount = minCount;
        MaxCount = maxCount;
        IncludeEquipped = includeEquipped;
        ReplaceLowerQuality = replaceLowerQuality;
        PreferredBotCharacterId = preferredBotCharacterId;
        Suspended = suspended;
        Normalize();
    }

    public static string BuildEntryKey(string? prefabId, uint recipeHash)
    {
        string id = NormalizeId(prefabId);
        return recipeHash == 0 ? id : $"{id}#{recipeHash}";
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
            RecipeHash = 0;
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
        RecipeHash = RecipeHash,
        MinCount = MinCount,
        MaxCount = MaxCount,
        IncludeEquipped = IncludeEquipped,
        ReplaceLowerQuality = ReplaceLowerQuality,
        PreferredBotCharacterId = PreferredBotCharacterId,
        Suspended = Suspended
    };
}
