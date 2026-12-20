using System;
using ImprovedBots.Core.Loot;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Loot;

/// <summary>
/// Registers and exposes the configurable Loot radius slider via Barotrauma's native Mod Settings menu.
/// </summary>
public static class LootSettings
{
    public static readonly Identifier HeaderSettingId = "improvedbots.header.loot".ToIdentifier();
    public static readonly Identifier RangeSettingId = "improvedbots.loot.range".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static FloatSetting? _rangeSetting;
    private static float? _testOverrideMeters;
    private static bool _initialized;

    public static float RangeMeters =>
        LootConfig.ClampRangeMeters(_testOverrideMeters ?? _rangeSetting?.Value ?? LootConfig.DefaultRangeMeters);

    public static float RangeDisplayUnits =>
        LootConfig.MetersToDisplayUnits(RangeMeters);

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.loot"));

        var existing = _settingsService.RetrieveSetting<FloatSetting>(RangeSettingId);
        if (existing != null)
        {
            _rangeSetting = existing;
        }
        else
        {
            _rangeSetting = new FloatSetting(
                RangeSettingId,
                LootConfig.DefaultRangeMeters,
                TextManager.Get("improvedbots.loot.settings.range"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.loot.settings.range.tooltip"),
                Range = new Vector2(LootConfig.MinRangeMeters, LootConfig.MaxRangeMeters),
                StepValue = LootConfig.RangeStepMeters,
                UseSlider = true,
                LabelFunc = static x => $"{MathF.Round(x)} m",
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_rangeSetting);
        }
    }

    public static void SetRangeMetersForTesting(float? meters)
    {
        _testOverrideMeters = meters.HasValue ? LootConfig.ClampRangeMeters(meters.Value) : null;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideMeters = null;
        _rangeSetting = null;
        _settingsService = null;
    }
}
