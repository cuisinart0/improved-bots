using System.Globalization;
using System.Xml.Linq;
#if SERVER
using ImprovedBots.Common;
#endif
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Core.Common;
using Barotrauma;
#if SERVER
using Barotrauma.Networking;
#endif
using Microsoft.Xna.Framework;

namespace ImprovedBots.AutoBuild;

[NetworkSerialize]
public readonly record struct NetAutoBuildSyncAll(string ConfigXml, string PresetsXml) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetAutoBuildSyncStatus(string StatusXml) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetAutoBuildConfig(string ConfigXml) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetAutoBuildPreset(string PresetXml) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetAutoBuildId(string PresetId) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetAutoBuildActiveBots(string ActiveBotIdsCsv) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct NetAutoBuildCancelBotJob(ushort CharacterEntityId) : INetSerializableStruct;

public sealed record AutoBuildEntryStatusSnapshot(
    string PrefabId,
    int StorageCount,
    int EquippedCount,
    string? BestBuilderName,
    QualityDistribution? BestBuilderQuality,
    string? BestDeconstructorName,
    AutoBuildStatusCode Status,
    string? StatusArg,
    int BatchAmount,
    uint RecipeHash = 0)
{
    public string EntryKey => AutoBuildEntry.BuildEntryKey(PrefabId, RecipeHash);
}

/// <summary>
/// Server-authoritative networking for Auto-build active list, global presets, and live UI status snapshots.
/// </summary>
public static class AutoBuildNetworking
{
    private static readonly object StatusLock = new();
    private static readonly List<AutoBuildEntryStatusSnapshot> LatestStatuses = [];
    private static readonly object ClientActiveBotsLock = new();
    private static readonly HashSet<ushort> ClientActiveBotIds = [];
#if SERVER
    private static string _lastStatusXml = string.Empty;
#endif
    private static bool _initialized;

    public static event Action? AuthorityConfigChanged;
    public static event Action? StatusUpdated;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        var net = Plugin.GameNetwork;

#if CLIENT
        net.RegisterHandler<PluginNetHeader, NetAutoBuildSyncAll>(PluginNetHeader.AutoBuildSyncAll, OnClientReceiveSyncAll);
        net.RegisterHandler<PluginNetHeader, NetAutoBuildSyncStatus>(PluginNetHeader.AutoBuildSyncStatus, OnClientReceiveSyncStatus);
        net.RegisterHandler<PluginNetHeader, NetAutoBuildActiveBots>(PluginNetHeader.AutoBuildSyncActiveBots, OnClientReceiveActiveBots);
#elif SERVER
        net.RegisterHandler<PluginNetHeader, NetAutoBuildConfig>(PluginNetHeader.AutoBuildClientUpdateConfig, OnServerUpdateConfig);
        net.RegisterHandler<PluginNetHeader, NetAutoBuildPreset>(PluginNetHeader.AutoBuildClientUpsertPreset, OnServerUpsertPreset);
        net.RegisterHandler<PluginNetHeader, NetAutoBuildId>(PluginNetHeader.AutoBuildClientDeletePreset, OnServerDeletePreset);
        net.RegisterHandler<PluginNetHeader, NetAutoBuildId>(PluginNetHeader.AutoBuildClientLoadPreset, OnServerLoadPreset);
        net.RegisterHandler<PluginNetHeader, NetAutoBuildCancelBotJob>(PluginNetHeader.AutoBuildClientCancelBotJob, OnServerCancelBotJob);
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

        lock (StatusLock)
        {
            LatestStatuses.Clear();
#if SERVER
            _lastStatusXml = string.Empty;
#endif
        }
        lock (ClientActiveBotsLock)
        {
            ClientActiveBotIds.Clear();
        }

