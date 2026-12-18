using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RobloxMultiLauncher.Services;

internal static class LoopHelper
{
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    private const int SM_XVIRTUALSCREEN = 76, SM_YVIRTUALSCREEN = 77;

    /// <summary>把系統計時精度提高到 1ms,讓短間隔的連點更準。</summary>
    public static void BeginHighRes() => timeBeginPeriod(1);
    public static void EndHighRes() => timeEndPeriod(1);

    /// <summary>
    /// 安全機制:滑鼠移到整個桌面最左上角 = 緊急停止。
    /// 用「所有螢幕合起來」的左上角判斷,多螢幕時副螢幕在左邊 / 上面也不會誤觸發。
    /// </summary>
    public static bool CursorInCorner()
    {
        if (!GetCursorPos(out var p)) return false;
        int left = GetSystemMetrics(SM_XVIRTUALSCREEN), top = GetSystemMetrics(SM_YVIRTUALSCREEN);
        return p.X <= left + 1 && p.Y <= top + 1;
    }

    public static void SleepUntil(Stopwatch sw, double targetMs, Func<bool> keepGoing)
    {
        while (keepGoing())
        {
            double left = targetMs - sw.Elapsed.TotalMilliseconds;
            if (left <= 0) return;
            if (left > 2) Thread.Sleep(1); else Thread.SpinWait(40);
        }
    }

    public static double Jitter(Random rnd, double ms, double pct) =>
        pct <= 0 ? ms : Math.Max(0, ms * (1 + (rnd.NextDouble() * 2 - 1) * pct / 100.0));
}

/// <summary>
/// 連點器:在目前滑鼠位置不斷點擊,直到停止、達到次數,或滑鼠移到左上角。
/// 每次啟動都有自己的 Session(獨立的取消權杖、計數、停止原因),
/// 所以「停止後馬上再啟動」時,舊執行緒不會被新一輪的狀態救活,也不會把新一輪關掉。
/// </summary>
public sealed class AutoClicker
{
    private sealed class Session
    {
        public readonly CancellationTokenSource Cts = new();
        public long Count;
        public volatile string Reason = "";
        public Thread? Thread;
    }

    private readonly object _gate = new();
    private Session? _cur;

    public bool IsRunning { get { var s = _cur; return s != null && !s.Cts.IsCancellationRequested; } }
    public long Count { get { var s = _cur; return s == null ? 0 : Interlocked.Read(ref s.Count); } }
    public string StopReason => _cur?.Reason ?? "";
    public event Action? Stopped;

    public void Start(ClickButton button, bool doubleClick, double intervalMs, double jitterPct, long maxClicks)
    {
        lock (_gate)
        {
            if (IsRunning) return;
            _cur?.Thread?.Join(300);   // 舊的執行緒還在收尾就先等它(通常只要幾毫秒)
            var s = new Session();
            s.Thread = new Thread(() => Run(s, button, doubleClick, intervalMs, jitterPct, maxClicks))
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
            };
            _cur = s;
            s.Thread.Start();
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            var s = _cur;
            if (s == null || s.Cts.IsCancellationRequested) return;
            s.Reason = "手動停止";
            s.Cts.Cancel();
        }
    }

    private void Run(Session s, ClickButton button, bool dbl, double interval, double jitter, long max)
    {
        var token = s.Cts.Token;
        interval = Math.Max(1, interval);   // 保險:不管呼叫端填什麼,至少 1ms,避免無延遲狂送
        LoopHelper.BeginHighRes();
        try
        {
            var sw = Stopwatch.StartNew();
            var rnd = new Random();
            double next = 0, lastCheck = 0;
            while (!token.IsCancellationRequested)
            {
                if (sw.Elapsed.TotalMilliseconds - lastCheck >= 50)
                {
                    lastCheck = sw.Elapsed.TotalMilliseconds;
                    if (LoopHelper.CursorInCorner()) { s.Reason = "滑鼠移到左上角,緊急停止"; break; }
                }

                InputService.Click(button, dbl ? 2 : 1);
                long n = Interlocked.Increment(ref s.Count);
                if (max > 0 && n >= max) { s.Reason = "已達設定次數"; break; }

                next += LoopHelper.Jitter(rnd, interval, jitter);
                double now = sw.Elapsed.TotalMilliseconds;
                if (now - next > 100) next = now; // 落後太多就重新對時,避免瞬間連發一大串
                LoopHelper.SleepUntil(sw, next, () => !token.IsCancellationRequested);
            }
        }
        finally
        {
            s.Cts.Cancel();   // 讓 IsRunning 變成 false(手動停止時已經取消過,這裡不會有影響)
            LoopHelper.EndHighRes();
            Stopped?.Invoke();
        }
    }
}

