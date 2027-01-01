using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
#if CLIENT
using Microsoft.Xna.Framework.Input;
#endif

namespace ImprovedBots.Loadout;

/// <summary>
/// Mod Settings master toggle for Loadouts / Gear up.
/// Changes take effect at the start of the next round.
/// </summary>
public static class LoadoutSettings
{
    public const bool DefaultEnabled = true;
#if CLIENT
    public const Keys DefaultMenuHotkey = Keys.F8;
#endif

    public static readonly Identifier HeaderSettingId = "improvedbots.header.loadout".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.loadout.enabled".ToIdentifier();
#if CLIENT
    public static readonly Identifier MenuHotkeySettingId = "improvedbots.loadout.hotkey".ToIdentifier();
#endif

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
#if CLIENT
    private static KeyBindSetting? _menuHotkeySetting;
#endif
    private static readonly RoundLatchedFeatureToggle Toggle = new(DefaultEnabled);
    private static bool _initialized;

    public static bool Enabled => Toggle.Enabled;

    public static bool PendingEnabled => Toggle.Pending;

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
            TextManager.Get("improvedbots.settings.header.loadout"));

        _enabledSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            EnabledSettingId,
            DefaultEnabled,
            "improvedbots.loadout.settings.enabled",
            "improvedbots.loadout.settings.enabled.tooltip");

#if CLIENT
        _menuHotkeySetting = SettingsRegistration.RegisterKeyBind(
            _settingsService,
            MenuHotkeySettingId,
            DefaultMenuHotkey,
            "improvedbots.loadout.settings.hotkey",
            "improvedbots.loadout.settings.hotkey.tooltip");
#endif

        Toggle.Attach(() => _enabledSetting?.Value ?? DefaultEnabled);
    }

    public static void SetEnabledForTesting(bool? enabled) =>
        Toggle.SetOverrideForTesting(enabled);

    public static void Dispose()
    {
        Toggle.Dispose();
#if CLIENT
        _menuHotkeySetting?.StopListening();
#endif
        _initialized = false;
        _enabledSetting = null;
#if CLIENT
        _menuHotkeySetting = null;
#endif
        _settingsService = null;
    }
}