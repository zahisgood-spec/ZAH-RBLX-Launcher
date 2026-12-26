using System.Text.Json;
using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 探索遊戲頁的資料來源(全部是不用登入的 Roblox 公開 API):
/// 熱門排行、Place ID → 遊戲資訊、縮圖與圖示。任何一支 API 失敗都只會少一部分資料,不會丟例外。
/// </summary>
public static class GameCatalog
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly Dictionary<string, GameInfo> Cache = new();
    private static readonly object Gate = new();
    private static readonly string SearchSession = Guid.NewGuid().ToString(); // 翻頁要沿用同一個工作階段

    /// <summary>抓不到即時排行時的備用清單(名稱與圖片仍會即時查詢,查不到的會自動略過)。</summary>
    private static readonly string[] Fallback =
    {
        "920587237",          // Adopt Me!
        "2753915549",         // Blox Fruits
        "4924922222",         // Brookhaven
        "142823291",          // Murder Mystery 2
        "6516141723",         // DOORS
        "286090429",          // Arsenal
        "1962086868",         // Tower of Hell
        "606849621",          // Jailbreak
        "13772394625",        // Blade Ball
        "8737899170",         // Pet Simulator 99
        "1537690962",         // Bee Swarm Simulator
        "2788229376",         // Da Hood
        "15101393044",        // Dress To Impress
        "17625359962",        // RIVALS
        "126884695634066",    // Grow a Garden
        "16732694052",        // Fisch
    };

    public static GameInfo? Cached(string placeId)
    {
        lock (Gate) return Cache.TryGetValue(placeId, out var g) ? g : null;
    }

    private static GameInfo Upsert(string placeId)
    {
        lock (Gate)
        {
            if (!Cache.TryGetValue(placeId, out var g)) Cache[placeId] = g = new GameInfo { PlaceId = placeId };
            return g;
        }
    }

    // ---------- 對外 ----------
    /// <summary>熱門遊戲。Live = true 代表是 Roblox 即時排行;false 代表用的是備用清單。</summary>
    public static async Task<(List<GameInfo> Games, bool Live)> GetPopularAsync(int count)
    {
        try
        {
            var live = await FetchExploreAsync(count);
            if (live.Count > 0)
            {
                await FillAsync(live);
                return (live, true);
            }
        }
        catch { }
        return (await ResolveAsync(Fallback.Take(count)), false);
    }

    /// <summary>Place ID → 遊戲資訊(含縮圖)。查不到的 Place ID 不會出現在結果裡。</summary>
    public static async Task<List<GameInfo>> ResolveAsync(IEnumerable<string> placeIds)
    {
        var sem = new SemaphoreSlim(5);
        var tasks = placeIds.Where(IsDigits).Distinct().Select(async pid =>
        {
            var info = Upsert(pid);
            if (info.UniverseId == 0)
            {
                await sem.WaitAsync();
                try { info.UniverseId = await UniverseOfAsync(pid); }
                catch { }
                finally { sem.Release(); }
            }
            return info;
        }).ToList();

        var all = await Task.WhenAll(tasks);
        // 查不到的 Place ID(打到一半的數字、不存在的遊戲)不要永遠留在快取裡
        lock (Gate)
            foreach (var bad in all.Where(i => i.UniverseId == 0 && i.Name.Length == 0))
                Cache.Remove(bad.PlaceId);
        var ok = all.Where(i => i.UniverseId > 0).ToList();
        await FillAsync(ok.Where(i => i.ThumbUrl == null || i.Name.Length == 0).ToList());
        return ok;
    }

    // ---------- 搜尋全站遊戲 ----------
    /// <summary>
    /// 用名稱搜尋 Roblox 全站的遊戲(跟官網搜尋框同一支未公開 API)。
    /// pageToken 傳上一次回傳的 Next 就能載入下一頁;Next 為 null 代表沒有更多了。
    /// </summary>
    public static async Task<(List<GameInfo> Games, string? Next)> SearchAsync(
        string query, string? pageToken, CancellationToken cancel = default)
    {
        string url = "https://apis.roblox.com/search-api/omni-search?searchQuery=" + Uri.EscapeDataString(query)
            + "&sessionId=" + SearchSession + "&pageType=all";
        if (!string.IsNullOrEmpty(pageToken)) url += "&pageToken=" + Uri.EscapeDataString(pageToken);

        var raw = new List<(long Universe, long Place, string Name, long Playing, long Up, long Down)>();
        string? next = null;
        using (var doc = await GetAsync(url, cancel))
        {
            var root = doc.RootElement;
            string tok = Str(root, "nextPageToken");
            if (tok.Length > 0) next = tok;

            if (root.TryGetProperty("searchResults", out var groups) && groups.ValueKind == JsonValueKind.Array)
            {
                foreach (var group in groups.EnumerateArray())
                {
                    string gt = Str(group, "contentGroupType");
                    if (gt.Length > 0 && !gt.Equals("Game", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!group.TryGetProperty("contents", out var items) || items.ValueKind != JsonValueKind.Array) continue;

                    foreach (var it in items.EnumerateArray())
                    {
                        string ctype = Str(it, "contentType");
                        if (ctype.Length > 0 && !ctype.Equals("Game", StringComparison.OrdinalIgnoreCase)) continue;
                        if (it.TryGetProperty("isSponsored", out var sp) && sp.ValueKind == JsonValueKind.True) continue; // 廣告不要

                        long universe = Num(it, "universeId");
                        if (universe <= 0) universe = Num(it, "contentId");
                        long place = Num(it, "rootPlaceId");
                        if (universe <= 0 && place <= 0) continue;
                        raw.Add((universe, place, Str(it, "name"), Num(it, "playerCount"),
                                 Num(it, "totalUpVotes"), Num(it, "totalDownVotes")));
                    }
                }
            }
        }

        // 有些結果沒附 rootPlaceId,用 universeId 向遊戲 API 補
        var missing = raw.Where(r => r.Place <= 0 && r.Universe > 0).Select(r => r.Universe).Distinct().ToList();
        var placeOf = new Dictionary<long, long>();
        foreach (var chunk in missing.Chunk(50))
        {
            try
            {
                using var d = await GetAsync($"https://games.roblox.com/v1/games?universeIds={string.Join(",", chunk)}", cancel);
                foreach (var e in d.RootElement.GetProperty("data").EnumerateArray())
                {
                    long rp = Num(e, "rootPlaceId");
                    if (rp > 0) placeOf[Num(e, "id")] = rp;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        var list = new List<GameInfo>();
        foreach (var r in raw)
        {
            long place = r.Place > 0 ? r.Place : placeOf.GetValueOrDefault(r.Universe);
            if (place <= 0) continue;
            var info = Upsert(place.ToString());
            if (r.Universe > 0) info.UniverseId = r.Universe;
            if (r.Name.Length > 0) info.Name = r.Name;
            if (r.Playing > 0) info.Playing = r.Playing;
            if (r.Up + r.Down > 0) { info.Up = r.Up; info.Down = r.Down; }
            if (list.All(x => x.PlaceId != info.PlaceId)) list.Add(info);
        }

        cancel.ThrowIfCancellationRequested();
        await FillAsync(list); // 補縮圖、圖示、最新人數(任何一項失敗都只是少一部分資料)
        return (list, next);
    }

    // ---------- 熱門排行 ----------
    private static async Task<List<GameInfo>> FetchExploreAsync(int count)
    {
        var result = new List<GameInfo>();
        string url = $"https://apis.roblox.com/explore-api/v1/get-sorts?sessionId={Guid.NewGuid()}&device=computer&country=all";
        using var doc = await GetAsync(url);
        if (!doc.RootElement.TryGetProperty("sorts", out var sorts) || sorts.ValueKind != JsonValueKind.Array) return result;

        // 優先挑「線上人數」那一類排行;沒有就用第一個有遊戲的排行
        JsonElement? pick = null;
        foreach (var s in sorts.EnumerateArray())
        {
            if (!s.TryGetProperty("games", out var g) || g.ValueKind != JsonValueKind.Array || g.GetArrayLength() == 0) continue;
            string id = Str(s, "sortId");
            if (id.Contains("top-playing", StringComparison.OrdinalIgnoreCase)) { pick = s; break; }
            pick ??= s;
        }
        if (pick is not { } chosen) return result;

        foreach (var g in chosen.GetProperty("games").EnumerateArray())
        {
            long place = Num(g, "rootPlaceId");
            if (place <= 0) continue;
            var info = Upsert(place.ToString());
            long universe = Num(g, "universeId");
            if (universe > 0) info.UniverseId = universe;
            string name = Str(g, "name");
            if (name.Length > 0) info.Name = name;
            info.Playing = Num(g, "playerCount");
            info.Up = Num(g, "totalUpVotes");
            info.Down = Num(g, "totalDownVotes");
            if (result.All(r => r.PlaceId != info.PlaceId)) result.Add(info);
            if (result.Count >= count) break;
        }
        return result;
    }

    // ---------- 補齊資訊 ----------
    private static async Task FillAsync(List<GameInfo> list)
    {
        var uids = list.Where(g => g.UniverseId > 0).Select(g => g.UniverseId).Distinct().ToList();
        if (uids.Count == 0) return;
        var byUniverse = list.Where(g => g.UniverseId > 0).ToLookup(g => g.UniverseId);

        foreach (var chunk in uids.Chunk(50))
        {
            string ids = string.Join(",", chunk);
            await Task.WhenAll(
                SafeAsync(async () =>
                {
                    using var d = await GetAsync($"https://games.roblox.com/v1/games?universeIds={ids}");
                    foreach (var e in d.RootElement.GetProperty("data").EnumerateArray())
                        foreach (var g in byUniverse[Num(e, "id")])
                        {
                            string name = Str(e, "name");
                            if (name.Length > 0) g.Name = name;
                            g.Playing = Num(e, "playing");
                        }
                }),
                SafeAsync(async () =>
                {
                    using var d = await GetAsync($"https://games.roblox.com/v1/games/votes?universeIds={ids}");
                    foreach (var e in d.RootElement.GetProperty("data").EnumerateArray())
                        foreach (var g in byUniverse[Num(e, "id")])
                        {
                            g.Up = Num(e, "upVotes");
                            g.Down = Num(e, "downVotes");
                        }
                }),
                SafeAsync(async () =>
                {
                    using var d = await GetAsync(
                        $"https://thumbnails.roblox.com/v1/games/multiget/thumbnails?universeIds={ids}&countPerUniverse=1&defaults=true&size=768x432&format=Png&isCircular=false");
                    foreach (var e in d.RootElement.GetProperty("data").EnumerateArray())
                    {
                        if (!e.TryGetProperty("thumbnails", out var th) || th.ValueKind != JsonValueKind.Array) continue;
                        foreach (var t in th.EnumerateArray())
                        {
                            if (Str(t, "state") != "Completed") continue;
                            string u = Str(t, "imageUrl");
                            if (u.Length == 0) continue;
                            foreach (var g in byUniverse[Num(e, "universeId")]) g.ThumbUrl = u;
                            break;
                        }
                    }
                }),
                SafeAsync(async () =>
                {
                    using var d = await GetAsync(
                        $"https://thumbnails.roblox.com/v1/games/icons?universeIds={ids}&returnPolicy=PlaceHolder&size=128x128&format=Png&isCircular=false");
                    foreach (var e in d.RootElement.GetProperty("data").EnumerateArray())
                    {
                        if (Str(e, "state") != "Completed") continue;
                        string u = Str(e, "imageUrl");
                        if (u.Length == 0) continue;
                        foreach (var g in byUniverse[Num(e, "targetId")]) g.IconUrl = u;
                    }
                }));
        }
    }

    private static async Task<long> UniverseOfAsync(string placeId)
    {
        using var d = await GetAsync($"https://apis.roblox.com/universes/v1/places/{placeId}/universe");
        return Num(d.RootElement, "universeId");
    }

    // ---------- 小工具 ----------
    private static async Task SafeAsync(Func<Task> work)
    {
        try { await work(); } catch { }
    }

    private static async Task<JsonDocument> GetAsync(string url, CancellationToken cancel = default)
    {
        // 限流(429)、伺服器錯誤、逾時、斷線通常是暫時的:最多試 3 次
        for (int attempt = 1; ; attempt++)
        {
            var wait = TimeSpan.FromSeconds(attempt * 1.5);
            try
            {
                using var res = await Http.GetAsync(url, cancel);
                int code = (int)res.StatusCode;
                if (attempt < 3 && (code == 429 || code >= 500))
                {
                    if (res.Headers.RetryAfter?.Delta is { } after && after > wait)
                        wait = after < TimeSpan.FromSeconds(10) ? after : TimeSpan.FromSeconds(10);
                }
                else
                {
                    res.EnsureSuccessStatusCode();
                    return JsonDocument.Parse(await res.Content.ReadAsStringAsync(cancel));
                }
            }
            catch (HttpRequestException ex) when (attempt < 3 && ex.StatusCode == null) { }
            catch (OperationCanceledException) when (attempt < 3 && !cancel.IsCancellationRequested) { } // 逾時
            await Task.Delay(wait, cancel);
        }
    }

    private static bool IsDigits(string s) => s.Length > 0 && s.All(c => c is >= '0' and <= '9');

    private static long Num(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return 0;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n)) return n;
        if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out long s)) return s;
        return 0;
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";
}
