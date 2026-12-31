using System;
using Barotrauma;
using ImprovedBots.Core.Settings;

namespace ImprovedBots.Settings;

/// <summary>
/// Wraps a <see cref="FeatureEnableLatch"/> together with Barotrauma round-start/round-end
/// hook registration so master-toggle settings take effect on the next round.
/// </summary>
public sealed class RoundLatchedFeatureToggle
{
    private readonly bool _defaultEnabled;
    private FeatureEnableLatch? _latch;
    private bool _hooksRegistered;

    public RoundLatchedFeatureToggle(bool defaultEnabled)
    {
        _defaultEnabled = defaultEnabled;
    }

    public bool Enabled => _latch?.Enabled ?? _defaultEnabled;

    public bool Pending => _latch?.Pending ?? _defaultEnabled;

    public void Attach(Func<bool> readLiveSetting)
    {
        _latch = new FeatureEnableLatch(readLiveSetting);
        RegisterRoundHooks();

        if (GameMain.GameSession?.IsRunning == true)
        {
            _latch.LatchForRound();
        }
    }

    public void SetOverrideForTesting(bool? enabled) =>
        _latch?.SetOverrideForTesting(enabled);

    public void Dispose()
    {
        DeregisterRoundHooks();
        _latch?.Reset();
        _latch = null;
    }

    private void RegisterRoundHooks()
    {
        if (_hooksRegistered) { return; }
        _hooksRegistered = true;
        Plugin.HookService.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    private void DeregisterRoundHooks()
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

    private void OnRoundStarted(GameSession _) => _latch?.LatchForRound();

    private void OnRoundEnded(GameSession _) => _latch?.ClearRoundLatch();
}
