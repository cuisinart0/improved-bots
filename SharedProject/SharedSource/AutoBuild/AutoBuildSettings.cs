using System;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Core.Settings;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Auto-build Mod Settings: master toggle (takes effect next round) and Best Bot Ineligibility Grace Period.
/// Master toggle changes take effect at the start of the next round and sit above the in-window
/// <c>AutoBuildConfig.Enabled</c> pause toggle.
/// </summary>
public static class AutoBuildSettings
{
    public const bool DefaultEnabled = true;
    public const Keys DefaultMenuHotkey = Keys.F7;

    public static readonly Identifier HeaderSettingId = "improvedbots.header.autobuild".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.autobuild.enabled".ToIdentifier();
    public static readonly Identifier BestBotGraceSettingId = "improvedbots.autobuild.bestbotgrace".ToIdentifier();
    public static readonly Identifier MenuHotkeySettingId = "improvedbots.autobuild.hotkey".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
    private static FloatSetting? _graceSetting;
    private static KeyBindSetting? _menuHotkeySetting;
    private static float? _testOverrideGraceSeconds;
    private static FeatureEnableLatch? _enabledLatch;
    private static bool _hooksRegistered;
    private static bool _initialized;

    public static bool Enabled => _enabledLatch?.Enabled ?? DefaultEnabled;

    public static bool PendingEnabled => _enabledLatch?.Pending ?? DefaultEnabled;

    public static float BestBotIneligibilityGraceSeconds =>
        AutoBuildRuntimeDefaults.ClampGraceSeconds(
            _testOverrideGraceSeconds ??
            _graceSetting?.Value ??
            AutoBuildRuntimeDefaults.DefaultBestBotIneligibilityGraceSeconds);

    public static Keys MenuHotkey => _menuHotkeySetting?.Key ?? DefaultMenuHotkey;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.autobuild"));

        var existingEnabled = _settingsService.RetrieveSetting<BooleanSetting>(EnabledSettingId);
        if (existingEnabled != null)
        {
            _enabledSetting = existingEnabled;
        }
        else
        {
            _enabledSetting = new BooleanSetting(
                EnabledSettingId,
                DefaultEnabled,
                TextManager.Get("improvedbots.autobuild.settings.enabled"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autobuild.settings.enabled.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_enabledSetting);
        }

        var existingGrace = _settingsService.RetrieveSetting<FloatSetting>(BestBotGraceSettingId);
        if (existingGrace != null)
        {
            _graceSetting = existingGrace;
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

        var existingHotkey = _settingsService.RetrieveSetting<KeyBindSetting>(MenuHotkeySettingId);
        if (existingHotkey != null)
        {
            _menuHotkeySetting = existingHotkey;
        }
        else
        {
            _menuHotkeySetting = new KeyBindSetting(
                MenuHotkeySettingId,
                DefaultMenuHotkey,
                TextManager.Get("improvedbots.autobuild.settings.hotkey"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autobuild.settings.hotkey.tooltip")
            };

            _settingsService.RegisterSetting(_menuHotkeySetting);
        }

        _enabledLatch = new FeatureEnableLatch(() => _enabledSetting?.Value ?? DefaultEnabled);
        RegisterRoundHooks();

        if (GameMain.GameSession?.IsRunning == true)
        {
            _enabledLatch.LatchForRound();
        }
    }

    public static void SetEnabledForTesting(bool? enabled) =>
        _enabledLatch?.SetOverrideForTesting(enabled);

    public static void SetBestBotIneligibilityGraceSecondsForTesting(float? seconds)
    {
        _testOverrideGraceSeconds = seconds.HasValue
            ? AutoBuildRuntimeDefaults.ClampGraceSeconds(seconds.Value)
            : null;
    }

    public static void Dispose()
    {
        DeregisterRoundHooks();
#if CLIENT
        _menuHotkeySetting?.StopListening();
#endif
        _enabledLatch?.Reset();
        _enabledLatch = null;
        _initialized = false;
        _testOverrideGraceSeconds = null;
        _enabledSetting = null;
        _graceSetting = null;
        _menuHotkeySetting = null;
        _settingsService = null;
    }

    private static void RegisterRoundHooks()
    {
        if (_hooksRegistered) { return; }
        _hooksRegistered = true;
        Plugin.HookService.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    private static void DeregisterRoundHooks()
    {
        if (!_hooksRegistered) { return; }
        _hooksRegistered = false;
        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }
    }

    private static void OnRoundStarted(GameSession _) => _enabledLatch?.LatchForRound();

    private static void OnRoundEnded(GameSession _) => _enabledLatch?.ClearRoundLatch();
}