        AuthorityConfigChanged = null;
        StatusUpdated = null;
    }

    public static bool IsClientBotBuilding(ushort botId)
    {
        if (botId == 0) { return false; }
        lock (ClientActiveBotsLock)
        {
            return ClientActiveBotIds.Contains(botId);
        }
    }

    public static void ApplyClientSyncedActiveBots(IEnumerable<ushort>? botIds)
    {
        lock (ClientActiveBotsLock)
        {
            ClientActiveBotIds.Clear();
            if (botIds == null) { return; }
            foreach (var id in botIds)
            {
                if (id != 0)
                {
                    ClientActiveBotIds.Add(id);
                }
            }
        }
    }

    internal static string FormatBotIdsCsv(IEnumerable<ushort>? activeBotIds) =>
        BotIdCsv.FormatIds(activeBotIds);

    internal static List<ushort> ParseBotIdsCsv(string? csv) =>
        BotIdCsv.ParseIds(csv);

    public static void RequestCancelBotJob(Character bot)
    {
        if (bot == null || bot.Removed) { return; }
        if (GameMain.IsSingleplayer)
        {
            AutoBuildCoordinator.CancelJobForBot(bot);
            return;
        }

#if CLIENT
        Plugin.GameNetwork.Send(PluginNetHeader.AutoBuildClientCancelBotJob, new NetAutoBuildCancelBotJob(bot.ID));
#elif SERVER
        AutoBuildCoordinator.CancelJobForBot(bot);
#endif
    }

    public static IReadOnlyList<AutoBuildEntryStatusSnapshot> GetLatestStatuses()
    {
        lock (StatusLock)
        {
            return [.. LatestStatuses];
        }
    }

    public static void ResetClientSession()
    {
        lock (StatusLock)
        {
            LatestStatuses.Clear();
#if SERVER
            _lastStatusXml = string.Empty;
#endif
        }
        lock (ClientActiveBotsLock)
        {
            ClientActiveBotIds.Clear();
        }
        StatusUpdated?.Invoke();
    }

    public static void RequestUpdateConfig(AutoBuildConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (GameMain.IsSingleplayer)
        {
            if (AutoBuildRegistry.SetConfig(config, enforceLimits: true))
            {
                AuthorityConfigChanged?.Invoke();
            }
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        string xml = AutoBuildXmlSerializer.ConfigToXml(config).ToString(SaveOptions.DisableFormatting);
        if (SyncPayloadLimits.ExceedsXmlLimit(xml)) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.AutoBuildClientUpdateConfig, new NetAutoBuildConfig(xml));
#elif SERVER
        if (!AutoBuildRegistry.SetConfig(config, enforceLimits: true)) { return; }
        AuthorityConfigChanged?.Invoke();
        BroadcastSyncAll();
#endif
    }

    public static void RequestUpsertPreset(AutoBuildPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (GameMain.IsSingleplayer)
        {
            AutoBuildRegistry.UpsertPreset(preset, save: true, enforceLimits: true);
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        string xml = AutoBuildXmlSerializer.PresetToXml(preset).ToString(SaveOptions.DisableFormatting);
        if (SyncPayloadLimits.ExceedsXmlLimit(xml)) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.AutoBuildClientUpsertPreset, new NetAutoBuildPreset(xml));
#elif SERVER
        if (!AutoBuildRegistry.UpsertPreset(preset, save: true, enforceLimits: true)) { return; }
        BroadcastSyncAll();
#endif
    }

    public static void RequestDeletePreset(string presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId)) { return; }
        if (GameMain.IsSingleplayer)
        {
            AutoBuildRegistry.DeletePreset(presetId, save: true);
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.AutoBuildClientDeletePreset, new NetAutoBuildId(presetId));
#elif SERVER
        if (AutoBuildRegistry.DeletePreset(presetId, save: true))
        {
            BroadcastSyncAll();
        }
#endif
    }

    public static void RequestLoadPreset(string presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId)) { return; }
        if (GameMain.IsSingleplayer)
        {
            if (AutoBuildRegistry.LoadPresetIntoActive(presetId))
            {
                AuthorityConfigChanged?.Invoke();
            }
            return;
        }

#if CLIENT
        if (!BotPermissions.CanLocalClientManageBots()) { return; }
        Plugin.GameNetwork.Send(PluginNetHeader.AutoBuildClientLoadPreset, new NetAutoBuildId(presetId));
#elif SERVER
        if (AutoBuildRegistry.LoadPresetIntoActive(presetId))
        {
            AuthorityConfigChanged?.Invoke();
            BroadcastSyncAll();
        }
