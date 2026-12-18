using System.Text;
using System.Text.Json;

namespace RobloxMultiLauncher.Services;

/// <summary>不需要登入的 Roblox 公開 API:查玩家、頭像、遊戲名稱。</summary>
public static class RobloxPublicApi
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private static async Task<JsonDocument> PostAsync(string url, object body)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        using var res = await Http.SendAsync(req);
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync());
    }

    private static async Task<JsonDocument> GetAsync(string url)
    {
        using var res = await Http.GetAsync(url);
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync());
    }

    /// <summary>玩家名稱 → UserId(不分大小寫)。</summary>
    public static async Task<Dictionary<string, long>> GetIdsByNamesAsync(IEnumerable<string> names)
    {
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var list = names.Distinct().ToList();
        if (list.Count == 0) return result;
        using var doc = await PostAsync("https://users.roblox.com/v1/usernames/users",
            new { usernames = list, excludeBannedUsers = false });
        foreach (var u in doc.RootElement.GetProperty("data").EnumerateArray())
            result[u.GetProperty("requestedUsername").GetString() ?? ""] = u.GetProperty("id").GetInt64();
        return result;
    }

    /// <summary>UserId → (名稱, 顯示名稱)。</summary>
    public static async Task<Dictionary<long, (string Name, string Display)>> GetUsersByIdsAsync(IEnumerable<long> ids)
    {
        var result = new Dictionary<long, (string, string)>();
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return result;
        using var doc = await PostAsync("https://users.roblox.com/v1/users",
            new { userIds = list, excludeBannedUsers = false });
        foreach (var u in doc.RootElement.GetProperty("data").EnumerateArray())
            result[u.GetProperty("id").GetInt64()] =
                (u.GetProperty("name").GetString() ?? "", u.GetProperty("displayName").GetString() ?? "");
        return result;
    }

    /// <summary>UserId → 頭像圖片網址。</summary>
    public static async Task<Dictionary<long, string>> GetHeadshotsAsync(IEnumerable<long> ids)
    {
        var result = new Dictionary<long, string>();
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return result;
        using var doc = await GetAsync(
            "https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds=" + string.Join(",", list)
            + "&size=150x150&format=Png&isCircular=false");
        foreach (var t in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            if (t.GetProperty("state").GetString() != "Completed") continue;
            string? url = t.GetProperty("imageUrl").GetString();
            if (!string.IsNullOrEmpty(url)) result[t.GetProperty("targetId").GetInt64()] = url;
        }
        return result;
    }

    /// <summary>Place ID → 遊戲名稱;查不到回傳 null。</summary>
    public static async Task<string?> GetGameNameAsync(string placeId)
    {
        try
        {
            using var u = await GetAsync($"https://apis.roblox.com/universes/v1/places/{placeId}/universe");
            long universeId = u.RootElement.GetProperty("universeId").GetInt64();
            using var g = await GetAsync($"https://games.roblox.com/v1/games?universeIds={universeId}");
            foreach (var item in g.RootElement.GetProperty("data").EnumerateArray())
                return item.GetProperty("name").GetString();
        }
        catch { }
        return null;
    }
}
