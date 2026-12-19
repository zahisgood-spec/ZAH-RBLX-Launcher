using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

public partial class LoginWindow : Window
{
    public AccountData? Result { get; private set; }
    public bool InitFailed { get; private set; }

    // 每次登入都用全新的暫存瀏覽器資料夾:不會帶到上一個帳號的登入狀態,關閉後刪除
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "RML_login_" + Guid.NewGuid().ToString("N"));
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _checking;
    private int _failures;                       // 取得帳號資料連續失敗的次數
    private DateTime _nextTry = DateTime.MinValue;   // 失敗後的退避:這個時間之前不再重試
    private bool _closed;

    public LoginWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await InitAsync();
        Closed += (_, _) => { _closed = true; Cleanup(); };
    }

    /// <summary>
    /// 程式啟動時呼叫:清掉上次殘留的登入暫存資料夾(裡面是已登入的瀏覽器資料)。
    /// 上次如果很快就關閉程式、或檔案被鎖住,Cleanup 的延遲刪除會來不及做。
    /// 程式只允許開一份,所以啟動當下不會有正在使用的資料夾。
    /// </summary>
    public static void SweepStale()
    {
        Task.Run(() =>
        {
            try
            {
                foreach (var d in Directory.EnumerateDirectories(Path.GetTempPath(), "RML_login_*"))
                {
                    try { Directory.Delete(d, true); } catch { }
                }
            }
            catch { }
        });
    }

    private async Task InitAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, _dataDir);
            await Web.EnsureCoreWebView2Async(env);
            Web.CoreWebView2.Navigate("https://www.roblox.com/login");
            _timer.Tick += async (_, _) => await CheckAsync();
            _timer.Start();
        }
        catch
        {
            InitFailed = true;
            // 視窗若已經被關掉,再設 DialogResult 會丟例外
            if (_closed) return;
            try { DialogResult = false; }
            catch { try { Close(); } catch { } }
        }
    }

    private async Task CheckAsync()
    {
        if (_checking || DateTime.UtcNow < _nextTry) return;
        _checking = true;
        try
        {
            var cookies = await Web.CoreWebView2.CookieManager.GetCookiesAsync("https://www.roblox.com");
            var c = cookies.FirstOrDefault(x => x.Name == ".ROBLOSECURITY");
            if (c == null) return;

            Hint.Text = "登入成功,正在儲存…";
            RobloxUser user;
            try
            {
                string cookie0 = RobloxAuth.NormalizeCookie(c.Value);
                user = await RobloxAuth.GetUserAsync(cookie0);
            }
            catch (Exception ex)
            {
                // 已經登入,但查帳號資料失敗(限流、斷網…):退避重試,不要每秒狂打 Roblox;連續失敗就停下來告訴使用者
                _failures++;
                if (_failures >= 5)
                {
                    _timer.Stop();
                    Hint.Text = "登入成功,但無法取得帳號資料:" + ex.Message + "(請關閉視窗後再試一次)";
                    return;
                }
                int wait = Math.Min(30, 4 * _failures * _failures);
                _nextTry = DateTime.UtcNow.AddSeconds(wait);
                Hint.Text = $"登入成功,取得帳號資料時出錯,{wait} 秒後重試…";
                return;
            }
            string cookie = RobloxAuth.NormalizeCookie(c.Value);
            _timer.Stop();
            Result = new AccountData { Name = user.Name, DisplayName = user.DisplayName, UserId = user.Id, Cookie = AccountStore.Encrypt(cookie) };
            DialogResult = true;
        }
        catch { /* 還沒登入完成,下一輪再檢查 */ }
        finally { _checking = false; }
    }

    private void Cleanup()
    {
        _timer.Stop();
        try { Web.Dispose(); } catch { }
        string dir = _dataDir;
        Task.Run(async () =>
        {
            // 等 WebView2 釋放檔案;被鎖住就多試幾次。還是失敗的話,下次啟動時 SweepStale 會清掉
            for (int i = 0; i < 5; i++)
            {
                await Task.Delay(i == 0 ? 1500 : 3000);
                try { Directory.Delete(dir, true); return; }
                catch (DirectoryNotFoundException) { return; }
                catch { }
            }
        });
    }
}
