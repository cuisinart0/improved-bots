using System;
using ImprovedBots.Core.DivingScooter;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace ImprovedBots.DivingScooter;

/// <summary>
/// Independent mod settings controlling whether bots are restricted from using underwater scooters
/// near the submarine and at what clearance distance (1-100 m, default 10 m).
/// </summary>
public static class DivingScooterSettings
{
    public const float MinSubClearanceMeters = DivingScooterConfig.DefaultMinSubClearanceMeters;
    public const float MinSubClearanceDisplayUnits = DivingScooterConfig.MinSubClearanceDisplayUnits;
    public static readonly Identifier HeaderSettingId = "improvedbots.header.divingscooter".ToIdentifier();
    public static readonly Identifier RestrictNearSubSettingId = "improvedbots.scooter.restrictnearsub".ToIdentifier();
    public static readonly Identifier MinDistanceSettingId = "improvedbots.scooter.mindistance".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _setting;
    private static FloatSetting? _minDistanceSetting;
    private static bool? _testOverride;
    private static float? _testOverrideMinDistanceMeters;
    private static bool _initialized;

    public static bool RestrictNearSub => _testOverride ?? _setting?.Value ?? DivingScooterConfig.DefaultRestrictNearSub;

    public static float MinClearanceMeters =>
        DivingScooterConfig.ClampClearanceMeters(_testOverrideMinDistanceMeters ?? _minDistanceSetting?.Value ?? DivingScooterConfig.DefaultMinSubClearanceMeters);

    public static float MinClearanceDisplayUnits =>
        DivingScooterConfig.MetersToDisplayUnits(MinClearanceMeters);

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = PluginServiceProvider.GetService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.divingscooter"));

        var existing = _settingsService.RetrieveSetting<BooleanSetting>(RestrictNearSubSettingId);
        if (existing != null)
        {
            _setting = existing;
        }
        else
        {
            _setting = new BooleanSetting(
                RestrictNearSubSettingId,
                DivingScooterConfig.DefaultRestrictNearSub,
                TextManager.Get("improvedbots.scooter.settings.restrictnearsub"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.scooter.settings.restrictnearsub.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_setting);
        }

        var existingDist = _settingsService.RetrieveSetting<FloatSetting>(MinDistanceSettingId);
        if (existingDist != null)
        {
            _minDistanceSetting = existingDist;
        }
        else
        {
            _minDistanceSetting = new FloatSetting(
                MinDistanceSettingId,
                DivingScooterConfig.DefaultMinSubClearanceMeters,
                TextManager.Get("improvedbots.scooter.settings.mindistance"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.scooter.settings.mindistance.tooltip"),
                Range = new Vector2(DivingScooterConfig.MinSubClearanceSliderMeters, DivingScooterConfig.MaxSubClearanceSliderMeters),
                StepValue = DivingScooterConfig.SubClearanceStepMeters,
                UseSlider = true,
                LabelFunc = static x => $"{MathF.Round(x)} m",
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_minDistanceSetting);
        }
    }

    public static void SetRestrictNearSubForTesting(bool? enabled)
    {
        _testOverride = enabled;
    }

    public static void SetMinClearanceMetersForTesting(float? meters)
    {
        _testOverrideMinDistanceMeters = meters.HasValue ? DivingScooterConfig.ClampClearanceMeters(meters.Value) : null;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverride = null;
        _testOverrideMinDistanceMeters = null;
        _setting = null;
        _minDistanceSetting = null;
        _settingsService = null;
    }
}
