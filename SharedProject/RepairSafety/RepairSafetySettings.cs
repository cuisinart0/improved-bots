using ImprovedBots.Core.RepairSafety;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using System.Globalization;

namespace ImprovedBots.RepairSafety;

/// <summary>
/// Mod settings controlling bot repair self-preservation: prevents bots from attempting
/// repairs that could knock them unconscious or kill them on failure, automatically adapting
/// to campaign RepairFailMultiplier, item OnFailure effects, and armor/talent resistances.
/// </summary>
public static class RepairSafetySettings
{
    public static readonly Identifier HeaderSettingId = "improvedbots.header.repairsafety".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.repairsafety.enabled".ToIdentifier();
    public static readonly Identifier MinHpMarginSettingId = "improvedbots.repairsafety.minhpmargin".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
    private static FloatSetting? _minHpMarginSetting;
    private static bool? _testOverrideEnabled;
    private static float? _testOverrideMinHpMargin;
    private static bool _initialized;

    public static bool Enabled => _testOverrideEnabled ?? _enabledSetting?.Value ?? RepairSafetyConfig.DefaultEnabled;

    /// <summary>
    /// Live Mod Settings checkbox state (including unapplied edits) used to grey out child controls.
    /// </summary>
    public static bool IsMasterUiEnabled =>
        _testOverrideEnabled ?? _enabledSetting?.PendingValue ?? RepairSafetyConfig.DefaultEnabled;

    public static float MinPostFailureHealthPercent =>
        RepairSafetyConfig.ClampMinPostFailureHealthPercent(
            _testOverrideMinHpMargin ?? _minHpMarginSetting?.Value ?? RepairSafetyConfig.DefaultMinPostFailureHealthPercent);

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.repairsafety"));

        _enabledSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            EnabledSettingId,
            RepairSafetyConfig.DefaultEnabled,
            "improvedbots.repairsafety.settings.enabled",
            "improvedbots.repairsafety.settings.enabled.tooltip");

        _minHpMarginSetting = SettingsRegistration.RegisterFloat(
            _settingsService,
            MinHpMarginSettingId,
            RepairSafetyConfig.DefaultMinPostFailureHealthPercent,
            "improvedbots.repairsafety.settings.minhpmargin",
            "improvedbots.repairsafety.settings.minhpmargin.tooltip",
            RepairSafetyConfig.MinPostFailureHealthPercentSlider,
            RepairSafetyConfig.MaxPostFailureHealthPercentSlider,
            RepairSafetyConfig.PostFailureHealthPercentStep,
            static x => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(x, MidpointRounding.ToEven)}%"),
            uiEnabledGate: static () => IsMasterUiEnabled);
    }

    public static void SetEnabledForTesting(bool? enabled)
    {
        _testOverrideEnabled = enabled;
    }

    public static void SetMinHpMarginForTesting(float? percent)
    {
        _testOverrideMinHpMargin = percent.HasValue
            ? RepairSafetyConfig.ClampMinPostFailureHealthPercent(percent.Value)
            : null;
    }

    public static void Dispose()
    {
        _initialized = false;
        _testOverrideEnabled = null;
        _testOverrideMinHpMargin = null;
        _enabledSetting = null;
        _minHpMarginSetting = null;
        _settingsService = null;
    }
}