using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RobloxMultiLauncher.Services;

public static class WindowService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, ref RECT rect, uint winIni);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private const uint SPI_GETWORKAREA = 0x0030;
    private const int SW_RESTORE = 9;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref RECT r, uint flags);

    private static IntPtr MainHandle(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.MainWindowHandle; }
        catch { return IntPtr.Zero; }
    }

    public static bool IsMinimized(int pid) => MainHandle(pid) is var h && h != IntPtr.Zero && IsIconic(h);

    /// <summary>視窗目前的 [x, y, 寬, 高];縮小或最大化時回傳 null。</summary>
    public static int[]? GetBounds(int pid)
    {
        var h = MainHandle(pid);
        if (h == IntPtr.Zero || IsIconic(h) || IsZoomed(h) || !GetWindowRect(h, out var r)) return null;
        return new[] { r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top };
    }

    // 螢幕拔掉之後,舊位置可能在畫面外
    private static bool OnScreen(int[] b)
    {
        if (b.Length != 4 || b[2] <= 0 || b[3] <= 0) return false;
        var r = new RECT { Left = b[0], Top = b[1], Right = b[0] + b[2], Bottom = b[1] + b[3] };
        return MonitorFromRect(ref r, 0) != IntPtr.Zero;
    }

    /// <summary>有記住位置的視窗放回原位,其餘,填滿主螢幕工作區。回傳實際排列的視窗數。</summary>
    public static int Arrange(IReadOnlyList<int> pids, IReadOnlyDictionary<int, int[]>? saved = null)
    {
        var handles = new List<IntPtr>();
        int placed = 0;
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                p.Refresh();
                var h = p.MainWindowHandle;
                if (h == IntPtr.Zero) continue;
                if (saved != null && saved.TryGetValue(pid, out var b) && OnScreen(b))
                {
                    ShowWindow(h, SW_RESTORE);
                    SetWindowPos(h, IntPtr.Zero, b[0], b[1], b[2], b[3], SWP_NOZORDER | SWP_NOACTIVATE);
                    placed++;
                }
                else handles.Add(h);
            }
            catch { }
        }
        if (handles.Count == 0) return placed;

        var wa = new RECT();
        if (!SystemParametersInfo(SPI_GETWORKAREA, 0, ref wa, 0)) return placed;

        int n = handles.Count;
        int cols = (int)Math.Ceiling(Math.Sqrt(n));
        int rows = (int)Math.Ceiling(n / (double)cols);
        int cellW = (wa.Right - wa.Left) / cols;
        int cellH = (wa.Bottom - wa.Top) / rows;

        for (int i = 0; i < n; i++)
        {
            int col = i % cols, row = i / cols;
            ShowWindow(handles[i], SW_RESTORE);
            SetWindowPos(handles[i], IntPtr.Zero, wa.Left + col * cellW, wa.Top + row * cellH,
                cellW, cellH, SWP_NOZORDER | SWP_NOACTIVATE);
        }
        return n + placed;
    }

    /// <summary>深色標題列(Windows 10 1903+ / Windows 11)。</summary>
    public static void UseDarkTitleBar(IntPtr hwnd)
    {
        int on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
    }
}
