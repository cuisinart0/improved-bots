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
    private static FeatureEnableLatch? _enabledLatch;
    private static float? _testOverrideFollowDistanceMeters;
    private static bool _hooksRegistered;
    private static bool _initialized;

    public static bool Enabled => _enabledLatch?.Enabled ?? DefaultEnabled;

    public static bool PendingEnabled => _enabledLatch?.Pending ?? DefaultEnabled;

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

        _settingsService = PluginServiceProvider.GetService<ISettingsService>();
        if (_settingsService == null) { return; }

        HeaderSetting.Register(
            _settingsService,
            HeaderSettingId,
            TextManager.Get("improvedbots.settings.header.awayteam"));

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
                TextManager.Get("improvedbots.awayteam.settings.enabled"))
            {
                // Away Team is singleplayer-only; hide the toggle in multiplayer sessions.
                ShowInUI = !GameMain.IsMultiplayer,
                ToolTip = TextManager.Get("improvedbots.awayteam.settings.enabled.tooltip"),
                SyncMode = SettingSyncMode.ServerAuthority,
                IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client)
            };

            _settingsService.RegisterSetting(_enabledSetting);
        }

        _enabledLatch = new FeatureEnableLatch(() => _enabledSetting?.Value ?? DefaultEnabled);
        RegisterRoundHooks();

        if (GameMain.GameSession?.IsRunning == true)
        {
            _enabledLatch.LatchForRound();
        }

        var existingFollowDistance = _settingsService.RetrieveSetting<FloatSetting>(FollowDistanceSettingId);
        if (existingFollowDistance != null)
        {
            _followDistanceSetting = existingFollowDistance;
        }
        else
        {
            _followDistanceSetting = new FloatSetting(
                FollowDistanceSettingId,
                AwayTeamConfig.DefaultFollowDistanceMeters,
                TextManager.Get("improvedbots.awayteam.settings.followdistance"))
            {
                // Away Team is singleplayer-only; hide the slider in multiplayer sessions.
                ShowInUI = !GameMain.IsMultiplayer,
                ToolTip = TextManager.Get("improvedbots.awayteam.settings.followdistance.tooltip"),
                Range = new Vector2(AwayTeamConfig.MinFollowDistanceMeters, AwayTeamConfig.MaxFollowDistanceMeters),
                StepValue = AwayTeamConfig.FollowDistanceStepMeters,
                UseSlider = true,
                LabelFunc = static x => $"{x:0.#} m",
                SyncMode = SettingSyncMode.ServerAuthority
            };

            _settingsService.RegisterSetting(_followDistanceSetting);
        }

        _followDistanceSetting.IsAllowedToSet = static (_, client) =>
            (client == null || BotPermissions.CanManageBots(client)) && IsMasterUiEnabled;
    }

    public static void SetEnabledForTesting(bool? enabled) =>
        _enabledLatch?.SetOverrideForTesting(enabled);

    public static void SetFollowDistanceMetersForTesting(float? meters)
    {
        _testOverrideFollowDistanceMeters = meters.HasValue ? AwayTeamConfig.ClampFollowDistanceMeters(meters.Value) : null;
    }

    public static void Dispose()
    {
        DeregisterRoundHooks();
        _enabledLatch?.Reset();
        _enabledLatch = null;
        _initialized = false;
        _testOverrideFollowDistanceMeters = null;
        _enabledSetting = null;
        _followDistanceSetting = null;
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
