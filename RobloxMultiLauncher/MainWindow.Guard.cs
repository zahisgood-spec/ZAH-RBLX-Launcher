using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>
/// 守護:用「啟動組合」開起來的客戶端,可以自動重連(掉線 / 關閉後重新加入)與防閒置(定時送一次跳躍)。
/// 只有組合裡打開了對應開關才會啟用;在本軟體按「關閉」、刪除帳號、或 Ctrl+K「停止守護」都會解除守護。
/// </summary>
public partial class MainWindow
{
    private const int MaxReconnects = 5;

    private sealed class Watch
    {
        public AccountVm Acc = null!;
        public JoinTarget Target = null!;
        public string PresetName = "";
        public bool Reconnect, AntiIdle, Arrange;
        public bool SeenRunning;          // 看到它開起來過,之後消失才算「掉線」
        public DateTime? MissingSince;    // 開始消失的時間
        public DateTime UpSince;
        public DateTime NextTryUtc;
        public DateTime IdleDueUtc;
        public int Retries;
    }

    private readonly Dictionary<Guid, Watch> _watches = new();
    private readonly Dictionary<int, DateTime> _idleDue = new();   // 右下角總開關:每個客戶端(PID)下次防閒置的時間
    private DispatcherTimer? _guardTimer;
    private bool _guardTicking;

    private bool AntiIdleAll { get => UiSettings.Current.AntiIdleAll; set { UiSettings.Current.AntiIdleAll = value; UiSettings.Save(); } }

    /// <summary>啟動時呼叫:把右下角開關還原成上次的狀態,開著的話就開始計時。</summary>
    private void InitAntiIdleAll()
    {
        AntiIdleAllToggle.IsChecked = AntiIdleAll;
        ApplyAntiIdleLook();
        if (AntiIdleAll) EnsureGuardTimer();
    }

