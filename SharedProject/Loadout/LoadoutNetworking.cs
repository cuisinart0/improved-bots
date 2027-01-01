using System.Xml.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.Common;
using ImprovedBots.Core.Loadout;
using Barotrauma;
#if SERVER
using Barotrauma.Networking;
#endif
using Microsoft.Xna.Framework;

namespace ImprovedBots.Loadout;

[NetworkSerialize]
public readonly record struct NetLoadoutSyncAll(string LoadoutsXml, string AssignmentsXml) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLoadoutUpsert(string LoadoutXml) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLoadoutId(string LoadoutId) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetLoadoutEmpty(byte Unused) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetToggleAssignment(int CharacterInfoId, string LoadoutId, bool Assign) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetGearUp(ushort CharacterEntityId) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetGearUpSyncActive(string ActiveBotIdsCsv) : INetSerializableStruct;

/// <summary>
/// Server-authoritative networking for loadout presets, bot assignments, and the "Gear up" command.
/// Transparently handles singleplayer as well as multiplayer client/server flows.
/// </summary>
public static class LoadoutNetworking
{
    private static readonly object ClientGearUpLock = new();
    private static readonly HashSet<ushort> ClientGearUpBots = [];
    private static bool _initialized;

    /// <summary>Invoked on authority when a bot receives a "Gear up" request.</summary>
    public static event Action<Character>? GearUpRequested;

    /// <summary>Invoked on authority when a bot's "Gear up" order is cancelled.</summary>
    public static event Action<Character>? GearUpCancelRequested;

    /// <summary>Invoked on authority when presets or assignments change so bots wake up immediately.</summary>
    public static event Action<int?>? AuthorityStateChanged;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        var net = Plugin.GameNetwork;

#if CLIENT
        net.RegisterHandler<PluginNetHeader, NetLoadoutSyncAll>(PluginNetHeader.LoadoutSyncAll, OnClientReceiveSyncAll);
        net.RegisterHandler<PluginNetHeader, NetGearUpSyncActive>(PluginNetHeader.LoadoutSyncGearUpActive, OnClientReceiveGearUpActive);
#elif SERVER
        net.RegisterHandler<PluginNetHeader, NetLoadoutUpsert>(PluginNetHeader.LoadoutClientUpsert, OnServerUpsertLoadout);
        net.RegisterHandler<PluginNetHeader, NetLoadoutId>(PluginNetHeader.LoadoutClientDelete, OnServerDeleteLoadout);
        net.RegisterHandler<PluginNetHeader, NetLoadoutEmpty>(PluginNetHeader.LoadoutClientResetDefaults, OnServerResetDefaults);
        net.RegisterHandler<PluginNetHeader, NetToggleAssignment>(PluginNetHeader.LoadoutClientToggleAssignment, OnServerToggleAssignment);
        net.RegisterHandler<PluginNetHeader, NetGearUp>(PluginNetHeader.LoadoutClientGearUp, OnServerGearUp);
        net.RegisterHandler<PluginNetHeader, NetGearUp>(PluginNetHeader.LoadoutClientCancelGearUp, OnServerCancelGearUp);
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

        ResetClientSession();
        GearUpRequested = null;
        GearUpCancelRequested = null;
        AuthorityStateChanged = null;
    }

    public static bool IsClientBotGearingUp(ushort botId)
    {
        lock (ClientGearUpLock)
        {
            return ClientGearUpBots.Contains(botId);
        }
    }

    public static void ApplyClientSyncedGearUpBots(IEnumerable<ushort> botIds)
    {
        lock (ClientGearUpLock)
        {
            ClientGearUpBots.Clear();
            if (botIds == null) { return; }
            foreach (var id in botIds)
            {
                if (id != 0)
                {
                    ClientGearUpBots.Add(id);
                }
            }
        }
    }

    public static void ResetClientSession()
    {
        lock (ClientGearUpLock)
        {
            ClientGearUpBots.Clear();
        }
    }

    /// <summary>
    /// Replaces loaded presets only if the normalized XML differs from the current registry contents.
    /// Returns true if the registry was updated and false if unchanged.
    /// </summary>
    public static bool ApplyLoadoutsXmlIfChanged(string loadoutsXml, bool save)
    {
        if (string.IsNullOrWhiteSpace(loadoutsXml) || SyncPayloadLimits.ExceedsXmlLimit(loadoutsXml)) { return false; }

        var incomingDoc = XElement.Parse(loadoutsXml);
        string normalizedIncoming = incomingDoc.ToString(SaveOptions.DisableFormatting);
        string currentNormalized = LoadoutRegistry.SerializeAllToXmlString();
        if (string.Equals(normalizedIncoming, currentNormalized, StringComparison.Ordinal))
        {
            return false;
        }

        var parsed = LoadoutXmlSerializer.FromXml(incomingDoc);
        return LoadoutRegistry.ReplaceAll(parsed, save: save, enforceLimits: true);
    }

    public static void RequestUpsert(Core.Loadout.Loadout loadout)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        if (GameMain.IsSingleplayer)
        {
            if (LoadoutRegistry.Upsert(loadout, save: true, enforceLimits: true))
            {
                AuthorityStateChanged?.Invoke(null);
            }
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        string xml = LoadoutXmlSerializer.ToXml(loadout).ToString(SaveOptions.DisableFormatting);
        if (SyncPayloadLimits.ExceedsXmlLimit(xml) || !SyncPayloadLimits.IsLoadoutWithinLimits(loadout.Items.Count)) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.LoadoutClientUpsert, new NetLoadoutUpsert(xml));
