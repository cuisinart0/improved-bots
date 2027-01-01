using ImprovedBots.Core.Common;
#if SERVER
using ImprovedBots.Core.Settings;
#endif
using Barotrauma;
#if SERVER
using Barotrauma.Networking;
#endif
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Shared client active/returning bot tracking, CSV state sync, join-sync hook management,
/// and server-side command validation for toggleable outside-mission bot commands.
/// </summary>
public sealed class BotToggleMissionSync
{
    private readonly object _clientLock = new();
    private readonly HashSet<ushort> _clientActiveBots = [];
    private readonly HashSet<ushort> _clientReturningBots = [];
    private readonly HashSet<ushort> _clientOutsideBots = [];
    private readonly HashSet<ushort> _clientTrackedItems = [];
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

    public bool IsClientBotOutside(ushort botId)
    {
        lock (_clientLock)
        {
            return _clientOutsideBots.Contains(botId);
        }
    }

    public bool IsClientTrackedItem(ushort itemId)
    {
        lock (_clientLock)
        {
            return _clientTrackedItems.Contains(itemId);
        }
    }

    public void ApplyClientStatesCsv(string? csv, string logLabel) =>
        ApplyClientSync(csv, trackedItemIdsCsv: null, logLabel);

    public void ApplyClientSync(string? statesCsv, string? trackedItemIdsCsv, string logLabel)
    {
        if (GameMain.IsSingleplayer) { return; }
        try
        {
            lock (_clientLock)
            {
                BotIdCsv.ParseStates(statesCsv, _clientActiveBots, _clientReturningBots, _clientOutsideBots);
                _clientTrackedItems.Clear();
                foreach (ushort id in BotIdCsv.ParseIds(trackedItemIdsCsv))
                {
                    _clientTrackedItems.Add(id);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to read {logLabel} sync packet: {ex.Message}", Color.Red);
        }
    }

    public static void RequestToggle<TCommand>(
        Character bot,
        Character? issuer,
        bool cancel,
        PluginNetHeader clientCommandHeader,
        TCommand commandPacket,
        Action<Character, Character?, bool>? commandRequested)
        where TCommand : struct, INetSerializableStruct
    {
        if (bot == null || bot.Removed || bot.IsDead) { return; }

        if (GameMain.IsSingleplayer)
        {
            commandRequested?.Invoke(bot, issuer, cancel);
            return;
        }

#if CLIENT
        Plugin.GameNetwork.Send(clientCommandHeader, commandPacket);
#elif SERVER
        commandRequested?.Invoke(bot, issuer, cancel);
#endif
    }

    public void ResetClientSession()
    {
        lock (_clientLock)
        {
            _clientActiveBots.Clear();
            _clientReturningBots.Clear();
            _clientOutsideBots.Clear();
            _clientTrackedItems.Clear();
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

        bool senderHasCharacter = SenderHasLivingCharacter(sender);
        bool heardByTarget = !senderHasCharacter ||
            (sender.Character != null && candidate.CanHearCharacter(sender.Character));
        if (!BotOrderRules.ShouldAcceptBotOrder(
                canIssueOrder: true,
                featureEnabled,
                cancel,
                CrewHelpers.IsLivingFriendlyBot(candidate),
                senderHasCharacter,
                heardByTarget))
        {
            return false;
        }

        bot = candidate;
        return true;
    }

    public static bool SenderHasLivingCharacter(Client sender) =>
        sender.Character != null && !sender.Character.Removed && !sender.Character.IsDead;

    public static bool CanAnyAllyHearCharacter(Character speaker)
    {
        if (speaker == null || speaker.Removed) { return false; }

        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i];
            if (c != null && c != speaker && !c.Removed && !c.IsDead && c.CanHearCharacter(speaker))
            {
                return true;
            }
        }

        return false;
    }

    public static bool ShouldAcceptServerBotOrder(Client sender, Character bot, bool featureEnabled, bool isCancel)
    {
        if (bot == null || bot.Removed || bot.IsDead || !bot.IsBot) { return false; }

        bool senderHasCharacter = SenderHasLivingCharacter(sender);
        bool heardByTarget = !senderHasCharacter ||
            (sender.Character != null && bot.CanHearCharacter(sender.Character));
        return BotOrderRules.ShouldAcceptBotOrder(
            BotPermissions.CanIssueBotOrder(sender),
            featureEnabled,
            isCancel,
            CrewHelpers.IsLivingFriendlyBot(bot),
            senderHasCharacter,
            heardByTarget);
    }
#endif
}