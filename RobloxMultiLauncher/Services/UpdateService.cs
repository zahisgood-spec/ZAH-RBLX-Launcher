using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 更新檢查與自動更新:向 GitHub 查詢最新的 Release,發現新版本就詢問你;
/// 按「立即更新」後會自己下載新版 zip、關閉軟體、換上新檔,再自動重新開啟。
/// 啟動後幾秒檢查一次,之後每 30 分鐘再檢查一次;同一個新版本每次開啟軟體只通知一次。
/// 如果不是從發行版 exe 執行(例如開發中),或資料夾沒有寫入權限,會改成用瀏覽器下載。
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

    private static readonly HttpClient Http = CreateClient(TimeSpan.FromSeconds(12));
    private static readonly HttpClient DownloadHttp = CreateClient(Timeout.InfiniteTimeSpan);
    private static DispatcherTimer? _timer;
    private static string? _notifiedTag;   // 這次開啟軟體已經通知過的版本
    private static bool _busy;

    private static readonly string ErrorFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RobloxMultiLauncher", "update-error.txt");

    public sealed record CheckResult(bool Ok, bool HasUpdate, string Tag, string Url, string DownloadUrl,
                                     long Size, string Sha256, string Notes, string Error);

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var c = new HttpClient { Timeout = timeout };
        // GitHub 一定要有 User-Agent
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
            ReportLastFailure();
            if (!UiSettings.Current.AutoCheckUpdate) return;
            await RunAsync(manual: false);
        };
        _timer.Start();
    }

    /// <summary>設定頁的「立即檢查更新」:無論有沒有新版本都會給回應。</summary>
    public static Task CheckNowAsync() => RunAsync(manual: true);

    /// <summary>上一次自動更新如果沒換成功(檔案被占用、沒有寫入權限…),這次開啟時告訴使用者。</summary>
    private static void ReportLastFailure()
    {
        try
        {
            if (!File.Exists(ErrorFile)) return;
            File.Delete(ErrorFile);
            MessageBox.Show(Loc.T("上次的自動更新沒有成功(檔案可能被占用,或這個資料夾沒有寫入權限)。請到 GitHub 下載新版,手動取代舊檔。"),
                            Loc.T("檢查更新"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch { }
    }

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
            await PromptAsync(r);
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
                return new CheckResult(false, false, "", "", "", 0, "", "", $"HTTP {(int)resp.StatusCode}");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            string url = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? "" : "";
            string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";

            if (!TryParseTag(tag, out var latest))
                return new CheckResult(false, false, tag, url, "", 0, "", notes, "無法解析版本標籤");

            // 只接受 github.com 的連結,避免開到奇怪的網址
            if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) url = FallbackPage;

            // 找出 Release 附的 zip 檔(優先挑名稱含 win-x64 的)
            string download = "", sha = "";
            long size = 0;
            bool exact = false;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    string link = a.TryGetProperty("browser_download_url", out var d) ? d.GetString() ?? "" : "";
                    if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!link.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) continue;
                    bool isWin = name.Contains("win-x64", StringComparison.OrdinalIgnoreCase);
                    if (download.Length == 0 || (isWin && !exact))
                    {
                        download = link;
                        exact = isWin;
                        size = a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var z) ? z : 0;
                        string dg = a.TryGetProperty("digest", out var dgp) && dgp.ValueKind == JsonValueKind.String ? dgp.GetString() ?? "" : "";
                        sha = dg.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? dg[7..] : "";
                    }
                }
            }

            bool newer = latest > AppConfig.Current;
            return new CheckResult(true, newer, tag, url, download, size, sha, notes, "");
        }
        catch (Exception ex)
        {
            return new CheckResult(false, false, "", "", "", 0, "", "", ex.Message);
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

    // ───────────────────────── 詢問與更新 ─────────────────────────

    private static async Task PromptAsync(CheckResult r)
    {
        TryParseTag(r.Tag, out var latest);
        bool auto = CanSelfUpdate(r, out _, out _);

        string msg = Loc.T("發現新版本!") + "\n\n"
                   + Loc.T("目前版本") + $":v{AppConfig.VersionText}\n"
                   + Loc.T("最新版本") + $":v{latest.ToString(3)}\n";
        string notes = ShortNotes(r.Notes);
        if (notes.Length > 0) msg += "\n" + Loc.T("更新內容") + $":\n{notes}\n";
        if (auto)
            msg += "\n" + Loc.T("要現在自動更新嗎?軟體會下載新版,完成後自動關閉並重新開啟。")
                 + "\n" + Loc.T("已開啟的 Roblox 不會被關閉,但重新開啟後需先關閉全部 Roblox,才能繼續多開。");
        else
            msg += "\n" + Loc.T("要現在下載新版本嗎?");

        AudioService.Play("info");
        var pick = MessageBox.Show(msg, Loc.T("有新版本可以更新"), MessageBoxButton.YesNo, MessageBoxImage.Information,
                                   Loc.T(auto ? "立即更新" : "立即下載"), Loc.T("稍後再說"));
        if (pick != MessageBoxResult.Yes) return;

        if (auto) await SelfUpdateAsync(r);
        else OpenUrl(r.DownloadUrl.Length > 0 ? r.DownloadUrl : r.Url);
    }

    /// <summary>只有「從發行版 exe 執行、有 zip 可下載、資料夾可寫入」才能自動換檔。</summary>
    private static bool CanSelfUpdate(CheckResult r, out string exePath, out string appDir)
    {
        exePath = ""; appDir = "";
        try
        {
            if (r.DownloadUrl.Length == 0) return false;
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            if (!Path.GetFileName(exe).Equals("RobloxMultiLauncher.exe", StringComparison.OrdinalIgnoreCase)) return false;
            var dir = Path.GetDirectoryName(exe);
            if (string.IsNullOrEmpty(dir)) return false;
            if (dir.Contains(@"\bin\Debug", StringComparison.OrdinalIgnoreCase)) return false;   // 開發中不要覆蓋自己

            // 測試資料夾能不能寫(例如裝在需要系統管理員權限的位置就不行)
            var probe = Path.Combine(dir, ".update-probe");
            File.WriteAllText(probe, "x");
            File.Delete(probe);

            exePath = exe; appDir = dir;
            return true;
        }
        catch { return false; }
    }

    private static async Task SelfUpdateAsync(CheckResult r)
    {
        if (!CanSelfUpdate(r, out var exePath, out var appDir)) { OpenUrl(r.DownloadUrl.Length > 0 ? r.DownloadUrl : r.Url); return; }

        string work = Path.Combine(Path.GetTempPath(), "RBLX-update-" + Guid.NewGuid().ToString("N")[..8]);
        var dlg = new UpdateProgressWindow();
        bool handedOff = false;
        try
        {
            Directory.CreateDirectory(work);
            string zip = Path.Combine(work, "update.zip");
            dlg.Show();

            await DownloadAsync(r, zip, dlg);

            dlg.SetBusy(Loc.T("正在安裝…"));
            string extract = Path.Combine(work, "new");
            await Task.Run(() => System.IO.Compression.ZipFile.ExtractToDirectory(zip, extract, true));

            string? newExe = Directory.EnumerateFiles(extract, "RobloxMultiLauncher.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (newExe == null) throw new InvalidDataException("zip 內找不到 RobloxMultiLauncher.exe");
            string srcRoot = Path.GetDirectoryName(newExe)!;

            // 用背景的 PowerShell 等本程式關閉後換檔,再重新開啟。
            // 參數走環境變數、腳本走 -EncodedCommand,不用寫檔、也不怕路徑有特殊字元或執行原則限制。
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand",
                                      Convert.ToBase64String(Encoding.Unicode.GetBytes(SwapScript)) })
                psi.ArgumentList.Add(a);
            psi.Environment["RBLX_PID"] = Environment.ProcessId.ToString();
            psi.Environment["RBLX_SRC"] = srcRoot;
            psi.Environment["RBLX_DEST"] = appDir;
            psi.Environment["RBLX_EXE"] = exePath;
            psi.Environment["RBLX_WORK"] = work;
            Process.Start(psi);
            handedOff = true;

            dlg.CloseQuietly();
            try { UiSettings.Flush(); } catch { }
            Application.Current.Shutdown();
            // 保險:萬一有視窗擋著沒關掉,幾秒後強制結束,換檔腳本才能接手
            _ = Task.Run(async () => { await Task.Delay(6000); Environment.Exit(0); });
        }
        catch (OperationCanceledException)
        {
            dlg.CloseQuietly();   // 使用者按了取消,安靜結束
        }
        catch (Exception ex)
        {
            dlg.CloseQuietly();
            var again = MessageBox.Show(Loc.T("自動更新失敗") + ":" + ex.Message + "\n\n" + Loc.T("要改用瀏覽器下載新版嗎?"),
                                        Loc.T("檢查更新"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                                        Loc.T("立即下載"), Loc.T("稍後再說"));
            if (again == MessageBoxResult.Yes) OpenUrl(r.DownloadUrl.Length > 0 ? r.DownloadUrl : r.Url);
        }
        finally
        {
            if (!handedOff) { try { Directory.Delete(work, true); } catch { } }
        }
    }

    private static async Task DownloadAsync(CheckResult r, string path, UpdateProgressWindow dlg)
    {
        dlg.Cts.CancelAfter(TimeSpan.FromMinutes(30));
        var ct = dlg.Cts.Token;
        var buf = new byte[81920];
        long done = 0, total = r.Size;

        // 30 秒沒收到資料就重新連線,並從中斷處接著下載(最多試 6 次)
        for (int attempt = 1; ; attempt++)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, r.DownloadUrl);
                if (done > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(done, null);
                using var resp = await DownloadHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, stall.Token);
                resp.EnsureSuccessStatusCode();
                if (resp.StatusCode != System.Net.HttpStatusCode.PartialContent) done = 0; // 伺服器不支援續傳就從頭
                if (done == 0) total = resp.Content.Headers.ContentLength ?? r.Size;

                using var src = await resp.Content.ReadAsStreamAsync(stall.Token);
                using var dst = new FileStream(path, done > 0 ? FileMode.Append : FileMode.Create,
                                               FileAccess.Write, FileShare.None, 81920, true);
                var sw = Stopwatch.StartNew();
                long lastUi = 0;
                int n;
                while ((n = await src.ReadAsync(buf, 0, buf.Length, stall.Token)) > 0)
                {
                    stall.CancelAfter(TimeSpan.FromSeconds(30)); // 有收到資料就重新計時
                    await dst.WriteAsync(buf, 0, n, ct);
                    done += n;
                    if (sw.ElapsedMilliseconds - lastUi > 80) { lastUi = sw.ElapsedMilliseconds; dlg.Report(done, total); }
                }
                dlg.Report(done, total);
                if (total > 0 && done < total) throw new IOException("下載中途斷線");
                break;
            }
            catch (Exception ex) when (attempt < 6 && !ct.IsCancellationRequested
                                       && ex is IOException or HttpRequestException or OperationCanceledException)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }

        // 檢查檔案完整:大小一定要對;GitHub 有提供 SHA-256 時也一併比對
        if (r.Size > 0 && new FileInfo(path).Length != r.Size)
            throw new InvalidDataException("下載的檔案大小不符,可能沒有下載完整");
        if (r.Sha256.Length > 0)
        {
            using var fs = File.OpenRead(path);
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
            if (!hash.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("下載的檔案驗證碼不符");
        }
    }

    /// <summary>等舊程式結束 → 複製新檔蓋過去(失敗會重試)→ 重新開啟 → 清掉暫存。</summary>
    private const string SwapScript = @"
