#if DEBUG
#if CLIENT
using System.Globalization;
using System.Text;
using System.Text.Json;
using Barotrauma;
using Barotrauma.Networking;

namespace ImprovedBots.Testing;

/// <summary>HTTP helpers for multiplayer-client scenarios talking to the local dedicated server DebugBridge.</summary>
internal static class MultiplayerTestSupport
{
    public const string ServerBaseUrl = "http://127.0.0.1:17778";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static Task<T> GetServerAsync<T>(string path) =>
        SendAsync<T>(HttpMethod.Get, path, body: null);

    public static Task<T> PostServerAsync<T>(string path, object? body = null) =>
        SendAsync<T>(HttpMethod.Post, path, body);

    public static bool ChatContains(string fragment)
    {
        if (string.IsNullOrWhiteSpace(fragment)) { return false; }
        foreach (string line in DebugBridge.GetRecentChatMessages())
        {
            if (line.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static Item? FindNewOutsideItem(string prefabId, HashSet<ushort> previousIds)
    {
        foreach (var item in Item.ItemList)
        {
            if (item == null || item.Removed || previousIds.Contains(item.ID)) { continue; }
            if (!string.Equals(item.Prefab.Identifier.Value, prefabId, StringComparison.OrdinalIgnoreCase)) { continue; }
            if (item.Submarine != null) { continue; }
            return item;
        }
        return null;
    }

    public static void DisconnectFromLocalServer()
    {
        GameMain.Client?.Quit();
    }

    public static void ConnectToLocalServer()
    {
        if (GameMain.Client != null) { return; }
        if (Screen.Selected != GameMain.MainMenuScreen && Screen.Selected != GameMain.ServerListScreen)
        {
            throw new InvalidOperationException("Must be in the main menu or server list to reconnect to a local server.");
        }

        if (!Endpoint.Parse("127.0.0.1:27015").TryUnwrap(out var endpoint))
        {
            throw new InvalidOperationException("Could not parse local server endpoint.");
        }

        string clientName = MultiplayerPreferences.Instance.PlayerName.FallbackNullOrEmpty("ImprovedBotsClient");
        GameMain.Client = new GameClient(clientName, endpoint, "localhost", Option<int>.None());
    }

    public static bool IsInLobby =>
        GameMain.Client != null && Screen.Selected == GameMain.NetLobbyScreen;

    public static bool IsRoundReady =>
        GameMain.Client != null &&
        GameMain.GameSession?.IsRunning == true &&
        !(GameMain.Instance?.LoadingScreenOpen ?? false);

    public static bool IsPlayerReady =>
        IsRoundReady &&
        Character.Controlled != null &&
        !Character.Controlled.Removed &&
        !Character.Controlled.IsDead &&
        BotPermissions.CanLocalClientManageBots();

    public static void JoinOngoingRound()
    {
        if (IsRoundReady || GameMain.Client == null) { return; }
        GameMain.Client.SendJoinOngoingRequest(joinButton: null);
    }

    public static Task<ServerBringPlayerResult> BringPlayerToBotAsync(ushort botId) =>
        PostServerAsync<ServerBringPlayerResult>("/bringplayer", new { id = botId });

    public static void DismissBlockingDialogs()
    {
        string cheatsTitle = TextManager.Get("CheatsEnabledTitle").Value;
        string cheatsDescription = TextManager.Get("CheatsEnabledDescription").Value;
        string permissionsTitle = TextManager.Get("PermissionsChanged").Value;
        for (int i = GUIMessageBox.MessageBoxes.Count - 1; i >= 0; i--)
        {
            if (GUIMessageBox.MessageBoxes[i] is not GUIMessageBox box) { continue; }
            if (!IsBlockingTestDialog(box, cheatsTitle, cheatsDescription, permissionsTitle)) { continue; }

            if (box.Buttons is { Count: > 0 })
            {
                box.Buttons[0].OnClicked?.Invoke(box.Buttons[0], box.Buttons[0].UserData);
            }

            box.Close();
            GUIMessageBox.MessageBoxes.Remove(box);
            box.RectTransform.Parent = null;
        }
    }

    private static bool IsBlockingTestDialog(
        GUIMessageBox box,
        string cheatsTitle,
        string cheatsDescription,
        string permissionsTitle)
    {
        if (box.UserData as string == "permissions") { return true; }

        foreach (string text in EnumerateDialogText(box))
        {
            if (TextEquals(text, cheatsTitle) ||
                TextEquals(text, cheatsDescription) ||
                TextEquals(text, permissionsTitle) ||
                text.Contains(cheatsDescription, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> EnumerateDialogText(GUIMessageBox box)
    {
        if (!string.IsNullOrWhiteSpace(box.Header?.Text?.SanitizedValue))
        {
            yield return box.Header.Text.SanitizedValue;
        }

        if (!string.IsNullOrWhiteSpace(box.Text?.Text?.SanitizedValue))
        {
            yield return box.Text.Text.SanitizedValue;
        }

        if (box.Content == null) { yield break; }

        foreach (var child in box.Content.GetAllChildren<GUITextBlock>())
        {
            string? text = child?.Text?.SanitizedValue;
            if (!string.IsNullOrWhiteSpace(text))
            {
                yield return text;
            }
        }
    }

    private static bool TextEquals(string left, string right) =>
        !string.IsNullOrWhiteSpace(left) &&
        !string.IsNullOrWhiteSpace(right) &&
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

    public static HashSet<ushort> SnapshotItemIds()
    {
        var ids = new HashSet<ushort>();
        foreach (var item in Item.ItemList)
        {
            if (item != null && !item.Removed)
            {
                ids.Add(item.ID);
            }
        }
        return ids;
    }

    private static async Task<T> SendAsync<T>(HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, ServerBaseUrl + path);
        if (body != null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Server DebugBridge {method} {path} failed ({(int)response.StatusCode}): {json}"));
        }

        var parsed = JsonSerializer.Deserialize<T>(json, JsonOptions) ?? throw new InvalidOperationException($"Server DebugBridge {method} {path} returned an empty body.");
        return parsed;
    }
}

internal sealed class ServerModState
{
    public float LootRange { get; set; }
    public bool AutoBuildEnabled { get; set; }
    public int AutoBuildEntryCount { get; set; }
    public int LoadoutCount { get; set; }
    public int TaggedLootCount { get; set; }
}

internal sealed class ServerSpawnOutsideResult
{
    public bool Queued { get; set; }
    public string Prefab { get; set; } = string.Empty;
}

internal sealed class ServerRemoveEntityResult
{
    public bool Removed { get; set; }
    public ushort Id { get; set; }
}

internal sealed class ServerHearIsolationResult
{
    public bool Isolated { get; set; }
    public ushort PlayerId { get; set; }
    public ushort BotId { get; set; }
    public bool BotCanHearPlayer { get; set; }
    public bool PlayerCanUseRadio { get; set; }
    public bool BotCanUseRadio { get; set; }
}

internal sealed class ServerHearRestoreResult
{
    public bool Restored { get; set; }
    public bool BotCanHearPlayer { get; set; }
}

internal sealed class ServerBringPlayerResult
{
    public bool Brought { get; set; }
    public ushort PlayerId { get; set; }
    public ushort BotId { get; set; }
    public bool BotCanHearPlayer { get; set; }
}
#endif
#endif