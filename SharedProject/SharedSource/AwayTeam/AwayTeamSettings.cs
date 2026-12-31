using System;
using ImprovedBots.Core.AwayTeam;
using ImprovedBots.Core.Settings;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace ImprovedBots.AwayTeam;

/// <summary>
/// Registers and exposes the configurable Away Team follow distance via Barotrauma's native Mod Settings menu.
/// </summary>
public static class AwayTeamSettings
{
    public const bool DefaultEnabled = true;

    public static readonly Identifier HeaderSettingId = "improvedbots.header.awayteam".ToIdentifier();
    public static readonly Identifier EnabledSettingId = "improvedbots.awayteam.enabled".ToIdentifier();
    public static readonly Identifier FollowDistanceSettingId = "improvedbots.awayteam.followdistance".ToIdentifier();

    private static ISettingsService? _settingsService;
    private static BooleanSetting? _enabledSetting;
    private static FloatSetting? _followDistanceSetting;
    private static readonly RoundLatchedFeatureToggle Toggle = new(DefaultEnabled);
    private static float? _testOverrideFollowDistanceMeters;
    private static bool _initialized;

    public static bool Enabled => Toggle.Enabled;

    public static bool PendingEnabled => Toggle.Pending;

    /// <summary>
    /// Live Mod Settings checkbox state (including unapplied edits) used to grey out child controls.
    /// </summary>
    public static bool IsMasterUiEnabled => _enabledSetting?.PendingValue ?? DefaultEnabled;

    public static float FollowDistanceMeters =>
        AwayTeamConfig.ClampFollowDistanceMeters(
            _testOverrideFollowDistanceMeters ?? _followDistanceSetting?.Value ?? AwayTeamConfig.DefaultFollowDistanceMeters);

    public static float FollowDistanceDisplayUnits =>
        AwayTeamConfig.FollowDistanceMetersToDisplayUnits(FollowDistanceMeters);

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _settingsService = Plugin.GetPluginService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.awayteam"));

        // Away Team is singleplayer-only; hide controls in multiplayer sessions.
        bool showInUi = !GameMain.IsMultiplayer;

        _enabledSetting = SettingsRegistration.RegisterBool(
            _settingsService,
            EnabledSettingId,
            DefaultEnabled,
            "improvedbots.awayteam.settings.enabled",
            "improvedbots.awayteam.settings.enabled.tooltip",
            showInUi: showInUi);

        Toggle.Attach(() => _enabledSetting?.Value ?? DefaultEnabled);

        _followDistanceSetting = SettingsRegistration.RegisterFloat(
            _settingsService,
            FollowDistanceSettingId,
            AwayTeamConfig.DefaultFollowDistanceMeters,
            "improvedbots.awayteam.settings.followdistance",
            "improvedbots.awayteam.settings.followdistance.tooltip",
            AwayTeamConfig.MinFollowDistanceMeters,
            AwayTeamConfig.MaxFollowDistanceMeters,
            AwayTeamConfig.FollowDistanceStepMeters,
            static x => $"{x:0.#} m",
            showInUi: showInUi,
            uiEnabledGate: static () => IsMasterUiEnabled);
    }

    public static void SetEnabledForTesting(bool? enabled) =>
        Toggle.SetOverrideForTesting(enabled);

    public static void SetFollowDistanceMetersForTesting(float? meters)
    {
        _testOverrideFollowDistanceMeters = meters.HasValue ? AwayTeamConfig.ClampFollowDistanceMeters(meters.Value) : null;
    }

    public static void Dispose()
    {
        Toggle.Dispose();
        _initialized = false;
        _testOverrideFollowDistanceMeters = null;
        _enabledSetting = null;
        _followDistanceSetting = null;
        _settingsService = null;
    }
}
