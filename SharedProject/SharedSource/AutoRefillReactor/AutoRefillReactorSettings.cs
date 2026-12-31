using Barotrauma;
using Barotrauma.Plugins;
using ImprovedBots.Core.AutoRefillReactor;
using ImprovedBots.Settings;

namespace ImprovedBots.AutoRefillReactor;

/// <summary>
/// Registers and exposes settings for automatically refilling powered-on reactors
/// via unassigned bots in Barotrauma's native Mod Settings menu.
/// </summary>
public static class AutoRefillReactorSettings
{
    public static readonly Identifier HeaderSettingId = "improvedbots.header.reactor".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.autorefillreactor.enabled".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
    private static bool? _testOverrideEnabled;
    private static bool _initialized;

    public static bool Enabled =>
        _testOverrideEnabled ?? _enabledSetting?.Value ?? AutoRefillReactorConfig.DefaultEnabled;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.reactor"));

        var existing = _settingsService.RetrieveSetting<BooleanSetting>(EnabledSettingId);
        if (existing != null)
        {
            _enabledSetting = existing;
        }
        else
        {
            _enabledSetting = new BooleanSetting(
                EnabledSettingId,
                AutoRefillReactorConfig.DefaultEnabled,
                TextManager.Get("improvedbots.autorefillreactor.settings.enabled"))
            {
                ShowInUI = true,
                ToolTip = TextManager.Get("improvedbots.autorefillreactor.settings.enabled.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_enabledSetting);
        }
    }

    public static void SetEnabledForTesting(bool? enabled)
    {
        _testOverrideEnabled = enabled;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideEnabled = null;
        _enabledSetting = null;
        _settingsService = null;
    }
}
