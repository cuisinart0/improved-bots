using System;
using System.Collections.Generic;
using ImprovedBots.Common;
using ImprovedBots.Core.Common;
using Barotrauma;
using Barotrauma.Networking;

namespace ImprovedBots.MineResources;

[NetworkSerialize]
public readonly record struct NetMineResourcesCommand(ushort CharacterEntityId, bool Cancel) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetMineResourcesSyncActive(string ActiveBotIdsCsv) : INetSerializableStruct;

/// <summary>
/// Server-authoritative networking for issuing/recalling Mine Resources commands
/// and syncing active mining bot IDs to multiplayer clients.
/// </summary>
public static class MineResourcesNetworking
{
    private static readonly BotToggleMissionSync Sync = new();
    private static bool _initialized;

    public static event Action<Character, Character?, bool>? CommandRequested;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        var net = Plugin.GameNetwork;

#if CLIENT
        net.RegisterHandler<PluginNetHeader, NetMineResourcesSyncActive>(PluginNetHeader.MineResourcesSyncActive, OnClientReceiveSyncActive);
#elif SERVER
        net.RegisterHandler<PluginNetHeader, NetMineResourcesCommand>(PluginNetHeader.MineResourcesClientCommand, OnServerCommand);
        Sync.RegisterJoinSyncHook(SendSnapshotToClient);
#endif
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

#if SERVER
        Sync.DeregisterJoinSyncHook();
#endif

        CommandRequested = null;
        ResetClientSession();
    }

    public static bool IsClientBotMining(ushort botId) => Sync.IsClientBotActive(botId);

    public static bool IsClientBotReturning(ushort botId) => Sync.IsClientBotReturning(botId);

    public static void ResetClientSession() => Sync.ResetClientSession();

    public static void RequestToggle(Character bot, Character? issuer, bool cancel)
    {
        if (bot == null || bot.Removed || bot.IsDead) { return; }

        if (GameMain.IsSingleplayer)
        {
            CommandRequested?.Invoke(bot, issuer, cancel);
            return;
        }

#if CLIENT
        Plugin.GameNetwork.Send(PluginNetHeader.MineResourcesClientCommand, new NetMineResourcesCommand(bot.ID, cancel));
#elif SERVER
        CommandRequested?.Invoke(bot, issuer, cancel);
#endif
    }

#if CLIENT
    private static void OnClientReceiveSyncActive(NetMineResourcesSyncActive data) =>
        Sync.ApplyClientStatesCsv(data.ActiveBotIdsCsv, "mine-resources");
#elif SERVER
    public static void BroadcastActiveBots(IReadOnlyCollection<(ushort BotId, bool IsReturning)> activeBotStates)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.MineResourcesSyncActive, BuildSyncPacket(activeBotStates));
    }

    private static void SendSnapshotToClient(Client client) =>
        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.MineResourcesSyncActive,
            BuildSyncPacket(MineResourcesCoordinator.GetActiveBotStatesSnapshot()));

    private static NetMineResourcesSyncActive BuildSyncPacket(IReadOnlyCollection<(ushort BotId, bool IsReturning)> activeBotStates) =>
        new(BotIdCsv.FormatStates(activeBotStates));

    private static void OnServerCommand(NetMineResourcesCommand data, Client sender)
    {
        if (BotToggleMissionSync.TryResolveServerCommandBot(data.CharacterEntityId, data.Cancel, sender, MineResourcesSettings.Enabled, out Character? bot))
        {
            CommandRequested?.Invoke(bot!, sender.Character, data.Cancel);
        }
    }
#endif
}
