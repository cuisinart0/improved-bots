using ImprovedBots.Common;
#if SERVER
using ImprovedBots.Core.Common;
#endif
using Barotrauma;
#if SERVER
using Barotrauma.Networking;
#endif

namespace ImprovedBots.LootCorpses;

[NetworkSerialize]
public readonly record struct NetLootCorpsesCommand(ushort CharacterEntityId, bool Cancel) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLootCorpsesSyncActive(string ActiveBotIdsCsv, string TrackedItemIdsCsv) : INetSerializableStruct;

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

    public static bool IsClientBotOutside(ushort botId) => Sync.IsClientBotOutside(botId);

    public static bool IsClientTrackedItem(ushort itemId) => Sync.IsClientTrackedItem(itemId);

    public static void ResetClientSession() => Sync.ResetClientSession();

    public static void RequestToggle(Character bot, Character? issuer, bool cancel)
    {
        BotToggleMissionSync.RequestToggle(
            bot,
            issuer,
            cancel,
            PluginNetHeader.LootCorpsesClientCommand,
            new NetLootCorpsesCommand(bot.ID, cancel),
            CommandRequested);
    }

#if CLIENT
    private static void OnClientReceiveSyncActive(NetLootCorpsesSyncActive data) =>
        Sync.ApplyClientSync(data.ActiveBotIdsCsv, data.TrackedItemIdsCsv, "loot-corpses");
#elif SERVER
    public static void BroadcastActiveBots(
        IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> activeBotStates,
        IReadOnlyCollection<ushort> trackedItemIds)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.LootCorpsesSyncActive, BuildSyncPacket(activeBotStates, trackedItemIds));
    }

    private static void SendSnapshotToClient(Client client) =>
        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.LootCorpsesSyncActive,
            BuildSyncPacket(
                LootCorpsesCoordinator.GetActiveBotStatesSnapshot(),
                LootCorpsesCoordinator.GetTrackedItemIdsSnapshot()));

    private static NetLootCorpsesSyncActive BuildSyncPacket(
        IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> activeBotStates,
        IReadOnlyCollection<ushort> trackedItemIds) =>
        new(BotIdCsv.FormatStates(activeBotStates), BotIdCsv.FormatIds(trackedItemIds));

    private static void OnServerCommand(NetLootCorpsesCommand data, Client sender)
    {
        if (BotToggleMissionSync.TryResolveServerCommandBot(data.CharacterEntityId, data.Cancel, sender, LootCorpsesSettings.Enabled, out Character? bot))
        {
            CommandRequested?.Invoke(bot!, sender.Character, data.Cancel);
        }
    }
#endif
}