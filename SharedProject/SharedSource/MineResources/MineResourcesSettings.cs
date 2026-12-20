using System;
using ImprovedBots.Core.MineResources;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace ImprovedBots.MineResources;

/// <summary>
/// Registers and exposes Mine Resources settings via Barotrauma's native Mod Settings menu.
/// </summary>
public static class MineResourcesSettings
{
    public static readonly Identifier HeaderSettingId = "improvedbots.header.mineresources".ToIdentifier();
    public static readonly Identifier RangeSettingId = "improvedbots.mineresources.range".ToIdentifier();
    public static readonly Identifier UseScooterSettingId = "improvedbots.mineresources.usescooter".ToIdentifier();
    public static readonly Identifier IncludePlantsSettingId = "improvedbots.mineresources.includeplants".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static FloatSetting? _rangeSetting;
    private static BooleanSetting? _useScooterSetting;
    private static BooleanSetting? _includePlantsSetting;
    private static float? _testOverrideMeters;
    private static bool? _testOverrideUseScooter;
    private static bool? _testOverrideIncludePlants;
    private static bool _initialized;

    public static float RangeMeters =>
        MineResourcesConfig.ClampRangeMeters(_testOverrideMeters ?? _rangeSetting?.Value ?? MineResourcesConfig.DefaultRangeMeters);

    public static float RangeDisplayUnits =>
        MineResourcesConfig.MetersToDisplayUnits(RangeMeters);

    public static bool UseDivingScooter =>
        _testOverrideUseScooter ?? _useScooterSetting?.Value ?? MineResourcesConfig.DefaultUseDivingScooter;

    public static bool IncludePlants =>
        _testOverrideIncludePlants ?? _includePlantsSetting?.Value ?? MineResourcesConfig.DefaultIncludePlants;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.mineresources"));

        var existingRange = _settingsService.RetrieveSetting<FloatSetting>(RangeSettingId);
        if (existingRange != null)
        {
            _rangeSetting = existingRange;
        }
        else
        {
            _rangeSetting = new FloatSetting(
                RangeSettingId,
                MineResourcesConfig.DefaultRangeMeters,
                TextManager.Get("improvedbots.mineresources.settings.range"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.mineresources.settings.range.tooltip"),
                Range = new Vector2(MineResourcesConfig.MinRangeMeters, MineResourcesConfig.MaxRangeMeters),
                StepValue = MineResourcesConfig.RangeStepMeters,
                UseSlider = true,
                LabelFunc = static x => $"{MathF.Round(x)} m",
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_rangeSetting);
        }

        var existingUseScooter = _settingsService.RetrieveSetting<BooleanSetting>(UseScooterSettingId);
        if (existingUseScooter != null)
        {
            _useScooterSetting = existingUseScooter;
        }
        else
        {
            _useScooterSetting = new BooleanSetting(
                UseScooterSettingId,
                MineResourcesConfig.DefaultUseDivingScooter,
                TextManager.Get("improvedbots.mineresources.settings.usescooter"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.mineresources.settings.usescooter.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_useScooterSetting);
        }

        var existingIncludePlants = _settingsService.RetrieveSetting<BooleanSetting>(IncludePlantsSettingId);
        if (existingIncludePlants != null)
        {
            _includePlantsSetting = existingIncludePlants;
        }
        else
        {
            _includePlantsSetting = new BooleanSetting(
                IncludePlantsSettingId,
                MineResourcesConfig.DefaultIncludePlants,
                TextManager.Get("improvedbots.mineresources.settings.includeplants"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.mineresources.settings.includeplants.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_includePlantsSetting);
        }
    }

    public static void SetRangeMetersForTesting(float? meters)
    {
        _testOverrideMeters = meters.HasValue ? MineResourcesConfig.ClampRangeMeters(meters.Value) : null;
    }

    public static void SetUseScooterForTesting(bool? enabled)
    {
        _testOverrideUseScooter = enabled;
    }

    public static void SetIncludePlantsForTesting(bool? enabled)
    {
        _testOverrideIncludePlants = enabled;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideMeters = null;
        _testOverrideUseScooter = null;
        _testOverrideIncludePlants = null;
        _rangeSetting = null;
        _useScooterSetting = null;
        _includePlantsSetting = null;
        _settingsService = null;
    }
}
