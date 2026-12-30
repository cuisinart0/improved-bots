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
    /// Flat per-entry list of excluded ingredient prefab identifiers (normalized lowercase).
    /// Applies to multi-choice ingredient slots (<c>RequiredItem.ItemPrefabs.Count &gt; 1</c>).
    /// </summary>
    public HashSet<string> ExcludedIngredientIds { get; } = new(StringComparer.OrdinalIgnoreCase);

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
        bool suspended = false,
        IEnumerable<string>? excludedIngredientIds = null)
    {
        PrefabId = NormalizeId(prefabId);
        RecipeHash = recipeHash;
        MinCount = minCount;
        MaxCount = maxCount;
        IncludeEquipped = includeEquipped;
        ReplaceLowerQuality = replaceLowerQuality;
        PreferredBotCharacterId = preferredBotCharacterId;
        Suspended = suspended;
        if (excludedIngredientIds != null)
        {
            SetExcludedIngredients(excludedIngredientIds);
        }
        Normalize();
    }

    public bool IsIngredientExcluded(string? prefabId)
    {
        string normalized = NormalizeId(prefabId);
        return normalized.Length > 0 && ExcludedIngredientIds.Contains(normalized);
    }

    public void SetExcludedIngredients(IEnumerable<string>? ids)
    {
        ExcludedIngredientIds.Clear();
        if (ids == null) { return; }
        foreach (string id in ids)
        {
            string normalized = NormalizeId(id);
            if (normalized.Length > 0)
            {
                ExcludedIngredientIds.Add(normalized);
            }
        }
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
            ExcludedIngredientIds.Clear();
        }
        else if (MinCount < 0)
        {
            MinCount = 0;
        }

        if (ExcludedIngredientIds.Count > 0)
        {
            var normalized = new List<string>(ExcludedIngredientIds.Count);
            foreach (string id in ExcludedIngredientIds)
            {
                string n = NormalizeId(id);
                if (n.Length > 0)
                {
                    normalized.Add(n);
                }
            }
            ExcludedIngredientIds.Clear();
            foreach (string n in normalized)
            {
                ExcludedIngredientIds.Add(n);
            }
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

    public AutoBuildEntry Clone()
    {
        var copy = new AutoBuildEntry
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
        foreach (string id in ExcludedIngredientIds)
        {
            copy.ExcludedIngredientIds.Add(id);
        }
        return copy;
    }
}