#endif
    }

    public static void PublishStatusSnapshots(IReadOnlyList<AutoBuildEntryStatus> statuses)
    {
        bool changed;
#if SERVER
        string? statusXml = null;
#endif

        lock (StatusLock)
        {
            changed = !AreStatusesEqual(LatestStatuses, statuses);
            if (!changed)
            {
                return;
            }

            LatestStatuses.Clear();
            for (int i = 0; i < statuses.Count; i++)
            {
                var s = statuses[i];
                LatestStatuses.Add(new AutoBuildEntryStatusSnapshot(
                    s.PrefabId,
                    s.StorageCount,
                    s.EquippedCount,
                    s.BestBuilderName,
                    s.BestBuilderQuality,
                    s.BestDeconstructorName,
                    s.Status,
                    s.StatusArg,
                    s.BatchAmount,
                    s.RecipeHash));
            }

#if SERVER
            statusXml = SerializeStatusesToXml(LatestStatuses);
            _lastStatusXml = statusXml;
#endif
        }

        StatusUpdated?.Invoke();
#if SERVER
        if (GameMain.Server != null && statusXml != null && !SyncPayloadLimits.ExceedsXmlLimit(statusXml))
        {
            Plugin.GameNetwork.Broadcast(PluginNetHeader.AutoBuildSyncStatus, new NetAutoBuildSyncStatus(statusXml));
        }
#endif
    }

    private static bool AreStatusesEqual(
        List<AutoBuildEntryStatusSnapshot> existing,
        IReadOnlyList<AutoBuildEntryStatus> incoming)
    {
        if (existing.Count != incoming.Count) { return false; }

        for (int i = 0; i < existing.Count; i++)
        {
            var a = existing[i];
            var b = incoming[i];
            if (a.StorageCount != b.StorageCount ||
                a.EquippedCount != b.EquippedCount ||
                a.Status != b.Status ||
                a.BatchAmount != b.BatchAmount ||
                a.RecipeHash != b.RecipeHash ||
                a.BestBuilderQuality != b.BestBuilderQuality ||
                !string.Equals(a.PrefabId, b.PrefabId, StringComparison.Ordinal) ||
                !string.Equals(a.BestBuilderName, b.BestBuilderName, StringComparison.Ordinal) ||
                !string.Equals(a.BestDeconstructorName, b.BestDeconstructorName, StringComparison.Ordinal) ||
                !string.Equals(a.StatusArg, b.StatusArg, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

#if CLIENT
    private static void OnClientReceiveSyncAll(NetAutoBuildSyncAll data)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            if (SyncPayloadLimits.ExceedsXmlLimit(data.ConfigXml) || SyncPayloadLimits.ExceedsXmlLimit(data.PresetsXml))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(data.ConfigXml))
            {
                var config = AutoBuildXmlSerializer.ConfigFromXml(XElement.Parse(data.ConfigXml));
                AutoBuildRegistry.SetConfig(config, enforceLimits: true);
            }

            if (!string.IsNullOrWhiteSpace(data.PresetsXml))
            {
                var presets = AutoBuildXmlSerializer.PresetsFromXml(XElement.Parse(data.PresetsXml));
                AutoBuildRegistry.ReplaceAllPresets(presets, save: false, enforceLimits: true);
            }
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read auto-build sync packet: {ex.Message}", Color.Red);
        }
    }

    private static void OnClientReceiveSyncStatus(NetAutoBuildSyncStatus data)
    {
        if (GameMain.IsSingleplayer || string.IsNullOrWhiteSpace(data.StatusXml) || SyncPayloadLimits.ExceedsXmlLimit(data.StatusXml)) { return; }
        try
        {
            var parsed = DeserializeStatusesFromXml(XElement.Parse(data.StatusXml));
            lock (StatusLock)
            {
                LatestStatuses.Clear();
                LatestStatuses.AddRange(parsed);
            }
            StatusUpdated?.Invoke();
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read auto-build status packet: {ex.Message}", Color.Orange);
        }
    }

    private static void OnClientReceiveActiveBots(NetAutoBuildActiveBots data)
    {
        if (GameMain.IsSingleplayer) { return; }
        ApplyClientSyncedActiveBots(ParseBotIdsCsv(data.ActiveBotIdsCsv));
    }
#elif SERVER
    public static void BroadcastSyncAll()
    {
        if (GameMain.Server == null) { return; }
        if (!TryBuildSyncPacket(out var packet)) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.AutoBuildSyncAll, packet);
    }

    public static void BroadcastActiveBots(IEnumerable<ushort> activeBotIds) =>
        BroadcastActiveBotsCsv(FormatBotIdsCsv(activeBotIds));

    public static void BroadcastActiveBotsCsv(string csv)
    {
        if (GameMain.Server == null) { return; }
        Plugin.GameNetwork.Broadcast(PluginNetHeader.AutoBuildSyncActiveBots, new NetAutoBuildActiveBots(csv ?? string.Empty));
    }

    private static void OnClientJoinedRound(Client client)
    {
        if (client == null || GameMain.Server == null) { return; }
        if (TryBuildSyncPacket(out var packet))
        {
            Plugin.GameNetwork.SendToClient(client, PluginNetHeader.AutoBuildSyncAll, packet);
        }

        string statusXml;
        lock (StatusLock)
        {
            statusXml = string.IsNullOrWhiteSpace(_lastStatusXml)
                ? SerializeStatusesToXml([.. LatestStatuses])
                : _lastStatusXml;
        }
        if (!SyncPayloadLimits.ExceedsXmlLimit(statusXml))
        {
            Plugin.GameNetwork.SendToClient(client, PluginNetHeader.AutoBuildSyncStatus, new NetAutoBuildSyncStatus(statusXml));
        }
        string activeCsv = FormatBotIdsCsv(AutoBuildCoordinator.GetActiveBotIds());
        Plugin.GameNetwork.SendToClient(client, PluginNetHeader.AutoBuildSyncActiveBots, new NetAutoBuildActiveBots(activeCsv));
    }

    private static bool TryBuildSyncPacket(out NetAutoBuildSyncAll packet)
    {
        string configXml = AutoBuildRegistry.SerializeConfigToXmlString();
        string presetsXml = AutoBuildRegistry.SerializePresetsToXmlString();
        packet = new(configXml, presetsXml);
        if (SyncPayloadLimits.ExceedsXmlLimit(configXml) || SyncPayloadLimits.ExceedsXmlLimit(presetsXml))
        {
            Plugin.DebugConsole.NewMessage("[ImprovedBots] Skipped oversized Auto-Build sync payload.", Color.Orange);
            return false;
        }

        return true;
    }

    private static bool CanEdit(Client client) => BotPermissions.CanManageBots(client);

    private static void OnServerUpdateConfig(NetAutoBuildConfig data, Client client)
    {
        if (!AutoBuildSettings.Enabled) { return; }
        if (!CanEdit(client)) { return; }
        if (string.IsNullOrWhiteSpace(data.ConfigXml) || SyncPayloadLimits.ExceedsXmlLimit(data.ConfigXml)) { return; }

        try
        {
            var config = AutoBuildXmlSerializer.ConfigFromXml(XElement.Parse(data.ConfigXml));
            if (!AutoBuildRegistry.SetConfig(config, enforceLimits: true)) { return; }
            AuthorityConfigChanged?.Invoke();
            BroadcastSyncAll();
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Invalid auto-build config XML from {client.Name}: {ex.Message}", Color.Orange);
        }
    }

    private static void OnServerUpsertPreset(NetAutoBuildPreset data, Client client)
    {
        if (!AutoBuildSettings.Enabled) { return; }
        if (!CanEdit(client)) { return; }
        if (string.IsNullOrWhiteSpace(data.PresetXml) || SyncPayloadLimits.ExceedsXmlLimit(data.PresetXml)) { return; }

        try
        {
            var preset = AutoBuildXmlSerializer.PresetFromXml(XElement.Parse(data.PresetXml));
            if (preset == null) { return; }
            if (!AutoBuildRegistry.UpsertPreset(preset, save: true, enforceLimits: true)) { return; }
            BroadcastSyncAll();
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Invalid auto-build preset XML from {client.Name}: {ex.Message}", Color.Orange);
        }
    }

    private static void OnServerDeletePreset(NetAutoBuildId data, Client client)
    {
        if (!AutoBuildSettings.Enabled) { return; }
        if (!CanEdit(client) || string.IsNullOrWhiteSpace(data.PresetId)) { return; }
        if (AutoBuildRegistry.DeletePreset(data.PresetId, save: true))
        {
            BroadcastSyncAll();
        }
    }

    private static void OnServerLoadPreset(NetAutoBuildId data, Client client)
    {
        if (!AutoBuildSettings.Enabled) { return; }
        if (!CanEdit(client) || string.IsNullOrWhiteSpace(data.PresetId)) { return; }
        if (AutoBuildRegistry.LoadPresetIntoActive(data.PresetId))
        {
            AuthorityConfigChanged?.Invoke();
            BroadcastSyncAll();
        }
    }

    private static void OnServerCancelBotJob(NetAutoBuildCancelBotJob data, Client client)
    {
        if (Entity.FindEntityByID(data.CharacterEntityId) is not Character bot) { return; }
        if (!BotToggleMissionSync.ShouldAcceptServerBotOrder(client, bot, AutoBuildSettings.Enabled, isCancel: true)) { return; }
        AutoBuildCoordinator.CancelJobForBot(bot);
    }
