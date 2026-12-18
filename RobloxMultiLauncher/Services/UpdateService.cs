using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 更新檢查:向 GitHub 查詢最新的 Release,發現比目前更新的版本就跳出通知,
/// 按「前往下載」會用瀏覽器開啟該版本的下載頁面。
/// 啟動後幾秒檢查一次,之後每 30 分鐘再檢查一次;同一個新版本每次開啟軟體只通知一次。
/// </summary>
public static class UpdateService
{
    // 你的 GitHub 倉庫(改倉庫名稱只需要改這兩行)
    public const string Owner = "zahisgood-spec";
    public const string Repo = "ZAH-RBLX-Launcher";

    private static readonly string ApiUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases/latest";
    private static readonly string FallbackPage = $"https://github.com/{Owner}/{Repo}/releases/latest";

    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

    private static readonly HttpClient Http = CreateClient();
    private static DispatcherTimer? _timer;
    private static string? _notifiedTag;   // 這次開啟軟體已經通知過的版本
    private static bool _busy;

    public sealed record CheckResult(bool Ok, bool HasUpdate, string Tag, string Url, string DownloadUrl, string Notes, string Error);

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        // GitHub API 一定要有 User-Agent
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"RobloxMultiLauncher/{AppConfig.VersionText}");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>主視窗開好之後呼叫一次:開始自動檢查(第一次稍等幾秒,不拖慢開啟速度)。</summary>
    public static void StartAuto()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = FirstDelay };
        _timer.Tick += async (_, _) =>
        {
            _timer!.Interval = Interval;   // 第一次之後改成固定間隔
            if (!UiSettings.Current.AutoCheckUpdate) return;
            await RunAsync(manual: false);
        };
        _timer.Start();
    }

    /// <summary>設定頁的「立即檢查更新」:無論有沒有新版本都會給回應。</summary>
    public static Task CheckNowAsync() => RunAsync(manual: true);

    private static async Task RunAsync(bool manual)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var r = await CheckAsync();
            if (!r.Ok)
            {
                if (manual) MessageBox.Show(Loc.T("無法連線到 GitHub 檢查更新,請確認網路連線後再試一次。"), Loc.T("檢查更新"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!r.HasUpdate)
            {
                if (manual) MessageBox.Show(Loc.T("目前已經是最新版本") + $"(v{AppConfig.VersionText})。", Loc.T("檢查更新"));
                return;
            }
            // 自動檢查:同一個版本這次只通知一次,不要每 30 分鐘一直跳
            if (!manual && string.Equals(_notifiedTag, r.Tag, StringComparison.OrdinalIgnoreCase)) return;
            _notifiedTag = r.Tag;
            Prompt(r);
        }
        catch { /* 更新檢查失敗絕不影響主程式 */ }
        finally { _busy = false; }
    }

    /// <summary>向 GitHub 查詢最新正式版(草稿與預覽版不會被當成更新)。</summary>
    public static async Task<CheckResult> CheckAsync()
    {
        try
        {
            using var resp = await Http.GetAsync(ApiUrl);
            if (!resp.IsSuccessStatusCode)
                return new CheckResult(false, false, "", "", "", "", $"HTTP {(int)resp.StatusCode}");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            string url = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? "" : "";
            string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";

            if (!TryParseTag(tag, out var latest))
                return new CheckResult(false, false, tag, url, "", notes, "無法解析版本標籤");

            // 只接受 github.com 的連結,避免開到奇怪的網址
            if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) url = FallbackPage;

            // 找出 Release 附的 zip 檔(優先挑名稱含 win-x64 的),按下載就直接下載這個檔案
            string download = "";
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                string? best = null;
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    string link = a.TryGetProperty("browser_download_url", out var d) ? d.GetString() ?? "" : "";
                    if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!link.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.Contains("win-x64", StringComparison.OrdinalIgnoreCase)) { best = link; break; }
                    best ??= link;
                }
                download = best ?? "";
            }

            bool newer = latest > AppConfig.Current;
            return new CheckResult(true, newer, tag, url, download, notes, "");
        }
        catch (Exception ex)
        {
            return new CheckResult(false, false, "", "", "", "", ex.Message);
        }
    }

    /// <summary>"v1.4.0"、"1.4"、"v1.4.0-beta" 都能解析;一律補成 主.次.修訂 三段。</summary>
    private static bool TryParseTag(string tag, out Version v)
    {
        v = new Version(0, 0, 0);
        var s = (tag ?? "").Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) s = s[..cut];
        if (!Version.TryParse(s, out var p)) return false;
        v = new Version(p.Major, p.Minor, Math.Max(p.Build, 0));
        return true;
    }

    private static void Prompt(CheckResult r)
    {
        TryParseTag(r.Tag, out var latest);
        string msg = Loc.T("發現新版本!") + "\n\n"
                   + Loc.T("目前版本") + $":v{AppConfig.VersionText}\n"
                   + Loc.T("最新版本") + $":v{latest.ToString(3)}\n";
        string notes = ShortNotes(r.Notes);
        if (notes.Length > 0) msg += "\n" + Loc.T("更新內容") + $":\n{notes}\n";
        msg += "\n" + Loc.T("要現在下載新版本嗎?");

        AudioService.Play("info");
        var pick = MessageBox.Show(msg, Loc.T("有新版本可以更新"), MessageBoxButton.YesNo, MessageBoxImage.Information,
                                   Loc.T("立即下載"), Loc.T("稍後再說"));
        // 有附 zip 就直接下載;沒有的話退回開啟 Release 頁面
        if (pick == MessageBoxResult.Yes) OpenUrl(r.DownloadUrl.Length > 0 ? r.DownloadUrl : r.Url);
    }

    /// <summary>更新說明只取前幾行,避免對話框太長。</summary>
    private static string ShortNotes(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        var lines = body.Replace("\r", "").Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("**Full Changelog", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.TrimStart('#', ' ', '*', '-'))
            .Where(l => l.Length > 0 && !l.Equals("What's Changed", StringComparison.OrdinalIgnoreCase))
            .Take(5).ToList();
        var text = string.Join("\n", lines.Select(l => "• " + (l.Length > 60 ? l[..60] + "…" : l)));
        return text;
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch
        {
            try { Clipboard.SetText(url); } catch { }
            MessageBox.Show(Loc.T("無法自動開啟瀏覽器,下載網址已複製到剪貼簿,請自己貼到瀏覽器開啟。") + "\n" + url,
                            Loc.T("檢查更新"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
