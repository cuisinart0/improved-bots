using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Core.AutoDeconstruct;
using ImprovedBots.Core.Common;
using ImprovedBots.Settings;
using ImprovedBots.Common.Items;
using Barotrauma;
using Barotrauma.Plugins;

namespace ImprovedBots.AutoDeconstruct;

/// <summary>
/// Registers and exposes settings for automatically deconstructing empty ammo boxes
/// and empty item delivery crates via Barotrauma's native Mod Settings menu.
/// </summary>
public static class AutoDeconstructSettings
{
    public static readonly Identifier HeaderSettingId = "improvedbots.header.autodeconstruct".ToIdentifier();
    public static readonly Identifier EmptyAmmoBoxesSettingId = "improvedbots.autodeconstruct.emptyammoboxes".ToIdentifier();
    public static readonly Identifier ExcludedAmmoBoxesSettingId = "improvedbots.autodeconstruct.excludedammoboxes".ToIdentifier();
    public static readonly Identifier DeliveryCratesSettingId = "improvedbots.autodeconstruct.deliverycrates".ToIdentifier();
    public static readonly Identifier ExcludedCratesSettingId = "improvedbots.autodeconstruct.excludedcrates".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _emptyAmmoBoxesSetting;
    private static ExcludedItemsSetting? _excludedAmmoBoxesSetting;
    private static BooleanSetting? _deliveryCratesSetting;
    private static ExcludedItemsSetting? _excludedCratesSetting;
    private static bool? _testOverrideEmptyAmmoBoxes;
    private static bool? _testOverrideDeliveryCrates;
    private static bool _hasTestOverrideExcludedAmmoBoxes;
    private static HashSet<string>? _testOverrideExcludedAmmoBoxes;
    private static bool _hasTestOverrideExcludedCrates;
    private static HashSet<string>? _testOverrideExcludedCrates;
    private static bool _initialized;

    public static bool DeconstructEmptyAmmoBoxes =>
        _testOverrideEmptyAmmoBoxes ?? _emptyAmmoBoxesSetting?.Value ?? AutoDeconstructConfig.DefaultDeconstructEmptyAmmoBoxes;

    public static bool DeconstructDeliveryCrates =>
        _testOverrideDeliveryCrates ?? _deliveryCratesSetting?.Value ?? AutoDeconstructConfig.DefaultDeconstructDeliveryCrates;

    public static bool IsAmmoBoxExcluded(ItemPrefab? prefab)
    {
        if (_hasTestOverrideExcludedAmmoBoxes)
        {
            return ItemExclusionList.IsExcluded(
                prefab?.Identifier.Value,
                prefab?.Name.Value,
                isDefaultSentinel: _testOverrideExcludedAmmoBoxes == null,
                _testOverrideExcludedAmmoBoxes);
        }

        if (_excludedAmmoBoxesSetting != null)
        {
            return _excludedAmmoBoxesSetting.IsItemExcluded(prefab);
        }

        return ItemExclusionList.IsDefaultExcluded(prefab?.Identifier.Value, prefab?.Name.Value);
    }

    public static bool IsCrateExcluded(ItemPrefab? prefab)
    {
        if (_hasTestOverrideExcludedCrates)
        {
            return ItemExclusionList.IsExcluded(
                prefab?.Identifier.Value,
                prefab?.Name.Value,
                isDefaultSentinel: _testOverrideExcludedCrates == null,
                _testOverrideExcludedCrates);
        }

        if (_excludedCratesSetting != null)
        {
            return _excludedCratesSetting.IsItemExcluded(prefab);
        }

        return ItemExclusionList.IsDefaultExcluded(prefab?.Identifier.Value, prefab?.Name.Value);
    }

