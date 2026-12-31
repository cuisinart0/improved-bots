using ImprovedBots.Core.Loot;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using System.Globalization;

namespace ImprovedBots.Loot;

/// <summary>
/// Registers Loot Mod Settings, including the shared master toggle for Loot + Loot Corpses.
/// Master-toggle changes take effect at the start of the next round.
/// </summary>
public static class LootSettings
{
    public const bool DefaultEnabled = true;

    public static readonly Identifier HeaderSettingId = "improvedbots.header.loot".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.loot.enabled".ToIdentifier();
    public static readonly Identifier RangeSettingId = "improvedbots.loot.range".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
    private static FloatSetting? _rangeSetting;
    private static readonly RoundLatchedFeatureToggle Toggle = new(DefaultEnabled);
    private static float? _testOverrideMeters;
    private static bool _initialized;

    /// <summary>
    /// Shared master gate for Loot and Loot Corpses (takes effect next round).
    /// </summary>
    public static bool Enabled => Toggle.Enabled;

    public static bool PendingEnabled => Toggle.Pending;

    /// <summary>
    /// Live Mod Settings checkbox state (including unapplied edits) used to grey out child controls.
    /// </summary>
    public static bool IsMasterUiEnabled => _enabledSetting?.PendingValue ?? DefaultEnabled;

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

        _enabledSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            EnabledSettingId,
            DefaultEnabled,
            "improvedbots.loot.settings.enabled",
            "improvedbots.loot.settings.enabled.tooltip");

        Toggle.Attach(() => _enabledSetting?.Value ?? DefaultEnabled);

        _rangeSetting = SettingsRegistration.RegisterFloat(
            _settingsService,
            RangeSettingId,
            LootConfig.DefaultRangeMeters,
            "improvedbots.loot.settings.range",
            "improvedbots.loot.settings.range.tooltip",
            LootConfig.MinRangeMeters,
            LootConfig.MaxRangeMeters,
            LootConfig.RangeStepMeters,
            static x => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(x, MidpointRounding.ToEven)} m"),
            uiEnabledGate: static () => IsMasterUiEnabled);
    }

    public static void SetEnabledForTesting(bool? enabled) =>
        Toggle.SetOverrideForTesting(enabled);

    public static void SetRangeMetersForTesting(float? meters)
    {
        _testOverrideMeters = meters.HasValue ? LootConfig.ClampRangeMeters(meters.Value) : null;
    }

    public static void Dispose()
    {
        Toggle.Dispose();
        _initialized = false;
        _testOverrideMeters = null;
        _enabledSetting = null;
        _rangeSetting = null;
        _settingsService = null;
    }
}