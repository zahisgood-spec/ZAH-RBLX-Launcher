using System.Text.Json;

namespace RobloxMultiLauncher.Services;

/// <summary>從 Roblox 公開伺服器列表挑一個人最少、又塞得下所有帳號的伺服器。不需要登入。</summary>
public static class ServerPicker
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public sealed record Pick(string JobId, int Playing, int Max);

    /// <summary>找不到回傳 null;網路錯誤或被限流會丟例外。</summary>
    public static async Task<Pick?> FindAsync(string placeId, int needed)
    {
        string cursor = "";
        for (int page = 0; page < 3; page++)
        {
            string url = $"https://games.roblox.com/v1/games/{placeId}/servers/Public?sortOrder=Asc&excludeFullGames=true&limit=100"
                + (cursor.Length > 0 ? "&cursor=" + Uri.EscapeDataString(cursor) : "");
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            Pick? best = null;
            foreach (var s in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                if (!s.TryGetProperty("id", out var id) || !s.TryGetProperty("playing", out var pl)
                    || !s.TryGetProperty("maxPlayers", out var mx)) continue;
                int playing = pl.GetInt32(), max = mx.GetInt32();
                // 多留一格,免得啟動途中被別人佔走;0 人的伺服器常常正在關閉,跳過
                if (playing < 1 || max - playing < needed + 1 || !Guid.TryParse(id.GetString(), out var job)) continue;
                if (best == null || playing < best.Playing) best = new(job.ToString(), playing, max);
            }
            if (best != null) return best;
            if (!doc.RootElement.TryGetProperty("nextPageCursor", out var next) || next.ValueKind != JsonValueKind.String) break;
            cursor = next.GetString() ?? "";
            if (cursor.Length == 0) break;
        }
        return null;
    }
}