    /// <summary>右下角防閒置的金框:一直在轉;關閉時慢而柔,開啟時轉得快、外圈發光呼吸、字變亮。</summary>
    private void ApplyAntiIdleLook(bool pop = false)
    {
        bool on = AntiIdleAll;
        AntiIdleSpin.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(on ? 2.4 : 8)) { RepeatBehavior = RepeatBehavior.Forever });
        if (on)
        {
            AntiIdleGlow.Opacity = 0.9;
            AntiIdleGlow.BeginAnimation(DropShadowEffect.BlurRadiusProperty,
                new DoubleAnimation(8, 22, TimeSpan.FromSeconds(1.3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
            AntiIdleLabel.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xF1, 0xC2));
            AntiIdleBox.Background = new SolidColorBrush(Color.FromArgb(0x4A, 0xD3, 0xB0, 0x71));
        }
        else
        {
            AntiIdleGlow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null);
            AntiIdleGlow.BlurRadius = 8;
            AntiIdleGlow.Opacity = 0.35;
            AntiIdleLabel.Foreground = new SolidColorBrush(Color.FromRgb(0xE3, 0xC9, 0x8A));
            AntiIdleBox.Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xD3, 0xB0, 0x71));
        }
        if (pop)
        {
            var bump = new DoubleAnimation(1, 1.1, TimeSpan.FromMilliseconds(140)) { AutoReverse = true, EasingFunction = new CubicEase() };
            AntiIdlePop.BeginAnimation(ScaleTransform.ScaleXProperty, bump);
            AntiIdlePop.BeginAnimation(ScaleTransform.ScaleYProperty, bump);
        }
    }

    private void AntiIdleAll_Click(object sender, RoutedEventArgs e)
    {
        bool on = AntiIdleAllToggle.IsChecked == true;
        AntiIdleAll = on;
        ApplyAntiIdleLook(pop: true);
        _idleDue.Clear();
        if (on)
        {
            // 已經在跑的客戶端先排在幾秒後(等你手停下來才會動作);之後新開的客戶端從啟動起算
            var due = DateTime.UtcNow.AddSeconds(5);
            foreach (var a in _accounts.Where(a => a.IsRunning)) _idleDue[a.Pid] = due;
            EnsureGuardTimer();
            ShowToast(PL("防閒置已開啟:約每 12 分鐘讓每個客戶端跳一下", "Anti-idle on: each client jumps about every 12 minutes"), "ok");
        }
        else
        {
            UpdateGuardFlags();
            ShowToast(PL("防閒置已關閉", "Anti-idle off"), "mute");
        }
    }

    private bool _idleTesting;

    /// <summary>右下角「測試」:立刻對每個運行中的客戶端做一次防閒置,最後顯示成功幾個。</summary>
    private async void AntiIdleTest_Click(object sender, RoutedEventArgs e)
    {
        if (_idleTesting) return;
        var running = _accounts.Where(a => a.IsRunning && !a.Busy).ToList();
        if (running.Count == 0)
        {
            ShowToast(PL("沒有運行中的客戶端可以測試", "No running clients to test"), "warn");
            return;
        }
        _idleTesting = true;
        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;
        ShowToast(PL("測試防閒置中…請先不要動滑鼠與鍵盤", "Testing anti-idle… please don't touch the mouse or keyboard"), "info");
        int ok = 0;
        try
        {
            foreach (var acc in running)
            {
                if (!acc.IsRunning) continue;
                bool r = await KeepAliveService.PulseAsync(acc.Pid);
                Log(r ? "ok" : "warn", acc.Title, r ? "防閒置測試成功" : "防閒置測試失敗(視窗無法取得焦點)");
                if (r) ok++;
                await Task.Delay(500);
            }
            ShowToast(string.Format(PL("防閒置測試:成功 {0}/{1}", "Anti-idle test: {0}/{1} succeeded"), ok, running.Count), ok == running.Count ? "ok" : "warn");
        }
        finally
        {
            _idleTesting = false;
            if (btn != null) btn.IsEnabled = true;
        }
    }

    private void EnsureGuardTimer()
    {
        if (_guardTimer == null)
        {
            _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _guardTimer.Tick += async (_, _) => { try { await GuardTickAsync(); } catch { } };
        }
        _guardTimer.Start();
    }

    private static TimeSpan IdleInterval() => TimeSpan.FromSeconds(Random.Shared.Next(11 * 60, 14 * 60));   // Roblox 約 20 分鐘踢閒置
    private static TimeSpan RetryDelay(int retries) => TimeSpan.FromSeconds(Math.Min(15 + retries * 15, 90));

    /// <summary>用組合啟動前呼叫:依組合的開關,登記(或解除)這些帳號的守護。</summary>
    private void RegisterWatches(LaunchPreset preset, IEnumerable<AccountVm> accounts, JoinTarget target)
    {
        bool on = preset.AutoReconnect || preset.AntiIdle;
        foreach (var a in accounts)
        {
            if (!on) { _watches.Remove(a.Data.Id); continue; }
            _watches[a.Data.Id] = new Watch
            {
                Acc = a, Target = target, PresetName = preset.Name,
                Reconnect = preset.AutoReconnect, AntiIdle = preset.AntiIdle, Arrange = preset.Arrange,
                IdleDueUtc = DateTime.UtcNow + IdleInterval(),
            };
        }
        UpdateGuardFlags();
        if (on) EnsureGuardTimer();
    }

    private void UpdateGuardFlags()
    {
        foreach (var a in _accounts) a.Guarded = _watches.ContainsKey(a.Data.Id);
        if (_watches.Count == 0 && !AntiIdleAll) _guardTimer?.Stop();
    }

    /// <summary>解除某個帳號的守護(使用者自己關掉客戶端、刪除帳號時用)。</summary>
    private void ForgetWatch(AccountVm acc)
    {
        if (_watches.Remove(acc.Data.Id)) UpdateGuardFlags();
    }

    private void ForgetAllWatches()
    {
        if (_watches.Count == 0) return;
        _watches.Clear();
        UpdateGuardFlags();
    }

    private void StopGuard_Palette()
    {
        if (_watches.Count == 0) { ShowToast(PL("目前沒有在守護的帳號", "No accounts are being guarded"), "mute"); return; }
        ForgetAllWatches();
        Log("info", "系統", "已停止自動重連與防閒置");
        ShowToast(PL("已停止自動重連與防閒置", "Auto-reconnect and anti-idle stopped"), "ok");
    }

    private async Task GuardTickAsync()
    {
        if (_guardTicking || (_watches.Count == 0 && !AntiIdleAll)) return;
        _guardTicking = true;
        try
        {
            if (AntiIdleAll) await GlobalAntiIdleAsync();
            foreach (var w in _watches.Values.ToList())
            {
                if (!_watches.ContainsKey(w.Acc.Data.Id)) continue;   // 處理途中被解除了
                var acc = w.Acc;
                var now = DateTime.UtcNow;
                if (acc.Busy) continue;

                if (acc.IsRunning)
                {
                    if (!w.SeenRunning) { w.SeenRunning = true; w.UpSince = now; }
                    w.MissingSince = null;
                    if (w.Retries > 0 && now - w.UpSince > TimeSpan.FromMinutes(3)) w.Retries = 0;   // 穩定一陣子就重新計算
                    if (w.AntiIdle && now >= w.IdleDueUtc) await AntiIdleAsync(w);
                    continue;
                }

                if (!w.SeenRunning)
                {
                    // 從來沒成功開起來(啟動失敗 / 被停止):批次結束後就不用再守了
                    if (!_launchAllRunning) { _watches.Remove(acc.Data.Id); UpdateGuardFlags(); }
                    continue;
                }
                if (!w.Reconnect) { _watches.Remove(acc.Data.Id); UpdateGuardFlags(); continue; }   // 只開防閒置,客戶端不在了就結束

                if (w.MissingSince == null)
                {
                    w.MissingSince = now;
                    w.NextTryUtc = now + RetryDelay(w.Retries);
                    Log("warn", acc.Title, $"客戶端不見了,{(int)(w.NextTryUtc - now).TotalSeconds} 秒後自動重連");
                    ShowToast(string.Format(PL("{0} 掉線了,稍後自動重連(Ctrl+K 可停止)", "{0} dropped; reconnecting soon (Ctrl+K to stop)"), acc.Title), "warn");
                    continue;
                }
                if (now < w.NextTryUtc) continue;
                await ReconnectAsync(w);
            }
        }
        finally { _guardTicking = false; }
    }

    private async Task ReconnectAsync(Watch w)
    {
        var acc = w.Acc;
        if (_launchAllRunning || !_mutex.IsHeld) return;   // 批次啟動中 / 多開尚未就緒:下一輪再試

        if (w.Retries >= MaxReconnects) { GiveUpWatch(w, "已達重連次數上限"); return; }
        w.Retries++;

        // 指定的伺服器可能已經關閉:連續重連失敗兩次後改成自動配對同一個遊戲
        if (w.Retries > 2 && w.Target.Kind == JoinKind.GameJob && w.Target.PlaceId.Length > 0)
        {
            w.Target = new JoinTarget(JoinKind.Game, w.Target.PlaceId);
            Log("info", acc.Title, "原本的伺服器可能已關閉,改為自動配對同一個遊戲");
        }

        Log("warn", acc.Title, $"自動重連(第 {w.Retries}/{MaxReconnects} 次)…");
        var err = await LaunchAccountAsync(acc, w.Target);
        if (!_watches.ContainsKey(acc.Data.Id)) return;   // 重連途中使用者解除了守護

        if (err == null)
        {
            var now = DateTime.UtcNow;
            w.SeenRunning = true;
            w.MissingSince = null;
            w.UpSince = now;
            w.IdleDueUtc = now + IdleInterval();
            Log("ok", acc.Title, "自動重連成功");
            StatsStore.AddEvent("reconnect_ok", acc.Title);
            Notify(string.Format(PL("{0} 已重連", "{0} reconnected"), acc.Title), PL("客戶端掉線後已自動重新加入。", "The client dropped and has rejoined automatically."), "ok", inAppToast: false);
            ShowToast(string.Format(PL("{0} 已自動重連", "{0} reconnected"), acc.Title), "ok");
            if (w.Arrange) await ArrangeAsync(true);
            return;
        }

        w.MissingSince = null;   // 下一輪重新計時再試
        if (w.Retries >= MaxReconnects) GiveUpWatch(w, err);
    }

    private void GiveUpWatch(Watch w, string reason)
    {
        _watches.Remove(w.Acc.Data.Id);
        UpdateGuardFlags();
        Log("err", w.Acc.Title, $"自動重連放棄:{reason}");
        StatsStore.AddEvent("reconnect_fail", w.Acc.Title, reason);
        Notify(string.Format(PL("{0} 重連失敗", "{0} reconnect failed"), w.Acc.Title), PL("自動重連失敗,已停止守護,請回來手動處理。", "Auto-reconnect failed and the guard has stopped. Please check it manually."), "err", inAppToast: false);
        ShowToast(string.Format(PL("{0} 自動重連失敗,已停止守護", "{0}: auto-reconnect failed, guard stopped"), w.Acc.Title), "warn");
        AudioService.Play("error");
    }

    /// <summary>測試防閒置:立刻對這個帳號的客戶端做一次(切到前景、跳一下、切回)。</summary>
    private async Task TestAntiIdleAsync(AccountVm acc)
    {
        if (!acc.IsRunning) return;
        ShowToast(PL("測試防閒置中…請先不要動滑鼠與鍵盤", "Testing anti-idle… please don't touch the mouse or keyboard"), "info");
        bool ok = await KeepAliveService.PulseAsync(acc.Pid);
        Log(ok ? "ok" : "warn", acc.Title, ok ? "防閒置測試成功" : "防閒置測試失敗(視窗無法取得焦點)");
        ShowToast(ok ? PL("防閒置測試成功", "Anti-idle test succeeded") : PL("防閒置測試失敗:視窗拿不到焦點", "Anti-idle test failed: couldn't focus the window"), ok ? "ok" : "warn");
    }

    /// <summary>右下角總開關:對所有運行中的客戶端定時防閒置(組合已經自己管防閒置的帳號會略過,避免重複)。</summary>
    private async Task GlobalAntiIdleAsync()
    {
        var now = DateTime.UtcNow;
        var live = new HashSet<int>();
        foreach (var acc in _accounts.ToList())
        {
            if (!AntiIdleAll) break;   // 處理途中被關掉了
            if (!acc.IsRunning || acc.Busy) continue;
            if (_watches.TryGetValue(acc.Data.Id, out var w) && w.AntiIdle) continue;
            int pid = acc.Pid;
            live.Add(pid);
            if (!_idleDue.TryGetValue(pid, out var due)) { _idleDue[pid] = now + IdleInterval(); continue; }
            if (now < due) continue;
            // 使用者正在操作電腦時先不要搶焦點;但拖超過 5 分鐘就照做,免得真的被踢
            if (KeepAliveService.UserIdleSeconds() < 5 && now - due < TimeSpan.FromMinutes(5)) continue;

            bool ok = await KeepAliveService.PulseAsync(pid);
            if (ok) Log("info", acc.Title, "已送出防閒置動作");
            else Log("warn", acc.Title, "防閒置動作沒有成功(視窗無法取得焦點),一分鐘後再試");
            _idleDue[pid] = DateTime.UtcNow + (ok ? IdleInterval() : TimeSpan.FromMinutes(1));
        }
        foreach (var pid in _idleDue.Keys.Where(k => !live.Contains(k)).ToList()) _idleDue.Remove(pid);
    }

    private async Task AntiIdleAsync(Watch w)
    {
        var now = DateTime.UtcNow;
        // 使用者正在操作電腦時先不要搶焦點;但拖超過 5 分鐘就照做,免得真的被踢
        if (KeepAliveService.UserIdleSeconds() < 5 && now - w.IdleDueUtc < TimeSpan.FromMinutes(5)) return;

        bool ok = await KeepAliveService.PulseAsync(w.Acc.Pid);
        if (ok) Log("info", w.Acc.Title, "已送出防閒置動作");
        else Log("warn", w.Acc.Title, "防閒置動作沒有成功(視窗無法取得焦點),一分鐘後再試");
        w.IdleDueUtc = DateTime.UtcNow + (ok ? IdleInterval() : TimeSpan.FromMinutes(1));
    }
}
