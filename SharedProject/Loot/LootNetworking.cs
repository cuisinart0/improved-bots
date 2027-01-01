using System.Globalization;
#if SERVER
using ImprovedBots.Common;
#endif
using ImprovedBots.Core.Common;
using Barotrauma;
#if SERVER
using Barotrauma.Networking;
#endif
#if CLIENT
using Microsoft.Xna.Framework;
#endif

namespace ImprovedBots.Loot;

[NetworkSerialize]
public readonly record struct NetLootTagItem(ushort ItemEntityId, bool Tag, bool IncludeStack) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLootSyncTaggedItems(string TaggedItemIdsCsv) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLootToggleLooter(ushort CharacterEntityId, bool Assign) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLootSyncLooters(string LooterCrewKeysCsv) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLootSyncActive(string ActiveBotIdsCsv, string TrackedItemIdsCsv) : INetSerializableStruct;

/// <summary>
/// Server-authoritative networking for tagging/untagging loot items and assigning/unassigning looters.
/// </summary>
public static class LootNetworking
{
    private static readonly object ClientLock = new();
    private static readonly HashSet<string> ClientLooterCrewKeys = new(StringComparer.Ordinal);
    private static readonly HashSet<ushort> ClientActiveLootingBots = [];
    private static readonly HashSet<ushort> ClientOutsideLootingBots = [];
    private static readonly HashSet<ushort> ClientTrackedLootItems = [];
    private static bool _initialized;

    public static event Action<Entity, Character?, bool, bool>? TagRequested;
    public static event Action<Character, Character?, bool>? LooterToggleRequested;
    public static event Action? ClientRosterSynced;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        var net = Plugin.GameNetwork;

#if CLIENT
        net.RegisterHandler<PluginNetHeader, NetLootSyncTaggedItems>(PluginNetHeader.LootSyncTaggedItems, OnClientReceiveSyncTaggedItems);
        net.RegisterHandler<PluginNetHeader, NetLootSyncLooters>(PluginNetHeader.LootSyncLooters, OnClientReceiveSyncLooters);
        net.RegisterHandler<PluginNetHeader, NetLootSyncActive>(PluginNetHeader.LootSyncActive, OnClientReceiveSyncActive);
#elif SERVER
        net.RegisterHandler<PluginNetHeader, NetLootTagItem>(PluginNetHeader.LootClientTagItem, OnServerTagItem);
        net.RegisterHandler<PluginNetHeader, NetLootToggleLooter>(PluginNetHeader.LootClientToggleLooter, OnServerToggleLooter);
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

        TagRequested = null;
        LooterToggleRequested = null;
        ClientRosterSynced = null;
        ResetClientSession();
    }

    public static bool IsClientLooter(string? crewKey)
    {
        if (string.IsNullOrEmpty(crewKey)) { return false; }
        lock (ClientLock)
        {
            return ClientLooterCrewKeys.Contains(crewKey);
        }
    }

    public static bool IsClientBotActivelyLooting(ushort botId)
    {
        if (botId == 0) { return false; }
        lock (ClientLock)
        {
            return ClientActiveLootingBots.Contains(botId);
        }
    }

    public static bool IsClientBotLootingOutside(ushort botId)
    {
        if (botId == 0) { return false; }
        lock (ClientLock)
        {
            return ClientOutsideLootingBots.Contains(botId);
        }
    }

    public static bool IsClientTrackedLootItem(ushort itemId)
    {
        if (itemId == 0) { return false; }
        lock (ClientLock)
        {
            return ClientTrackedLootItems.Contains(itemId);
        }
    }

    public static void ApplyClientSyncedActiveLooting(string? activeBotIdsCsv, string? trackedItemIdsCsv)
    {
        var active = new HashSet<ushort>();
        var returning = new HashSet<ushort>();
        var outside = new HashSet<ushort>();
        BotIdCsv.ParseStates(activeBotIdsCsv, active, returning, outside);

        lock (ClientLock)
        {
            ClientActiveLootingBots.Clear();
            ClientOutsideLootingBots.Clear();
            ClientTrackedLootItems.Clear();
            foreach (ushort id in active)
            {
                ClientActiveLootingBots.Add(id);
            }

            foreach (ushort id in outside)
            {
                ClientOutsideLootingBots.Add(id);
            }

            foreach (ushort id in BotIdCsv.ParseIds(trackedItemIdsCsv))
            {
                ClientTrackedLootItems.Add(id);
            }
        }
    }

    public static void ResetClientSession()
    {
        bool hadRoster;
        lock (ClientLock)
        {
            hadRoster = ClientLooterCrewKeys.Count > 0;
            ClientLooterCrewKeys.Clear();
            ClientActiveLootingBots.Clear();
            ClientOutsideLootingBots.Clear();
            ClientTrackedLootItems.Clear();
        }

        if (!GameMain.IsSingleplayer)
        {
            TaggedLootRegistry.Clear();
        }

        if (hadRoster)
        {
            ClientRosterSynced?.Invoke();
        }
    }

    public static void RequestSetTag(Entity entity, Character? issuer, bool tag, bool includeStack = true)
    {
        if (entity == null || entity.Removed) { return; }

        if (GameMain.IsSingleplayer)
        {
            TagRequested?.Invoke(entity, issuer, tag, includeStack);
            return;
        }

#if CLIENT
        Plugin.GameNetwork.Send(PluginNetHeader.LootClientTagItem, new NetLootTagItem(entity.ID, tag, includeStack));
#elif SERVER
        TagRequested?.Invoke(entity, issuer, tag, includeStack);
#endif
    }

    public static void RequestSetLooter(Character bot, Character? issuer, bool assign)
    {
        if (bot == null || bot.Removed || bot.IsDead) { return; }

        if (GameMain.IsSingleplayer)
        {
            LooterToggleRequested?.Invoke(bot, issuer, assign);
            return;
        }

#if CLIENT
        Plugin.GameNetwork.Send(PluginNetHeader.LootClientToggleLooter, new NetLootToggleLooter(bot.ID, assign));
#elif SERVER
        LooterToggleRequested?.Invoke(bot, issuer, assign);
#endif
    }

