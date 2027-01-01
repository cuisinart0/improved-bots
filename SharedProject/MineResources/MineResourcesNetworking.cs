using ImprovedBots.Common;
#if SERVER
using ImprovedBots.Core.Common;
#endif
using Barotrauma;
#if SERVER
using Barotrauma.Networking;
#endif

namespace ImprovedBots.MineResources;

[NetworkSerialize]
public readonly record struct NetMineResourcesCommand(ushort CharacterEntityId, bool Cancel) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetMineResourcesSyncActive(string ActiveBotIdsCsv, string TrackedItemIdsCsv) : INetSerializableStruct;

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

    public static bool IsClientBotOutside(ushort botId) => Sync.IsClientBotOutside(botId);

    public static bool IsClientTrackedItem(ushort itemId) => Sync.IsClientTrackedItem(itemId);

    public static void ResetClientSession() => Sync.ResetClientSession();

    public static void RequestToggle(Character bot, Character? issuer, bool cancel)
    {
        BotToggleMissionSync.RequestToggle(
            bot,
            issuer,
            cancel,
            PluginNetHeader.MineResourcesClientCommand,
            new NetMineResourcesCommand(bot.ID, cancel),
            CommandRequested);
    }

#if CLIENT
    private static void OnClientReceiveSyncActive(NetMineResourcesSyncActive data) =>
        Sync.ApplyClientSync(data.ActiveBotIdsCsv, data.TrackedItemIdsCsv, "mine-resources");
#elif SERVER
    public static void BroadcastActiveBots(
        IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> activeBotStates,
        IReadOnlyCollection<ushort> trackedItemIds)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.MineResourcesSyncActive, BuildSyncPacket(activeBotStates, trackedItemIds));
    }

    private static void SendSnapshotToClient(Client client) =>
        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.MineResourcesSyncActive,
            BuildSyncPacket(
                MineResourcesCoordinator.GetActiveBotStatesSnapshot(),
                MineResourcesCoordinator.GetTrackedItemIdsSnapshot()));

    private static NetMineResourcesSyncActive BuildSyncPacket(
        IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> activeBotStates,
        IReadOnlyCollection<ushort> trackedItemIds) =>
        new(BotIdCsv.FormatStates(activeBotStates), BotIdCsv.FormatIds(trackedItemIds));

    private static void OnServerCommand(NetMineResourcesCommand data, Client sender)
    {
        if (BotToggleMissionSync.TryResolveServerCommandBot(data.CharacterEntityId, data.Cancel, sender, MineResourcesSettings.Enabled, out Character? bot))
        {
            CommandRequested?.Invoke(bot!, sender.Character, data.Cancel);
        }
    }
#endif
}