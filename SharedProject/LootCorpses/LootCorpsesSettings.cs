using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Loot;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using System.Globalization;

namespace ImprovedBots.LootCorpses;

/// <summary>
/// Registers and exposes the configurable corpse loot radius via Barotrauma's native Mod Settings menu.
/// Master enablement is shared with Loot via <see cref="LootSettings.Enabled"/>.
/// </summary>
public static class LootCorpsesSettings
{
    /// <summary>Shared with Loot — master gate (takes effect next round).</summary>
    public static bool Enabled => LootSettings.Enabled;

    public static readonly Identifier HeaderSettingId = "improvedbots.header.lootcorpses".ToIdentifier();
    public static readonly Identifier RangeSettingId = "improvedbots.lootcorpses.range".ToIdentifier();
    public static readonly Identifier UseScooterSettingId = "improvedbots.lootcorpses.usescooter".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static FloatSetting? _rangeSetting;
    private static BooleanSetting? _useScooterSetting;
    private static float? _testOverrideMeters;
    private static bool? _testOverrideUseScooter;
    private static bool _initialized;

    public static float RangeMeters =>
        LootCorpsesConfig.ClampRangeMeters(_testOverrideMeters ?? _rangeSetting?.Value ?? LootCorpsesConfig.DefaultRangeMeters);

    public static float RangeDisplayUnits =>
        LootCorpsesConfig.MetersToDisplayUnits(RangeMeters);

    public static bool UseDivingScooter =>
        _testOverrideUseScooter ?? _useScooterSetting?.Value ?? LootCorpsesConfig.DefaultUseDivingScooter;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.lootcorpses"));

        _rangeSetting = SettingsRegistration.RegisterFloat(
            _settingsService,
            RangeSettingId,
            LootCorpsesConfig.DefaultRangeMeters,
            "improvedbots.lootcorpses.settings.range",
            "improvedbots.lootcorpses.settings.range.tooltip",
            LootCorpsesConfig.MinRangeMeters,
            LootCorpsesConfig.MaxRangeMeters,
            LootCorpsesConfig.RangeStepMeters,
            static x => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(x, MidpointRounding.ToEven)} m"),
            uiEnabledGate: static () => LootSettings.IsMasterUiEnabled);

        _useScooterSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            UseScooterSettingId,
            LootCorpsesConfig.DefaultUseDivingScooter,
            "improvedbots.lootcorpses.settings.usescooter",
            "improvedbots.lootcorpses.settings.usescooter.tooltip",
            uiEnabledGate: static () => LootSettings.IsMasterUiEnabled);
    }

    public static void SetRangeMetersForTesting(float? meters)
    {
        _testOverrideMeters = meters.HasValue ? LootCorpsesConfig.ClampRangeMeters(meters.Value) : null;
    }

    public static void SetUseScooterForTesting(bool? enabled)
    {
        _testOverrideUseScooter = enabled;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideMeters = null;
        _testOverrideUseScooter = null;
        _rangeSetting = null;
        _useScooterSetting = null;
        _settingsService = null;
    }
}