    public static List<ItemPrefab> GetEligibleAmmoBoxPrefabs()
    {
        var list = new List<ItemPrefab>();
        foreach (var prefab in ItemPrefab.Prefabs)
        {
            if (prefab == null || prefab.Identifier.IsEmpty) { continue; }
            if (!prefab.Tags.Contains(AmmoBox.Tag)) { continue; }
            if (!prefab.AllowDeconstruct) { continue; }
            if (prefab.DeconstructItems.Any() &&
                prefab.DeconstructItems.All(d => d.RequiredOtherItem.Length > 0))
            {
                continue;
            }
            list.Add(prefab);
        }

        list.Sort((a, b) => string.Compare(a.Name.Value, b.Name.Value, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    public static List<ItemPrefab> GetEligibleCratePrefabs()
    {
        var list = new List<ItemPrefab>();
        foreach (var prefab in ItemPrefab.Prefabs)
        {
            if (prefab == null || prefab.Identifier.IsEmpty) { continue; }
            if (!prefab.Tags.Contains(Tags.Crate) ||
                !prefab.Tags.Contains(Tags.AllowCleanup) ||
                prefab.Tags.Contains(Tags.CargoMissionItem))
            {
                continue;
            }
            if (!prefab.AllowDeconstruct) { continue; }
            if (prefab.DeconstructItems.Any() &&
                prefab.DeconstructItems.All(d => d.RequiredOtherItem.Length > 0))
            {
                continue;
            }
            list.Add(prefab);
        }

        list.Sort((a, b) => string.Compare(a.Name.Value, b.Name.Value, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.autodeconstruct"));

        _emptyAmmoBoxesSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            EmptyAmmoBoxesSettingId,
            AutoDeconstructConfig.DefaultDeconstructEmptyAmmoBoxes,
            "improvedbots.autodeconstruct.settings.emptyammoboxes",
            "improvedbots.autodeconstruct.settings.emptyammoboxes.tooltip");

        _excludedAmmoBoxesSetting = SettingsRegistration.RegisterExcludedItems(
            _settingsService,
            ExcludedAmmoBoxesSettingId,
            "improvedbots.autodeconstruct.settings.excludedammoboxes",
            "improvedbots.autodeconstruct.settings.excludedammoboxes.tooltip",
            GetEligibleAmmoBoxPrefabs,
            "improvedbots.autodeconstruct.ammoboxes.title",
            "improvedbots.autodeconstruct.ammoboxes.hint",
            "improvedbots.autodeconstruct.ammoboxes.grouplabel");

        _deliveryCratesSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            DeliveryCratesSettingId,
            AutoDeconstructConfig.DefaultDeconstructDeliveryCrates,
            "improvedbots.autodeconstruct.settings.deliverycrates",
            "improvedbots.autodeconstruct.settings.deliverycrates.tooltip");

        _excludedCratesSetting = SettingsRegistration.RegisterExcludedItems(
            _settingsService,
            ExcludedCratesSettingId,
            "improvedbots.autodeconstruct.settings.excludedcrates",
            "improvedbots.autodeconstruct.settings.excludedcrates.tooltip",
            GetEligibleCratePrefabs,
            "improvedbots.autodeconstruct.crates.title",
            "improvedbots.autodeconstruct.crates.hint",
            "improvedbots.autodeconstruct.crates.grouplabel");
    }

    public static void SetDeconstructEmptyAmmoBoxesForTesting(bool? enabled)
    {
        _testOverrideEmptyAmmoBoxes = enabled;
    }

    public static void SetDeconstructDeliveryCratesForTesting(bool? enabled)
    {
        _testOverrideDeliveryCrates = enabled;
    }

    public static void SetExcludedAmmoBoxesForTesting(IEnumerable<string>? excludedIds)
    {
        _hasTestOverrideExcludedAmmoBoxes = true;
        if (excludedIds == null)
        {
            _testOverrideExcludedAmmoBoxes = null;
            return;
        }

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in excludedIds)
        {
            string id = ItemExclusionList.NormalizeId(raw);
            if (id.Length > 0)
            {
                set.Add(id);
            }
        }
        _testOverrideExcludedAmmoBoxes = set;
    }

    public static void ClearExcludedAmmoBoxesOverrideForTesting()
    {
        _hasTestOverrideExcludedAmmoBoxes = false;
        _testOverrideExcludedAmmoBoxes = null;
    }

    public static void SetExcludedCratesForTesting(IEnumerable<string>? excludedIds)
    {
        _hasTestOverrideExcludedCrates = true;
        if (excludedIds == null)
        {
            _testOverrideExcludedCrates = null;
            return;
        }

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in excludedIds)
        {
            string id = ItemExclusionList.NormalizeId(raw);
            if (id.Length > 0)
            {
                set.Add(id);
            }
        }
        _testOverrideExcludedCrates = set;
    }

    public static void ClearExcludedCratesOverrideForTesting()
    {
        _hasTestOverrideExcludedCrates = false;
        _testOverrideExcludedCrates = null;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideEmptyAmmoBoxes = null;
        _testOverrideDeliveryCrates = null;
        _hasTestOverrideExcludedAmmoBoxes = false;
        _testOverrideExcludedAmmoBoxes = null;
        _hasTestOverrideExcludedCrates = false;
        _testOverrideExcludedCrates = null;
        _emptyAmmoBoxesSetting = null;
        _excludedAmmoBoxesSetting = null;
        _deliveryCratesSetting = null;
        _excludedCratesSetting = null;
        _settingsService = null;
    }
}
