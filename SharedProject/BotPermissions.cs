using Barotrauma;
using Barotrauma.Networking;

namespace ImprovedBots;

/// <summary>
/// Centralizes multiplayer permission checks for bot management and live bot orders.
/// </summary>
internal static class BotPermissions
{
    public const ClientPermissions RequiredPermission = ClientPermissions.ManageBotTalents;
    public const string ManageBotsRequiredKey = "improvedbots.permission.managebots.required";

    public static bool CanManageBots(Barotrauma.Networking.Client? client)
    {
        if (GameMain.IsSingleplayer) { return true; }
        if (client == null) { return false; }

#if SERVER
        return client.Connection == GameMain.Server?.OwnerConnection ||
               client.HasPermission(RequiredPermission);
#elif CLIENT
        return client.IsOwner ||
               client.HasPermission(RequiredPermission);
#else
        return client.HasPermission(RequiredPermission);
#endif
    }

    public static bool CanIssueBotOrder(Barotrauma.Networking.Client? client)
    {
        if (GameMain.IsSingleplayer) { return true; }
        if (client == null) { return false; }

        return (client.Character != null && !client.Character.IsDead) ||
               CanManageBots(client);
    }

#if CLIENT
    public static bool CanLocalClientManageBots()
    {
        if (GameMain.IsSingleplayer || GameMain.Client == null) { return true; }

        return GameMain.Client.IsServerOwner ||
               GameMain.Client.HasPermission(RequiredPermission);
    }
#endif
}
