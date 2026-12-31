using System;
using System.Collections.Generic;
using ImprovedBots.Common;
using ImprovedBots.Core.Common;
using Barotrauma;
using Barotrauma.Networking;

namespace ImprovedBots.LootCorpses;

[NetworkSerialize]
public readonly record struct NetLootCorpsesCommand(ushort CharacterEntityId, bool Cancel) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLootCorpsesSyncActive(string ActiveBotIdsCsv) : INetSerializableStruct;

/// <summary>
/// Server-authoritative networking for issuing/recalling Loot Corpses commands
/// and syncing active looting bot IDs to multiplayer clients.
/// </summary>
public static class LootCorpsesNetworking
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
        net.RegisterHandler<PluginNetHeader, NetLootCorpsesSyncActive>(PluginNetHeader.LootCorpsesSyncActive, OnClientReceiveSyncActive);
#elif SERVER
        net.RegisterHandler<PluginNetHeader, NetLootCorpsesCommand>(PluginNetHeader.LootCorpsesClientCommand, OnServerCommand);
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

    public static bool IsClientBotLooting(ushort botId) => Sync.IsClientBotActive(botId);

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
        Plugin.GameNetwork.Send(PluginNetHeader.LootCorpsesClientCommand, new NetLootCorpsesCommand(bot.ID, cancel));
#elif SERVER
        CommandRequested?.Invoke(bot, issuer, cancel);
#endif
    }

#if CLIENT
    private static void OnClientReceiveSyncActive(NetLootCorpsesSyncActive data) =>
        Sync.ApplyClientStatesCsv(data.ActiveBotIdsCsv, "loot-corpses");
#elif SERVER
    public static void BroadcastActiveBots(IReadOnlyCollection<(ushort BotId, bool IsReturning)> activeBotStates)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.LootCorpsesSyncActive, BuildSyncPacket(activeBotStates));
    }

    private static void SendSnapshotToClient(Client client) =>
        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.LootCorpsesSyncActive,
            BuildSyncPacket(LootCorpsesCoordinator.GetActiveBotStatesSnapshot()));

    private static NetLootCorpsesSyncActive BuildSyncPacket(IReadOnlyCollection<(ushort BotId, bool IsReturning)> activeBotStates) =>
        new(BotIdCsv.FormatStates(activeBotStates));

    private static void OnServerCommand(NetLootCorpsesCommand data, Client sender)
    {
        if (BotToggleMissionSync.TryResolveServerCommandBot(data.CharacterEntityId, data.Cancel, sender, LootCorpsesSettings.Enabled, out Character? bot))
        {
            CommandRequested?.Invoke(bot!, sender.Character, data.Cancel);
        }
    }
#endif
}