#elif SERVER
        if (!LoadoutRegistry.Upsert(loadout, save: true, enforceLimits: true)) { return; }
        AuthorityStateChanged?.Invoke(null);
        BroadcastSyncAll();
#endif
    }

    public static void RequestDelete(string loadoutId)
    {
        if (string.IsNullOrWhiteSpace(loadoutId)) { return; }
        if (GameMain.IsSingleplayer)
        {
            if (LoadoutRegistry.GetAll().Count <= 1) { return; }
            if (LoadoutRegistry.Delete(loadoutId, save: true))
            {
                AuthorityStateChanged?.Invoke(null);
            }
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.LoadoutClientDelete, new NetLoadoutId(loadoutId));
#elif SERVER
        if (LoadoutRegistry.GetAll().Count <= 1) { return; }
        if (LoadoutRegistry.Delete(loadoutId, save: true))
        {
            AuthorityStateChanged?.Invoke(null);
            BroadcastSyncAll();
        }
#endif
    }

    public static void RequestResetDefaults()
    {
        if (GameMain.IsSingleplayer)
        {
            LoadoutRegistry.ResetToDefaults(save: true);
            AuthorityStateChanged?.Invoke(null);
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.LoadoutClientResetDefaults, new NetLoadoutEmpty(0));
#elif SERVER
        LoadoutRegistry.ResetToDefaults(save: true);
        AuthorityStateChanged?.Invoke(null);
        BroadcastSyncAll();
#endif
    }

    public static void RequestSetAssignment(CharacterInfo info, string loadoutId, bool assign)
    {
        if (info == null || string.IsNullOrWhiteSpace(loadoutId)) { return; }
        int charId = CrewHelpers.GetCharacterKey(info);

        if (GameMain.IsSingleplayer)
        {
            LoadoutAssignments.SetAssigned(charId, loadoutId, assign);
            AuthorityStateChanged?.Invoke(charId);
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.LoadoutClientToggleAssignment, new NetToggleAssignment(charId, loadoutId, assign));
#elif SERVER
        LoadoutAssignments.SetAssigned(charId, loadoutId, assign);
        AuthorityStateChanged?.Invoke(charId);
        BroadcastSyncAll();
#endif
    }

    public static void RequestGearUp(Character bot)
    {
        if (bot == null || bot.Removed || bot.IsDead) { return; }
        if (GameMain.IsSingleplayer)
        {
            GearUpRequested?.Invoke(bot);
            return;
        }

#if CLIENT
        Plugin.GameNetwork.Send(PluginNetHeader.LoadoutClientGearUp, new NetGearUp(bot.ID));
#elif SERVER
        GearUpRequested?.Invoke(bot);
#endif
    }

    public static void RequestCancelGearUp(Character bot)
    {
        if (bot == null || bot.Removed) { return; }
        if (GameMain.IsSingleplayer)
        {
            GearUpCancelRequested?.Invoke(bot);
            return;
        }

#if CLIENT
        Plugin.GameNetwork.Send(PluginNetHeader.LoadoutClientCancelGearUp, new NetGearUp(bot.ID));
#elif SERVER
        GearUpCancelRequested?.Invoke(bot);
#endif
    }

#if CLIENT
    private static void OnClientReceiveSyncAll(NetLoadoutSyncAll data)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            if (SyncPayloadLimits.ExceedsXmlLimit(data.LoadoutsXml) || SyncPayloadLimits.ExceedsXmlLimit(data.AssignmentsXml))
            {
                return;
            }

            ApplyLoadoutsXmlIfChanged(data.LoadoutsXml, save: false);

            if (!string.IsNullOrWhiteSpace(data.AssignmentsXml))
            {
                var assignDoc = XElement.Parse(data.AssignmentsXml);
                LoadoutAssignments.ReplaceAll(LoadoutXmlSerializer.AssignmentsFromXml(assignDoc));
            }
            else
            {
                LoadoutAssignments.ClearAll();
            }
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read loadout sync packet: {ex.Message}", Color.Red);
        }
    }

    private static void OnClientReceiveGearUpActive(NetGearUpSyncActive data)
    {
        if (GameMain.IsSingleplayer) { return; }
        ApplyClientSyncedGearUpBots(BotIdCsv.ParseIds(data.ActiveBotIdsCsv));
    }
