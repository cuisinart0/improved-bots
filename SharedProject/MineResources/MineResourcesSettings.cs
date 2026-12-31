using ImprovedBots.Core.MineResources;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using System.Globalization;

namespace ImprovedBots.MineResources;

/// <summary>
/// Registers and exposes Mine Resources settings via Barotrauma's native Mod Settings menu.
/// Master-toggle changes take effect at the start of the next round.
/// </summary>
public static class MineResourcesSettings
{
    public const bool DefaultEnabled = true;
    public const bool DefaultShowPlantsOnSonar = true;
    public const bool DefaultShowOreMineralsOnSonar = true;

    public static readonly Identifier HeaderSettingId = "improvedbots.header.mineresources".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.mineresources.enabled".ToIdentifier();
    public static readonly Identifier RangeSettingId = "improvedbots.mineresources.range".ToIdentifier();
    public static readonly Identifier UseScooterSettingId = "improvedbots.mineresources.usescooter".ToIdentifier();
    public static readonly Identifier IncludePlantsSettingId = "improvedbots.mineresources.includeplants".ToIdentifier();
    public static readonly Identifier ShowPlantsOnSonarSettingId = "improvedbots.mineresources.showplantsonsonar".ToIdentifier();
    public static readonly Identifier ShowOreMineralsOnSonarSettingId = "improvedbots.mineresources.showoremineralsonsonar".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
    private static FloatSetting? _rangeSetting;
    private static BooleanSetting? _useScooterSetting;
    private static BooleanSetting? _includePlantsSetting;
    private static BooleanSetting? _showPlantsOnSonarSetting;
    private static BooleanSetting? _showOreMineralsOnSonarSetting;
    private static readonly RoundLatchedFeatureToggle Toggle = new(DefaultEnabled);
    private static float? _testOverrideMeters;
    private static bool? _testOverrideUseScooter;
    private static bool? _testOverrideIncludePlants;
    private static bool? _testOverrideShowPlantsOnSonar;
    private static bool? _testOverrideShowOreMineralsOnSonar;
    private static bool _initialized;

    public static bool Enabled => Toggle.Enabled;

    public static bool PendingEnabled => Toggle.Pending;

    /// <summary>
    /// Live Mod Settings checkbox state (including unapplied edits) used to grey out child controls.
    /// </summary>
    public static bool IsMasterUiEnabled => _enabledSetting?.PendingValue ?? DefaultEnabled;

    public static float RangeMeters =>
        MineResourcesConfig.ClampRangeMeters(_testOverrideMeters ?? _rangeSetting?.Value ?? MineResourcesConfig.DefaultRangeMeters);

    public static float RangeDisplayUnits =>
        MineResourcesConfig.MetersToDisplayUnits(RangeMeters);

    public static bool UseDivingScooter =>
        _testOverrideUseScooter ?? _useScooterSetting?.Value ?? MineResourcesConfig.DefaultUseDivingScooter;

    public static bool IncludePlants =>
        _testOverrideIncludePlants ?? _includePlantsSetting?.Value ?? MineResourcesConfig.DefaultIncludePlants;

    public static bool ShowPlantsOnSonar =>
        _testOverrideShowPlantsOnSonar ?? _showPlantsOnSonarSetting?.Value ?? DefaultShowPlantsOnSonar;

    public static bool ShowOreMineralsOnSonar =>
        _testOverrideShowOreMineralsOnSonar ?? _showOreMineralsOnSonarSetting?.Value ?? DefaultShowOreMineralsOnSonar;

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

        _enabledSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            EnabledSettingId,
            DefaultEnabled,
            "improvedbots.mineresources.settings.enabled",
            "improvedbots.mineresources.settings.enabled.tooltip");

        Toggle.Attach(() => _enabledSetting?.Value ?? DefaultEnabled);

        _rangeSetting = SettingsRegistration.RegisterFloat(
            _settingsService,
            RangeSettingId,
            MineResourcesConfig.DefaultRangeMeters,
            "improvedbots.mineresources.settings.range",
            "improvedbots.mineresources.settings.range.tooltip",
            MineResourcesConfig.MinRangeMeters,
            MineResourcesConfig.MaxRangeMeters,
            MineResourcesConfig.RangeStepMeters,
            static x => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(x, MidpointRounding.ToEven)} m"),
            uiEnabledGate: static () => IsMasterUiEnabled);

        _useScooterSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            UseScooterSettingId,
            MineResourcesConfig.DefaultUseDivingScooter,
            "improvedbots.mineresources.settings.usescooter",
            "improvedbots.mineresources.settings.usescooter.tooltip",
            uiEnabledGate: static () => IsMasterUiEnabled);

        _includePlantsSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            IncludePlantsSettingId,
            MineResourcesConfig.DefaultIncludePlants,
            "improvedbots.mineresources.settings.includeplants",
            "improvedbots.mineresources.settings.includeplants.tooltip",
            uiEnabledGate: static () => IsMasterUiEnabled);

        _showPlantsOnSonarSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            ShowPlantsOnSonarSettingId,
            DefaultShowPlantsOnSonar,
            "improvedbots.mineresources.settings.showplantsonsonar",
            "improvedbots.mineresources.settings.showplantsonsonar.tooltip",
            syncMode: SettingSyncMode.NoSync);

        _showOreMineralsOnSonarSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            ShowOreMineralsOnSonarSettingId,
            DefaultShowOreMineralsOnSonar,
            "improvedbots.mineresources.settings.showoremineralsonsonar",
            "improvedbots.mineresources.settings.showoremineralsonsonar.tooltip",
            syncMode: SettingSyncMode.NoSync);
    }

    public static void SetEnabledForTesting(bool? enabled) =>
        Toggle.SetOverrideForTesting(enabled);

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

    public static void SetShowPlantsOnSonarForTesting(bool? enabled)
    {
        _testOverrideShowPlantsOnSonar = enabled;
    }

    public static void SetShowOreMineralsOnSonarForTesting(bool? enabled)
    {
        _testOverrideShowOreMineralsOnSonar = enabled;
    }

    public static void Dispose()
    {
        Toggle.Dispose();
        _initialized = false;
        _testOverrideMeters = null;
        _testOverrideUseScooter = null;
        _testOverrideIncludePlants = null;
        _testOverrideShowPlantsOnSonar = null;
        _testOverrideShowOreMineralsOnSonar = null;
        _enabledSetting = null;
        _rangeSetting = null;
        _useScooterSetting = null;
        _includePlantsSetting = null;
        _showPlantsOnSonarSetting = null;
        _showOreMineralsOnSonarSetting = null;
        _settingsService = null;
    }
}