using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace RobloxMultiLauncher.Services;

/// <summary>Roblox 回 429(請求太頻繁)。</summary>
public class RateLimitException : Exception
{
    public TimeSpan RetryAfter { get; }
    public RateLimitException(TimeSpan retryAfter) : base("Roblox 暫時限流(429)") => RetryAfter = retryAfter;
}

/// <summary>Cookie 已失效,重試也沒用。</summary>
public class AuthExpiredException : Exception
{
    public AuthExpiredException() : base("Cookie 已過期,請刪除後重新登入此帳號") { }
}

public record RobloxUser(long Id, string Name, string DisplayName);

public static class RobloxAuth
{
    private const string TicketUrl = "https://auth.roblox.com/v1/authentication-ticket";
    private static readonly HttpClient Http = new(new HttpClientHandler { UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    // ---------- 全域節流:所有帳號共用,避免短時間內連續打 API ----------
    private const double MinSpacingSec = 3;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly object PenaltyLock = new();
    private static DateTime _nextAllowed = DateTime.MinValue;
    private static readonly ConcurrentDictionary<string, string> CsrfCache = new();

    private static async Task WaitTurnAsync()
    {
        await Gate.WaitAsync();
        try
        {
            TimeSpan wait;
            lock (PenaltyLock) wait = _nextAllowed - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait);
            lock (PenaltyLock) _nextAllowed = DateTime.UtcNow + TimeSpan.FromSeconds(MinSpacingSec);
        }
        finally { Gate.Release(); }
    }

    private static void Penalize(TimeSpan d)
    {
        lock (PenaltyLock)
        {
            var until = DateTime.UtcNow + d;
            if (until > _nextAllowed) _nextAllowed = until;
        }
    }

    // ---------- Cookie ----------
    /// <summary>清理使用者貼上的 Cookie,並確認沒有空白或換行(避免奇怪的標頭)。</summary>
    public static string NormalizeCookie(string raw)
    {
        string c = raw.Trim().Trim('"', ';');
        const string prefix = ".ROBLOSECURITY=";
        if (c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) c = c[prefix.Length..];
        if (c.Length == 0 || c.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch)))
            throw new Exception("Cookie 格式不正確(不能有空白或換行)");
        return c;
    }

    private static HttpRequestMessage Build(HttpMethod method, string url, string cookie, string? csrf = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.TryAddWithoutValidation("Cookie", ".ROBLOSECURITY=" + cookie);
        req.Headers.TryAddWithoutValidation("Referer", "https://www.roblox.com/");
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        if (csrf != null) req.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", csrf);
        if (method == HttpMethod.Post) req.Content = new StringContent("", Encoding.UTF8, "application/json");
        return req;
    }

    /// <summary>用 Cookie 查出帳號資料,同時驗證 Cookie 是否有效。</summary>
    public static async Task<RobloxUser> GetUserAsync(string cookie)
    {
        using var res = await Http.SendAsync(Build(HttpMethod.Get, "https://users.roblox.com/v1/users/authenticated", cookie));
        int code = (int)res.StatusCode;
        if (code == 429) throw new Exception("Roblox 暫時限流,請稍後再試");
        if (code == 401 || code == 403) throw new Exception("Cookie 無效或已過期");
        if (!res.IsSuccessStatusCode) throw new Exception($"Roblox 伺服器暫時異常(HTTP {code}),請稍後再試");
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        var r = doc.RootElement;
        return new RobloxUser(
            r.GetProperty("id").GetInt64(),
            r.GetProperty("name").GetString() ?? throw new Exception("讀不到帳號名稱"),
            r.TryGetProperty("displayName", out var d) ? d.GetString() ?? "" : "");
    }

    /// <summary>把 roblox.com/share?code=… 的伺服器分享連結解析成 (PlaceId, LinkCode)。</summary>
    public static async Task<(string PlaceId, string LinkCode)> ResolveShareLinkAsync(string cookie, string code)
    {
        const string url = "https://apis.roblox.com/sharelinks/v1/resolve-link";
        string? token = null;
        for (int i = 0; i < 2; i++)
        {
            using var req = Build(HttpMethod.Post, url, cookie, token);
            req.Content = new StringContent(
                JsonSerializer.Serialize(new { linkId = code, linkType = "Server" }), Encoding.UTF8, "application/json");
            using var res = await Http.SendAsync(req);
            if ((int)res.StatusCode == 403 && res.Headers.TryGetValues("x-csrf-token", out var csrf))
            {
                token = csrf.First();
                continue;
            }
            if (!res.IsSuccessStatusCode) throw new Exception($"HTTP {(int)res.StatusCode}");
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var data = doc.RootElement.GetProperty("privateServerInviteData");
            string link = data.GetProperty("linkCode").GetString() ?? throw new Exception("回應缺少 linkCode");
            return (data.GetProperty("placeId").GetInt64().ToString(), link);
        }
        throw new Exception("驗證失敗");
    }

    /// <summary>取得一次性登入票證。429 會丟 RateLimitException,Cookie 失效會丟 AuthExpiredException。</summary>
    public static async Task<string> GetTicketAsync(string cookie)
    {
        await WaitTurnAsync();
        CsrfCache.TryGetValue(cookie, out var token); // 沿用上次的 CSRF token,少打一次請求

        for (int i = 0; i < 2; i++)
        {
            using var res = await Http.SendAsync(Build(HttpMethod.Post, TicketUrl, cookie, token));

            if ((int)res.StatusCode == 429)
            {
                var wait = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30);
                Penalize(wait); // 讓所有帳號一起等
                throw new RateLimitException(wait);
            }
            if ((int)res.StatusCode == 401) throw new AuthExpiredException();

            if (res.Headers.TryGetValues("rbx-authentication-ticket", out var ticket)) return ticket.First();
            if (res.Headers.TryGetValues("x-csrf-token", out var csrf))
            {
                token = csrf.First();
                CsrfCache[cookie] = token;
                continue; // 用新 token 再送一次
            }
            break;
        }
        throw new Exception("取得登入票證失敗");
    }
}
