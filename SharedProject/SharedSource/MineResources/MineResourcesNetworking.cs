using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ImprovedBots.Core.Settings;
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;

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
    private static readonly object ClientLock = new();
    private static readonly HashSet<ushort> ClientActiveBots = new();
    private static readonly HashSet<ushort> ClientReturningBots = new();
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
        Plugin.HookService.RegisterHook<PluginClientJoinedRoundDelegate>(OnClientJoinedRound);
#endif
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

#if SERVER
        try
        {
            Plugin.HookService.DeregisterHook<PluginClientJoinedRoundDelegate>(OnClientJoinedRound);
        }
        catch
        {
            // Ignore during shutdown.
        }
#endif

        CommandRequested = null;
        ResetClientSession();
    }

    public static bool IsClientBotMining(ushort botId)
    {
        lock (ClientLock)
        {
            return ClientActiveBots.Contains(botId);
        }
    }

    public static bool IsClientBotReturning(ushort botId)
    {
        lock (ClientLock)
        {
            return ClientReturningBots.Contains(botId);
        }
    }

    public static void ResetClientSession()
    {
        lock (ClientLock)
        {
            ClientActiveBots.Clear();
            ClientReturningBots.Clear();
        }
    }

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
    private static void OnClientReceiveSyncActive(NetMineResourcesSyncActive data)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            lock (ClientLock)
            {
                ClientActiveBots.Clear();
                ClientReturningBots.Clear();
                if (string.IsNullOrWhiteSpace(data.ActiveBotIdsCsv)) { return; }

                foreach (string part in data.ActiveBotIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    bool isReturning = part.EndsWith(":R", StringComparison.Ordinal);
                    string idPart = isReturning ? part[..^2] : part;
                    if (ushort.TryParse(idPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort id))
                    {
                        ClientActiveBots.Add(id);
                        if (isReturning)
                        {
                            ClientReturningBots.Add(id);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read mine-resources sync packet: {ex.Message}", Color.Red);
        }
    }
#elif SERVER
    public static void BroadcastActiveBots(IReadOnlyCollection<(ushort BotId, bool IsReturning)> activeBotStates)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.MineResourcesSyncActive, BuildSyncPacket(activeBotStates));
    }

    private static void OnClientJoinedRound(Client client)
    {
        if (client == null || GameMain.Server == null) { return; }
        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.MineResourcesSyncActive,
            BuildSyncPacket(MineResourcesCoordinator.GetActiveBotStatesSnapshot()));
    }

    private static NetMineResourcesSyncActive BuildSyncPacket(IReadOnlyCollection<(ushort BotId, bool IsReturning)> activeBotStates)
    {
        string csv = activeBotStates.Count == 0
            ? string.Empty
            : string.Join(",", activeBotStates.Select(s => s.IsReturning
                ? $"{s.BotId.ToString(CultureInfo.InvariantCulture)}:R"
                : s.BotId.ToString(CultureInfo.InvariantCulture)));
        return new NetMineResourcesSyncActive(csv);
    }

    private static void OnServerCommand(NetMineResourcesCommand data, Client sender)
    {
        if (!BotPermissions.CanIssueBotOrder(sender)) { return; }
        if (!FeatureGateRules.ShouldAcceptMissionCommand(MineResourcesSettings.Enabled, data.Cancel))
        {
            return;
        }

        if (Entity.FindEntityByID(data.CharacterEntityId) is not Character bot ||
            bot.Removed ||
            bot.IsDead ||
            !bot.IsBot)
        {
            return;
        }

        CommandRequested?.Invoke(bot, sender.Character, data.Cancel);
    }
#endif
}