#if CLIENT
    private static void OnClientReceiveSyncTaggedItems(NetLootSyncTaggedItems data)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            var ids = new List<ushort>();
            if (!string.IsNullOrWhiteSpace(data.TaggedItemIdsCsv))
            {
                foreach (string part in data.TaggedItemIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (ushort.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort id))
                    {
                        ids.Add(id);
                    }
                }
            }

            TaggedLootRegistry.ReplaceAll(ids);
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read loot-tags sync packet: {ex.Message}", Color.Red);
        }
    }

    private static void OnClientReceiveSyncLooters(NetLootSyncLooters data)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            lock (ClientLock)
            {
                ClientLooterCrewKeys.Clear();
                if (!string.IsNullOrWhiteSpace(data.LooterCrewKeysCsv))
                {
                    foreach (string part in data.LooterCrewKeysCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        ClientLooterCrewKeys.Add(part);
                    }
                }
            }

            ClientRosterSynced?.Invoke();
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read loot-roster sync packet: {ex.Message}", Color.Red);
        }
    }

    private static void OnClientReceiveSyncActive(NetLootSyncActive data)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            ApplyClientSyncedActiveLooting(data.ActiveBotIdsCsv, data.TrackedItemIdsCsv);
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read active-loot sync packet: {ex.Message}", Color.Red);
        }
    }
#elif SERVER
    public static void BroadcastTaggedItems(IReadOnlyCollection<ushort> taggedIds)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.LootSyncTaggedItems, BuildTaggedItemsPacket(taggedIds));
    }

    public static void BroadcastLooters(IReadOnlyCollection<string> crewKeys)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.LootSyncLooters, BuildLootersPacket(crewKeys));
    }

    public static void BroadcastActiveLooting(
        IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> activeBotStates,
        IReadOnlyCollection<ushort> trackedItemIds)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.LootSyncActive, BuildActiveLootingPacket(activeBotStates, trackedItemIds));
    }

    private static void OnClientJoinedRound(Client client)
    {
        if (client == null || GameMain.Server == null) { return; }

        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.LootSyncTaggedItems,
            BuildTaggedItemsPacket(TaggedLootRegistry.GetSnapshot()));

        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.LootSyncLooters,
            BuildLootersPacket(LootCoordinator.GetLooterCrewKeysSnapshot()));

        Plugin.GameNetwork.SendToClient(
            client,
            PluginNetHeader.LootSyncActive,
            BuildActiveLootingPacket(
                LootCoordinator.GetActiveLootingStatesSnapshot(),
                LootCoordinator.GetTrackedLootItemIdsSnapshot()));
    }

    private static NetLootSyncActive BuildActiveLootingPacket(
        IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> activeBotStates,
        IReadOnlyCollection<ushort> trackedItemIds) =>
        new(BotIdCsv.FormatStates(activeBotStates), BotIdCsv.FormatIds(trackedItemIds));

    private static NetLootSyncTaggedItems BuildTaggedItemsPacket(IReadOnlyCollection<ushort> taggedIds)
    {
        string csv = taggedIds.Count == 0
            ? string.Empty
            : string.Join(',', taggedIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        return new NetLootSyncTaggedItems(csv);
    }

    private static NetLootSyncLooters BuildLootersPacket(IReadOnlyCollection<string> crewKeys)
    {
        string csv = crewKeys.Count == 0
            ? string.Empty
            : string.Join(',', crewKeys);
        return new NetLootSyncLooters(csv);
    }

    private static void OnServerTagItem(NetLootTagItem data, Client sender)
    {
        var entity = Entity.FindEntityByID(data.ItemEntityId);
        if (entity == null || entity.Removed) { return; }
        if (entity is not Item and not Character) { return; }

        bool senderHasCharacter = BotToggleMissionSync.SenderHasLivingCharacter(sender);
        bool heardByAllies = !senderHasCharacter ||
            (sender.Character != null && BotToggleMissionSync.CanAnyAllyHearCharacter(sender.Character));
        if (!BotOrderRules.ShouldAcceptLootTag(
                BotPermissions.CanIssueBotOrder(sender),
                LootSettings.Enabled,
                senderHasCharacter,
                heardByAllies))
        {
            return;
        }

        TagRequested?.Invoke(entity, sender.Character, data.Tag, data.IncludeStack);
    }

    private static void OnServerToggleLooter(NetLootToggleLooter data, Client sender)
    {
        if (Entity.FindEntityByID(data.CharacterEntityId) is not Character bot) { return; }
        if (!BotToggleMissionSync.ShouldAcceptServerBotOrder(sender, bot, LootSettings.Enabled, isCancel: !data.Assign))
        {
            return;
        }

        if (data.Assign && !LootCoordinator.IsEligibleLooter(bot)) { return; }

        LooterToggleRequested?.Invoke(bot, sender.Character, data.Assign);
    }
#endif
}