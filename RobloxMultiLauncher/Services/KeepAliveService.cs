using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 防閒置:Roblox 約 20 分鐘沒有任何操作就會把玩家踢掉。
/// 這裡做的事跟人手一樣:把客戶端視窗暫時切到最前面,按一下空白鍵(跳一下),再切回原本的視窗。
/// 只用標準 Windows API(跟連點器同一類),不碰遊戲記憶體。
/// </summary>
public static class KeepAliveService
{
    private const string ProcessName = "RobloxPlayerBeta";
    private const int SW_MINIMIZE = 6, SW_RESTORE = 9;
    private const ushort VK_SPACE = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    /// <summary>使用者已經多久沒有動滑鼠或鍵盤(秒)。讀不到時回傳很大的數字。</summary>
    public static double UserIdleSeconds()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref li)) return 9999;
        uint now = unchecked((uint)Environment.TickCount);
        return unchecked(now - li.dwTime) / 1000.0;
    }

    private static void Focus(IntPtr hwnd)
    {
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        IntPtr fg = GetForegroundWindow();
        uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out _);
        uint me = GetCurrentThreadId();
        // Windows 不讓背景程式隨便搶焦點;暫時接上前景視窗的輸入執行緒才換得過去
        bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        try { SetForegroundWindow(hwnd); }
        finally { if (attached) AttachThreadInput(me, fgThread, false); }
    }

    /// <summary>對所有運行中的客戶端依序送一次防閒置動作(測試用)。回傳成功數與總數。</summary>
    public static async Task<(int Ok, int Total)> PulseAllAsync()
    {
        var pids = new List<int>();
        foreach (var p in Process.GetProcessesByName(ProcessName)) { pids.Add(p.Id); p.Dispose(); }
        int ok = 0;
        foreach (var pid in pids)
        {
            if (await PulseAsync(pid)) ok++;
            await Task.Delay(500);
        }
        return (ok, pids.Count);
    }

    /// <summary>對指定 PID 的 Roblox 視窗送一次防閒置動作。成功回傳 true;視窗拿不到焦點時不送任何按鍵,回傳 false。</summary>
    public static async Task<bool> PulseAsync(int pid)
    {
        IntPtr hwnd;
        try
        {
            using var p = Process.GetProcessById(pid);
            // PID 可能已被別的程式重用:不是 Roblox 客戶端就不要動它
            if (!p.ProcessName.Equals(ProcessName, StringComparison.OrdinalIgnoreCase)) return false;
            p.Refresh();
            hwnd = p.MainWindowHandle;
        }
        catch { return false; }
        if (hwnd == IntPtr.Zero) return false;

        IntPtr previous = GetForegroundWindow();
        bool wasMinimized = IsIconic(hwnd);
        try
        {
            Focus(hwnd);
            await Task.Delay(150);
            // 沒搶到焦點就不要送按鍵,免得按到使用者正在用的別的視窗
            if (GetForegroundWindow() != hwnd) return false;

            InputService.KeyDown(VK_SPACE);
            try { await Task.Delay(60); }
            finally { InputService.KeyUp(VK_SPACE); }
            await Task.Delay(150);
            return true;
        }
        catch { return false; }
        finally
        {
            try
            {
                if (wasMinimized) ShowWindow(hwnd, SW_MINIMIZE);
                if (previous != IntPtr.Zero && previous != hwnd) Focus(previous);
            }
            catch { }
        }
    }
}
