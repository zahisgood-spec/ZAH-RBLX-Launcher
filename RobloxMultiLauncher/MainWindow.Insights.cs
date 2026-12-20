using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>
/// 掉線通知、定時啟動、使用統計:
/// · 客戶端「不是在本軟體關掉」就消失了 → 記一次掉線並通知(背景時跳桌面通知 + 閃爍工作列);
/// · 啟動組合可以設定每天幾點自動啟動(多開器開著才會觸發);
/// · 每個客戶端從啟動到結束記成一筆,統計遊玩時數、掉線與重連次數。
/// </summary>
public partial class MainWindow
{
    // ───────────────────────── 通知 ─────────────────────────
    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    private bool IsInForeground => IsVisible && WindowState != WindowState.Minimized && IsActive;

    /// <summary>工作列圖示閃爍,直到使用者切回多開器。</summary>
    private void FlashTaskbar()
    {
        try
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var fi = new FLASHWINFO { cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(), hwnd = h, dwFlags = 0x0F, uCount = 3, dwTimeout = 0 };   // FLASHW_ALL | FLASHW_TIMERNOFG
            FlashWindowEx(ref fi);
        }
        catch { }
    }

    private void BringToFront()
    {
        try
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }
        catch { }
    }

    /// <summary>
    /// 多開器在前景:跳應用內提示;在背景或縮小:跳桌面通知並閃爍工作列。
    /// inAppToast = false 表示前景時已經有別的提示了,不要重複。
    /// </summary>
    private void Notify(string title, string body, string kind, bool inAppToast = true)
    {
        if (!UiSettings.Current.NotifyEnabled) return;
        if (IsInForeground)
        {
            if (inAppToast) ShowToast($"{title}:{body}", kind);
            return;
        }
        if (UiSettings.Current.NotifyDesktop)
        {
            if (kind is "warn" or "err") AudioService.Play(kind == "err" ? "error" : "warn");
            NotifyPopup.Pop(title, body, kind, BringToFront);
        }
        FlashTaskbar();
    }

    // ───────────────────────── 使用統計(遊玩時段) ─────────────────────────
    private sealed class LiveSession
    {
        public DateTime StartUtc;
        public string PlaceId = "";
        public string Game = "";
        public string Account = "";
    }

    private readonly Dictionary<Guid, LiveSession> _live = new();
    private readonly HashSet<Guid> _expectedExit = new();   // 在本軟體按「關閉」的帳號:這種結束不算掉線

    /// <summary>客戶端啟動成功後呼叫:開始記一段遊玩時間。</summary>
    private void OnClientStarted(AccountVm acc, JoinTarget target)
    {
        _expectedExit.Remove(acc.Data.Id);
        string pid = target.PlaceId ?? "";
        string game = pid.Length > 0 ? KnownGameName(pid) ?? "" : "";
        _live[acc.Data.Id] = new LiveSession { StartUtc = DateTime.UtcNow, PlaceId = pid, Game = game, Account = acc.Title };
    }

    private void EndSession(Guid accountId, string how)
    {
        if (!_live.Remove(accountId, out var s)) return;
        string game = s.Game;
        if (game.Length == 0 && s.PlaceId.Length > 0) game = KnownGameName(s.PlaceId) ?? "";
        StatsStore.AddSession(new SessionRecord
        {
            AccountId = accountId, Account = s.Account, PlaceId = s.PlaceId, Game = game,
            StartUtc = s.StartUtc, EndUtc = DateTime.UtcNow, End = how,
        });
    }

    /// <summary>在本軟體關閉客戶端前呼叫,之後它消失就不會被當成掉線。</summary>
    private void MarkExpectedExit(AccountVm acc)
    {
        if (acc.IsRunning) _expectedExit.Add(acc.Data.Id);
    }

    private void MarkAllExpectedExit()
    {
        foreach (var a in _accounts.Where(a => a.IsRunning)) _expectedExit.Add(a.Data.Id);
    }

    /// <summary>Refresh 發現某個帳號的客戶端不見了時呼叫。</summary>
    private void OnClientEnded(AccountVm acc)
    {
        bool byUser = _expectedExit.Remove(acc.Data.Id);
        EndSession(acc.Data.Id, byUser ? "closed" : "dropped");
        if (byUser) return;

        StatsStore.AddEvent("drop", acc.Title);
        bool willReconnect = _watches.TryGetValue(acc.Data.Id, out var w) && w.Reconnect;
        if (!willReconnect) Log("warn", acc.Title, "客戶端已結束(不是從本軟體關閉的)");
        Notify(
            string.Format(PL("{0} 掉線了", "{0} disconnected"), acc.Title),
            willReconnect
                ? PL("客戶端不見了,稍後會自動重連。", "The client is gone; it will reconnect automatically.")
                : PL("客戶端已結束(掉線、被踢出或被關閉)。", "The client has ended (dropped, kicked or closed)."),
            "warn",
            inAppToast: !willReconnect);   // 有自動重連時,守護本身會跳提示
    }

    /// <summary>統計視窗用:目前還在跑的客戶端,算到現在為止。</summary>
    private List<SessionRecord> LiveSnapshot()
    {
        var now = DateTime.UtcNow;
        return _live.Select(kv =>
        {
            string game = kv.Value.Game;
            if (game.Length == 0 && kv.Value.PlaceId.Length > 0) game = KnownGameName(kv.Value.PlaceId) ?? "";
            return new SessionRecord
            {
                AccountId = kv.Key, Account = kv.Value.Account, PlaceId = kv.Value.PlaceId, Game = game,
                StartUtc = kv.Value.StartUtc, EndUtc = now, End = "live",
            };
        }).ToList();
    }

    private void OpenStats() => StatsWindow.Open(this, LiveSnapshot());

    // ───────────────────────── 定時啟動 ─────────────────────────
    private DispatcherTimer? _scheduleTimer;
    private bool _scheduleTicking;
    private readonly DateTime _appStartLocal = DateTime.Now;
    private readonly HashSet<string> _firedKeys = new();   // 組合 + 日期 + 時間:就算存檔失敗,同一天也不會重複啟動

    private void InitInsights()
    {
        _scheduleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _scheduleTimer.Tick += async (_, _) => { try { await ScheduleTickAsync(); } catch { } };
        _scheduleTimer.Start();
    }

    /// <summary>關閉多開器時呼叫:把還在跑的客戶端記成一段結束的時間,並收掉通知與計時器。</summary>
    private void FinalizeInsights()
    {
        try { _scheduleTimer?.Stop(); } catch { }
        foreach (var id in _live.Keys.ToList()) EndSession(id, "app");
        NotifyPopup.CloseAll();
    }

    private async Task ScheduleTickAsync()
    {
        if (_scheduleTicking) return;
        _scheduleTicking = true;
        try
        {
            List<LaunchPreset> all;
            try { all = PresetStore.Load(); } catch { return; }
            if (!all.Any(p => p.ScheduleEnabled)) return;

            var now = DateTime.Now;
            string today = now.ToString("yyyy-MM-dd");
            foreach (var p in all)
            {
                if (Scheduler.DueToday(p, now) is not { } due) continue;
                string key = $"{p.Id}:{today}:{p.ScheduleTime}";
                if (_firedKeys.Contains(key) || p.LastScheduledDate == today || now < due) continue;

                if (now - due > Scheduler.Grace)
                {
                    if (due < _appStartLocal) continue;   // 當時多開器還沒開,不算錯過
                    _firedKeys.Add(key);
                    MarkScheduled(p.Id, today);
                    string t = Scheduler.FormatTime(due.TimeOfDay);
                    StatsStore.AddEvent("scheduled_missed", p.Name);
                    Log("warn", "系統", $"定時啟動「{p.Name}」錯過了({t}):當時多開器忙碌或尚未就緒");
                    Notify(PL("定時啟動錯過了", "Scheduled launch missed"),
                        string.Format(PL("「{0}」在 {1} 沒辦法啟動(多開器忙碌或尚未就緒)。", "\"{0}\" couldn't start at {1} (the launcher was busy or not ready)."), p.Name, t),
                        "warn");
                    continue;
                }

                // 還在批次啟動 / 冷卻 / 多開尚未就緒:寬限時間內下一輪再試
                if (_launchAllRunning || _cooldownLeft > 0 || !_mutex.IsHeld) continue;

                _firedKeys.Add(key);
                MarkScheduled(p.Id, today);
                await RunScheduledAsync(p);
                break;   // 一次處理一個組合;其他到點的組合下一輪再來
            }
        }
        finally { _scheduleTicking = false; }
    }

    private static void MarkScheduled(Guid id, string day)
    {
        try
        {
            var all = PresetStore.Load();
            var p = all.FirstOrDefault(x => x.Id == id);
            if (p == null) return;
            p.LastScheduledDate = day;
            PresetStore.Save(all);
        }
        catch { }
    }

    private async Task RunScheduledAsync(LaunchPreset p)
    {
        StatsStore.AddEvent("scheduled", p.Name);
        Log("info", "系統", $"定時啟動「{p.Name}」({Scheduler.Summary(p)})");
        Notify(PL("定時啟動", "Scheduled launch"),
            string.Format(PL("到時間了,正在啟動「{0}」…", "It's time. Launching \"{0}\"…"), p.Name), "info");

        var wanted = p.AccountIds.ToHashSet();
        string? err = await LaunchPresetAsync(p, scheduled: true);
        if (err != null)
        {
            StatsStore.AddEvent("scheduled_fail", p.Name, err);
            Log("err", "系統", $"定時啟動「{p.Name}」失敗:{err}");
            Notify(PL("定時啟動失敗", "Scheduled launch failed"), $"「{p.Name}」:{err}", "err");
            return;
        }

        int total = _accounts.Count(a => wanted.Contains(a.Data.Id));
        int running = _accounts.Count(a => wanted.Contains(a.Data.Id) && a.IsRunning);
        bool allUp = total > 0 && running >= total;
        Notify(allUp ? PL("定時啟動完成", "Scheduled launch done") : PL("定時啟動部分失敗", "Scheduled launch partly failed"),
            string.Format(PL("「{0}」:{1}/{2} 個帳號運行中。", "\"{0}\": {1}/{2} accounts running."), p.Name, running, total),
            allUp ? "ok" : "warn");
    }
}