#endif

#if SERVER || DEBUG
    private static string SerializeStatusesToXml(List<AutoBuildEntryStatusSnapshot> list)
    {
        var root = new XElement("Statuses");
        for (int i = 0; i < list.Count; i++)
        {
            var s = list[i];
            var el = new XElement("S",
                new XAttribute("p", s.PrefabId),
                new XAttribute("st", s.StorageCount.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("eq", s.EquippedCount.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("c", ((int)s.Status).ToString(CultureInfo.InvariantCulture)),
                new XAttribute("b", s.BatchAmount.ToString(CultureInfo.InvariantCulture)));

            if (s.RecipeHash != 0)
            {
                el.Add(new XAttribute("rh", s.RecipeHash.ToString(CultureInfo.InvariantCulture)));
            }
            if (!string.IsNullOrEmpty(s.BestBuilderName))
            {
                el.Add(new XAttribute("bn", s.BestBuilderName));
            }
            if (!string.IsNullOrEmpty(s.BestDeconstructorName))
            {
                el.Add(new XAttribute("dn", s.BestDeconstructorName));
            }
            if (!string.IsNullOrEmpty(s.StatusArg))
            {
                el.Add(new XAttribute("a", s.StatusArg));
            }
            if (s.BestBuilderQuality.HasValue)
            {
                var q = s.BestBuilderQuality.Value;
                el.Add(new XAttribute("qs", q.SupportsQuality ? "1" : "0"));
                el.Add(new XAttribute("qd", q.IsDeterministic ? "1" : "0"));
                el.Add(new XAttribute("qmin", q.MinQuality.ToString(CultureInfo.InvariantCulture)));
                el.Add(new XAttribute("qmax", q.MaxQuality.ToString(CultureInfo.InvariantCulture)));
                el.Add(new XAttribute("q0", q.ProbQ0.ToString("G", CultureInfo.InvariantCulture)));
                el.Add(new XAttribute("q1", q.ProbQ1.ToString("G", CultureInfo.InvariantCulture)));
                el.Add(new XAttribute("q2", q.ProbQ2.ToString("G", CultureInfo.InvariantCulture)));
                el.Add(new XAttribute("q3", q.ProbQ3.ToString("G", CultureInfo.InvariantCulture)));
            }

            root.Add(el);
        }
        return root.ToString(SaveOptions.DisableFormatting);
    }
#endif

#if CLIENT || DEBUG
    private static int ParseIntOrDefault(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result) ? result : 0;

    private static float ParseFloatOrDefault(string? value) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result) ? result : 0f;

    private static List<AutoBuildEntryStatusSnapshot> DeserializeStatusesFromXml(XElement root)
    {
        var list = new List<AutoBuildEntryStatusSnapshot>();
        foreach (var el in root.Elements("S"))
        {
            string prefabId = el.Attribute("p")?.Value ?? string.Empty;
            int st = ParseIntOrDefault(el.Attribute("st")?.Value);
            int eq = ParseIntOrDefault(el.Attribute("eq")?.Value);
            int code = ParseIntOrDefault(el.Attribute("c")?.Value);
            int batch = ParseIntOrDefault(el.Attribute("b")?.Value);

            QualityDistribution? dist = null;
            if (el.Attribute("qs") != null)
            {
                bool qs = el.Attribute("qs")?.Value == "1";
                bool qd = el.Attribute("qd")?.Value == "1";
                int qmin = ParseIntOrDefault(el.Attribute("qmin")?.Value);
                int qmax = ParseIntOrDefault(el.Attribute("qmax")?.Value);
                float q0 = ParseFloatOrDefault(el.Attribute("q0")?.Value);
                float q1 = ParseFloatOrDefault(el.Attribute("q1")?.Value);
                float q2 = ParseFloatOrDefault(el.Attribute("q2")?.Value);
                float q3 = ParseFloatOrDefault(el.Attribute("q3")?.Value);
                dist = new QualityDistribution(qs, qd, qmin, qmax, q0, q1, q2, q3);
            }

            uint recipeHash = uint.TryParse(el.Attribute("rh")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedRh)
                ? parsedRh
                : 0;

            list.Add(new AutoBuildEntryStatusSnapshot(
                prefabId,
                st,
                eq,
                el.Attribute("bn")?.Value,
                dist,
                el.Attribute("dn")?.Value,
                (AutoBuildStatusCode)code,
                el.Attribute("a")?.Value,
                Math.Max(1, batch),
                recipeHash));
        }
        return list;
    }
#endif

#if DEBUG
    internal static string SerializeStatusesToXmlForTesting(List<AutoBuildEntryStatusSnapshot> list) =>
        SerializeStatusesToXml(list);

    internal static List<AutoBuildEntryStatusSnapshot> DeserializeStatusesFromXmlForTesting(XElement root) =>
        DeserializeStatusesFromXml(root);

    internal static bool AreStatusesEqualForTesting(
        List<AutoBuildEntryStatusSnapshot> existing,
        IReadOnlyList<AutoBuildEntryStatus> incoming) =>
        AreStatusesEqual(existing, incoming);
#endif
}