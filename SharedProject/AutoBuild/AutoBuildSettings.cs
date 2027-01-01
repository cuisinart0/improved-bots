using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
#if CLIENT
using Microsoft.Xna.Framework.Input;
#endif
using System.Globalization;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Auto-build Mod Settings: master toggle (takes effect next round) and Best Bot Ineligibility Grace Period.
/// Master toggle changes take effect at the start of the next round and sit above the in-window
/// <c>AutoBuildConfig.Enabled</c> pause toggle.
/// </summary>
public static class AutoBuildSettings
{
    public const bool DefaultEnabled = true;
#if CLIENT
    public const Keys DefaultMenuHotkey = Keys.F7;
#endif

    public static readonly Identifier HeaderSettingId = "improvedbots.header.autobuild".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.autobuild.enabled".ToIdentifier();
    public static readonly Identifier BestBotGraceSettingId = "improvedbots.autobuild.bestbotgrace".ToIdentifier();
#if CLIENT
    public static readonly Identifier MenuHotkeySettingId = "improvedbots.autobuild.hotkey".ToIdentifier();
#endif

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
    private static FloatSetting? _graceSetting;
#if CLIENT
    private static KeyBindSetting? _menuHotkeySetting;
#endif
    private static float? _testOverrideGraceSeconds;
    private static readonly RoundLatchedFeatureToggle Toggle = new(DefaultEnabled);
    private static bool _initialized;

    public static bool Enabled => Toggle.Enabled;

    public static bool PendingEnabled => Toggle.Pending;

    /// <summary>
    /// Live Mod Settings checkbox state (including unapplied edits) used to grey out child controls.
    /// </summary>
    public static bool IsMasterUiEnabled => _enabledSetting?.PendingValue ?? DefaultEnabled;

    public static float BestBotIneligibilityGraceSeconds =>
        AutoBuildRuntimeDefaults.ClampGraceSeconds(
            _testOverrideGraceSeconds ??
            _graceSetting?.Value ??
            AutoBuildRuntimeDefaults.DefaultBestBotIneligibilityGraceSeconds);

#if CLIENT
    public static Keys MenuHotkey => _menuHotkeySetting?.Key ?? DefaultMenuHotkey;
#endif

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

        _enabledSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            EnabledSettingId,
            DefaultEnabled,
            "improvedbots.autobuild.settings.enabled",
            "improvedbots.autobuild.settings.enabled.tooltip");

        _graceSetting = SettingsRegistration.RegisterFloat(
            _settingsService,
            BestBotGraceSettingId,
            AutoBuildRuntimeDefaults.DefaultBestBotIneligibilityGraceSeconds,
            "improvedbots.autobuild.settings.bestbotgrace",
            "improvedbots.autobuild.settings.bestbotgrace.tooltip",
            AutoBuildRuntimeDefaults.MinBestBotIneligibilityGraceSeconds,
            AutoBuildRuntimeDefaults.MaxBestBotIneligibilityGraceSeconds,
            AutoBuildRuntimeDefaults.BestBotIneligibilityGraceStepSeconds,
            static x => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(x, MidpointRounding.ToEven)} s"),
            uiEnabledGate: static () => IsMasterUiEnabled);

#if CLIENT
        _menuHotkeySetting = SettingsRegistration.RegisterKeyBind(
            _settingsService,
            MenuHotkeySettingId,
            DefaultMenuHotkey,
            "improvedbots.autobuild.settings.hotkey",
            "improvedbots.autobuild.settings.hotkey.tooltip");
#endif

        Toggle.Attach(() => _enabledSetting?.Value ?? DefaultEnabled);
    }

    public static void SetEnabledForTesting(bool? enabled) =>
        Toggle.SetOverrideForTesting(enabled);

    public static void SetBestBotIneligibilityGraceSecondsForTesting(float? seconds)
    {
        _testOverrideGraceSeconds = seconds.HasValue
            ? AutoBuildRuntimeDefaults.ClampGraceSeconds(seconds.Value)
            : null;
    }

    public static void Dispose()
    {
        Toggle.Dispose();
#if CLIENT
        _menuHotkeySetting?.StopListening();
#endif
        _initialized = false;
        _testOverrideGraceSeconds = null;
        _enabledSetting = null;
        _graceSetting = null;
#if CLIENT
        _menuHotkeySetting = null;
#endif
        _settingsService = null;
    }
}