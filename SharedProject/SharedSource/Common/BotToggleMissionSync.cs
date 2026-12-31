using System;
using System.Collections.Generic;
using ImprovedBots.Core.Common;
using ImprovedBots.Core.Settings;
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Shared client active/returning bot tracking, CSV state sync, join-sync hook management,
/// and server-side command validation for toggleable outside-mission bot commands.
/// </summary>
public sealed class BotToggleMissionSync
{
    private readonly object _clientLock = new();
    private readonly HashSet<ushort> _clientActiveBots = new();
    private readonly HashSet<ushort> _clientReturningBots = new();
#if SERVER
    private Action<Client>? _sendSnapshotToClient;
    private bool _joinHookRegistered;
#endif

    public bool IsClientBotActive(ushort botId)
    {
        lock (_clientLock)
        {
            return _clientActiveBots.Contains(botId);
        }
    }

    public bool IsClientBotReturning(ushort botId)
    {
        lock (_clientLock)
        {
            return _clientReturningBots.Contains(botId);
        }
    }

    public void ApplyClientStatesCsv(string? csv, string logLabel)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            lock (_clientLock)
            {
                BotIdCsv.ParseStates(csv, _clientActiveBots, _clientReturningBots);
            }
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read {logLabel} sync packet: {ex.Message}", Color.Red);
        }
    }

    public void ResetClientSession()
    {
        lock (_clientLock)
        {
            _clientActiveBots.Clear();
            _clientReturningBots.Clear();
        }
    }

#if SERVER
    public void RegisterJoinSyncHook(Action<Client> sendSnapshotToClient)
    {
        _sendSnapshotToClient = sendSnapshotToClient;
        if (_joinHookRegistered) { return; }
        _joinHookRegistered = true;
        Plugin.HookService.RegisterHook<PluginClientJoinedRoundDelegate>(OnClientJoinedRound);
    }

    public void DeregisterJoinSyncHook()
    {
        _sendSnapshotToClient = null;
        if (!_joinHookRegistered) { return; }
        _joinHookRegistered = false;
        try
        {
            Plugin.HookService.DeregisterHook<PluginClientJoinedRoundDelegate>(OnClientJoinedRound);
        }
        catch
        {
            // Ignore during shutdown.
        }
    }

    private void OnClientJoinedRound(Client client)
    {
        if (client == null || GameMain.Server == null) { return; }
        _sendSnapshotToClient?.Invoke(client);
    }

    public static bool TryResolveServerCommandBot(
        ushort entityId,
        bool cancel,
        Client sender,
        bool featureEnabled,
        out Character? bot)
    {
        bot = null;
        if (!BotPermissions.CanIssueBotOrder(sender)) { return false; }
        if (!FeatureGateRules.ShouldAcceptMissionCommand(featureEnabled, cancel)) { return false; }

        if (Entity.FindEntityByID(entityId) is not Character candidate ||
            candidate.Removed ||
            candidate.IsDead ||
            !candidate.IsBot)
        {
            return false;
        }

        bot = candidate;
        return true;
    }
#endif
}
