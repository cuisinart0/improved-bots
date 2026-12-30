using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Core.AutoDeconstruct;
using ImprovedBots.Core.Common;
using ImprovedBots.Settings;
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
            if (!prefab.Tags.Contains(AutoDeconstructCoordinator.AmmoBoxTag)) { continue; }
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

        var existingAmmo = _settingsService.RetrieveSetting<BooleanSetting>(EmptyAmmoBoxesSettingId);
        if (existingAmmo != null)
        {
            _emptyAmmoBoxesSetting = existingAmmo;
        }
        else
        {
            _emptyAmmoBoxesSetting = new BooleanSetting(
                EmptyAmmoBoxesSettingId,
                AutoDeconstructConfig.DefaultDeconstructEmptyAmmoBoxes,
                TextManager.Get("improvedbots.autodeconstruct.settings.emptyammoboxes"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autodeconstruct.settings.emptyammoboxes.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_emptyAmmoBoxesSetting);
        }

        var existingExcludedAmmo = _settingsService.RetrieveSetting<ExcludedItemsSetting>(ExcludedAmmoBoxesSettingId);
        if (existingExcludedAmmo != null)
        {
            _excludedAmmoBoxesSetting = existingExcludedAmmo;
        }
        else
        {
            _excludedAmmoBoxesSetting = new ExcludedItemsSetting(
                ExcludedAmmoBoxesSettingId,
                TextManager.Get("improvedbots.autodeconstruct.settings.excludedammoboxes"),
                GetEligibleAmmoBoxPrefabs,
                TextManager.Get("improvedbots.autodeconstruct.ammoboxes.title"),
                TextManager.Get("improvedbots.autodeconstruct.ammoboxes.hint"),
                TextManager.Get("improvedbots.autodeconstruct.ammoboxes.grouplabel"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autodeconstruct.settings.excludedammoboxes.tooltip")
            };

            _settingsService.RegisterSetting(_excludedAmmoBoxesSetting);
        }

        var existingCrates = _settingsService.RetrieveSetting<BooleanSetting>(DeliveryCratesSettingId);
        if (existingCrates != null)
        {
            _deliveryCratesSetting = existingCrates;
        }
        else
        {
            _deliveryCratesSetting = new BooleanSetting(
                DeliveryCratesSettingId,
                AutoDeconstructConfig.DefaultDeconstructDeliveryCrates,
                TextManager.Get("improvedbots.autodeconstruct.settings.deliverycrates"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autodeconstruct.settings.deliverycrates.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_deliveryCratesSetting);
        }

        var existingExcludedCrates = _settingsService.RetrieveSetting<ExcludedItemsSetting>(ExcludedCratesSettingId);
        if (existingExcludedCrates != null)
        {
            _excludedCratesSetting = existingExcludedCrates;
        }
        else
        {
            _excludedCratesSetting = new ExcludedItemsSetting(
                ExcludedCratesSettingId,
                TextManager.Get("improvedbots.autodeconstruct.settings.excludedcrates"),
                GetEligibleCratePrefabs,
                TextManager.Get("improvedbots.autodeconstruct.crates.title"),
                TextManager.Get("improvedbots.autodeconstruct.crates.hint"),
                TextManager.Get("improvedbots.autodeconstruct.crates.grouplabel"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autodeconstruct.settings.excludedcrates.tooltip")
            };

            _settingsService.RegisterSetting(_excludedCratesSetting);
        }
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