/// <summary>按鍵連按器:連按(一直敲)或按住(按下不放)某個按鍵。每次啟動同樣使用獨立的 Session。</summary>
public sealed class KeySpammer
{
    private sealed class Session
    {
        public readonly CancellationTokenSource Cts = new();
        public long Count;
        public bool Hold;
        public volatile string Reason = "";
        public Thread? Thread;
    }

    private readonly object _gate = new();
    private Session? _cur;

    public bool IsRunning { get { var s = _cur; return s != null && !s.Cts.IsCancellationRequested; } }
    public bool Holding => IsRunning && _cur!.Hold;
    public long Count { get { var s = _cur; return s == null ? 0 : Interlocked.Read(ref s.Count); } }
    public string StopReason => _cur?.Reason ?? "";
    public event Action? Stopped;

    public void Start(ushort vk, bool hold, double intervalMs, double jitterPct, long maxPresses)
    {
        lock (_gate)
        {
            if (IsRunning) return;
            // 一定要等舊執行緒收尾:它結束時會放開按住的鍵,不能發生在新一輪「按下」之後
            _cur?.Thread?.Join(300);
            var s = new Session { Hold = hold };
            s.Thread = new Thread(() => Run(s, vk, hold, intervalMs, jitterPct, maxPresses))
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
            };
            _cur = s;
            s.Thread.Start();
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            var s = _cur;
            if (s == null || s.Cts.IsCancellationRequested) return;
            s.Reason = "手動停止";
            s.Cts.Cancel();
        }
    }

    private void Run(Session s, ushort vk, bool hold, double interval, double jitter, long max)
    {
        var token = s.Cts.Token;
        interval = Math.Max(1, interval);
        LoopHelper.BeginHighRes();
        try
        {
            var sw = Stopwatch.StartNew();
            var rnd = new Random();
            double next = 0, lastCheck = 0;

            if (hold) InputService.KeyDown(vk);
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (sw.Elapsed.TotalMilliseconds - lastCheck >= 50)
                    {
                        lastCheck = sw.Elapsed.TotalMilliseconds;
                        if (LoopHelper.CursorInCorner()) { s.Reason = "滑鼠移到左上角,緊急停止"; break; }
                    }
                    if (hold) { Thread.Sleep(20); continue; }

                    InputService.KeyTap(vk);
                    long n = Interlocked.Increment(ref s.Count);
                    if (max > 0 && n >= max) { s.Reason = "已達設定次數"; break; }

                    next += LoopHelper.Jitter(rnd, interval, jitter);
                    double now = sw.Elapsed.TotalMilliseconds;
                    if (now - next > 100) next = now;
                    LoopHelper.SleepUntil(sw, next, () => !token.IsCancellationRequested);
                }
            }
            finally
            {
                if (hold) InputService.KeyUp(vk); // 不管怎麼結束,一定要把按住的鍵放開
            }
        }
        finally
        {
            s.Cts.Cancel();
            LoopHelper.EndHighRes();
            Stopped?.Invoke();
        }
    }
}