#elif SERVER
    public static void BroadcastSyncAll()
    {
        if (GameMain.Server == null) { return; }
        if (!TryBuildSyncPacket(out var packet)) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.LoadoutSyncAll, packet);
    }

    public static void BroadcastGearUpActive(IEnumerable<ushort> activeBotIds)
    {
        if (GameMain.Server == null) { return; }
        string csv = FormatBotIdsCsv(activeBotIds);
        Plugin.GameNetwork.Broadcast(PluginNetHeader.LoadoutSyncGearUpActive, new NetGearUpSyncActive(csv));
    }

    internal static string FormatBotIdsCsv(IEnumerable<ushort> activeBotIds) =>
        BotIdCsv.FormatIds(activeBotIds);

    private static void OnClientJoinedRound(Client client)
    {
        if (client == null || GameMain.Server == null) { return; }
        if (TryBuildSyncPacket(out var packet))
        {
            Plugin.GameNetwork.SendToClient(client, PluginNetHeader.LoadoutSyncAll, packet);
        }

        string activeCsv = FormatBotIdsCsv(LoadoutCoordinator.GetActiveGearUpBotIds());
        Plugin.GameNetwork.SendToClient(client, PluginNetHeader.LoadoutSyncGearUpActive, new NetGearUpSyncActive(activeCsv));
    }

    private static bool TryBuildSyncPacket(out NetLoadoutSyncAll packet)
    {
        string loadoutsXml = LoadoutRegistry.SerializeAllToXmlString();
        string assignmentsXml = LoadoutAssignments.SerializeToXmlString();
        packet = new(loadoutsXml, assignmentsXml);
        if (SyncPayloadLimits.ExceedsXmlLimit(loadoutsXml) || SyncPayloadLimits.ExceedsXmlLimit(assignmentsXml))
        {
            Plugin.DebugConsole.NewMessage("[ImprovedBots] Skipped oversized loadout sync payload.", Color.Orange);
            return false;
        }

        return true;
    }

    private static void OnServerUpsertLoadout(NetLoadoutUpsert data, Client client)
    {
        if (!LoadoutSettings.Enabled) { return; }
        if (!BotPermissions.CanManageBots(client)) { return; }
        if (string.IsNullOrWhiteSpace(data.LoadoutXml) || SyncPayloadLimits.ExceedsXmlLimit(data.LoadoutXml)) { return; }

        try
        {
            var el = XElement.Parse(data.LoadoutXml);
            var loadout = LoadoutXmlSerializer.FromXmlSingle(el);
            if (loadout == null) { return; }

            if (!LoadoutRegistry.Upsert(loadout, save: true, enforceLimits: true)) { return; }
            AuthorityStateChanged?.Invoke(null);
            BroadcastSyncAll();
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Invalid loadout XML from {client.Name}: {ex.Message}", Color.Orange);
        }
    }

    private static void OnServerDeleteLoadout(NetLoadoutId data, Client client)
    {
        if (!LoadoutSettings.Enabled) { return; }
        if (!BotPermissions.CanManageBots(client)) { return; }
        if (string.IsNullOrWhiteSpace(data.LoadoutId)) { return; }
        if (LoadoutRegistry.GetAll().Count <= 1) { return; }

        if (LoadoutRegistry.Delete(data.LoadoutId, save: true))
        {
            AuthorityStateChanged?.Invoke(null);
            BroadcastSyncAll();
        }
    }

    private static void OnServerResetDefaults(NetLoadoutEmpty _, Client client)
    {
        if (!LoadoutSettings.Enabled) { return; }
        if (!BotPermissions.CanManageBots(client)) { return; }
        LoadoutRegistry.ResetToDefaults(save: true);
        AuthorityStateChanged?.Invoke(null);
        BroadcastSyncAll();
    }

    private static void OnServerToggleAssignment(NetToggleAssignment data, Client client)
    {
        if (!LoadoutSettings.Enabled) { return; }
        if (!BotPermissions.CanManageBots(client)) { return; }
        if (string.IsNullOrWhiteSpace(data.LoadoutId)) { return; }
        if (LoadoutRegistry.GetById(data.LoadoutId) == null) { return; }

        var crewManager = GameMain.GameSession?.CrewManager;
        if (crewManager == null ||
            !crewManager.GetCharacterInfos(includeReserveBench: true).Any(i => CrewHelpers.GetCharacterKey(i) == data.CharacterInfoId))
        {
            return;
        }

        LoadoutAssignments.SetAssigned(data.CharacterInfoId, data.LoadoutId, data.Assign);
        AuthorityStateChanged?.Invoke(data.CharacterInfoId);
        BroadcastSyncAll();
    }

    private static void OnServerGearUp(NetGearUp data, Client client)
    {
        if (Entity.FindEntityByID(data.CharacterEntityId) is not Character bot) { return; }
        if (!BotToggleMissionSync.ShouldAcceptServerBotOrder(client, bot, LoadoutSettings.Enabled, isCancel: false)) { return; }
        GearUpRequested?.Invoke(bot);
    }

    private static void OnServerCancelGearUp(NetGearUp data, Client client)
    {
        if (Entity.FindEntityByID(data.CharacterEntityId) is not Character bot) { return; }
        if (!BotToggleMissionSync.ShouldAcceptServerBotOrder(client, bot, LoadoutSettings.Enabled, isCancel: true)) { return; }
        GearUpCancelRequested?.Invoke(bot);
    }
#endif
}