using ImprovedBots.Core.AutoDeconstruct;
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
    public static readonly Identifier DeliveryCratesSettingId = "improvedbots.autodeconstruct.deliverycrates".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _emptyAmmoBoxesSetting;
    private static BooleanSetting? _deliveryCratesSetting;
    private static bool? _testOverrideEmptyAmmoBoxes;
    private static bool? _testOverrideDeliveryCrates;
    private static bool _initialized;

    public static bool DeconstructEmptyAmmoBoxes =>
        _testOverrideEmptyAmmoBoxes ?? _emptyAmmoBoxesSetting?.Value ?? AutoDeconstructConfig.DefaultDeconstructEmptyAmmoBoxes;

    public static bool DeconstructDeliveryCrates =>
        _testOverrideDeliveryCrates ?? _deliveryCratesSetting?.Value ?? AutoDeconstructConfig.DefaultDeconstructDeliveryCrates;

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
    }

    public static void SetDeconstructEmptyAmmoBoxesForTesting(bool? enabled)
    {
        _testOverrideEmptyAmmoBoxes = enabled;
    }

    public static void SetDeconstructDeliveryCratesForTesting(bool? enabled)
    {
        _testOverrideDeliveryCrates = enabled;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideEmptyAmmoBoxes = null;
        _testOverrideDeliveryCrates = null;
        _emptyAmmoBoxesSetting = null;
        _deliveryCratesSetting = null;
        _settingsService = null;
    }
}
