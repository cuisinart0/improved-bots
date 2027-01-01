#if DEBUG
#if CLIENT
using System.Globalization;
using System.Text;
using System.Text.Json;
using Barotrauma;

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
#endif
#endif