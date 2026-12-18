using System.Text.RegularExpressions;
using System.Web;

namespace RobloxMultiLauncher.Services;

public record ParsedLink(string PlaceId, string LinkCode, string? ShareCode);

public static class LinkParser
{
    private static readonly Regex Safe = new("^[A-Za-z0-9_\\-]{1,64}$");

    /// <summary>
    /// 支援兩種連結:
    /// 1. https://www.roblox.com/games/123/名稱?privateServerLinkCode=XXXX
    /// 2. https://www.roblox.com/share?code=XXXX&amp;type=Server(需再向 Roblox 解析)
    /// </summary>
    public static bool TryParse(string input, out ParsedLink? result)
    {
        result = null;
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var uri)) return false;
        // 必須是 roblox.com 本身或它的子網域(避免 evilroblox.com 這種假網域混進來)
        string host = uri.Host;
        if (!host.Equals("roblox.com", StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith(".roblox.com", StringComparison.OrdinalIgnoreCase)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return false;

        var q = HttpUtility.ParseQueryString(uri.Query);

        string? link = q["privateServerLinkCode"];
        if (!string.IsNullOrEmpty(link))
        {
            var m = Regex.Match(uri.AbsolutePath, @"/games/(\d+)");
            if (!m.Success || !Safe.IsMatch(link)) return false;
            result = new ParsedLink(m.Groups[1].Value, link, null);
            return true;
        }

        string? code = q["code"];
        if (uri.AbsolutePath.TrimEnd('/').EndsWith("/share", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(code) && Safe.IsMatch(code))
        {
            result = new ParsedLink("", "", code);
            return true;
        }
        return false;
    }
}
