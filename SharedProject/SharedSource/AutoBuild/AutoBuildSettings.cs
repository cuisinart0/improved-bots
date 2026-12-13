using System;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Auto-build Mod Settings (Auto-Build Best Bot Ineligibility Grace Period).
/// </summary>
public static class AutoBuildSettings
{
    public static readonly Identifier HeaderSettingId = "improvedbots.header.autobuild".ToIdentifier();
    public static readonly Identifier BestBotGraceSettingId = "improvedbots.autobuild.bestbotgrace".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static FloatSetting? _graceSetting;
    private static float? _testOverrideGraceSeconds;
    private static bool _initialized;

    public static float BestBotIneligibilityGraceSeconds =>
        AutoBuildRuntimeDefaults.ClampGraceSeconds(
            _testOverrideGraceSeconds ??
            _graceSetting?.Value ??
            AutoBuildRuntimeDefaults.DefaultBestBotIneligibilityGraceSeconds);

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = PluginServiceProvider.GetService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.autobuild"));

        var existing = _settingsService.RetrieveSetting<FloatSetting>(BestBotGraceSettingId);
        if (existing != null)
        {
            _graceSetting = existing;
        }
        else
        {
            _graceSetting = new FloatSetting(
                BestBotGraceSettingId,
                AutoBuildRuntimeDefaults.DefaultBestBotIneligibilityGraceSeconds,
                TextManager.Get("improvedbots.autobuild.settings.bestbotgrace"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autobuild.settings.bestbotgrace.tooltip"),
                Range = new Vector2(
                    AutoBuildRuntimeDefaults.MinBestBotIneligibilityGraceSeconds,
                    AutoBuildRuntimeDefaults.MaxBestBotIneligibilityGraceSeconds),
                StepValue = AutoBuildRuntimeDefaults.BestBotIneligibilityGraceStepSeconds,
                UseSlider = true,
                LabelFunc = static x => $"{MathF.Round(x)} s",
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_graceSetting);
        }
    }

    public static void SetBestBotIneligibilityGraceSecondsForTesting(float? seconds)
    {
        _testOverrideGraceSeconds = seconds.HasValue
            ? AutoBuildRuntimeDefaults.ClampGraceSeconds(seconds.Value)
            : null;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideGraceSeconds = null;
        _graceSetting = null;
        _settingsService = null;
    }
}