$ErrorActionPreference = 'Stop'
$oldId = [int]$env:RBLX_PID
$src = $env:RBLX_SRC; $dest = $env:RBLX_DEST; $exe = $env:RBLX_EXE; $work = $env:RBLX_WORK
try { Wait-Process -Id $oldId -Timeout 60 -ErrorAction SilentlyContinue } catch { }
Start-Sleep -Milliseconds 600
$ok = $false; $err = ''
for ($i = 0; $i -lt 25 -and -not $ok; $i++) {
    try {
        Get-ChildItem -LiteralPath $src -Force | Copy-Item -Destination $dest -Recurse -Force
        $ok = $true
    } catch {
        $err = $_.Exception.Message
        Start-Sleep -Milliseconds 800
    }
}
if (-not $ok) {
    try {
        $d = Join-Path $env:APPDATA 'RobloxMultiLauncher'
        New-Item -ItemType Directory -Force -Path $d | Out-Null
        Set-Content -LiteralPath (Join-Path $d 'update-error.txt') -Value $err
    } catch { }
}
try { Start-Process -FilePath $exe -WorkingDirectory $dest } catch { }
Start-Sleep -Milliseconds 1500
try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } catch { }
";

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
        return string.Join("\n", lines.Select(l => "• " + (l.Length > 60 ? l[..60] + "…" : l)));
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
