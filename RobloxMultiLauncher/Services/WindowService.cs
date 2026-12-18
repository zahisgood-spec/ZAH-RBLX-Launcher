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

    /// <summary>把這些行程的主視窗排成格狀,填滿主螢幕工作區。回傳實際排列的視窗數。</summary>
    public static int Arrange(IReadOnlyList<int> pids)
    {
        var handles = new List<IntPtr>();
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                p.Refresh();
                if (p.MainWindowHandle != IntPtr.Zero) handles.Add(p.MainWindowHandle);
            }
            catch { }
        }
        if (handles.Count == 0) return 0;

        var wa = new RECT();
        if (!SystemParametersInfo(SPI_GETWORKAREA, 0, ref wa, 0)) return 0;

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
        return n;
    }

    /// <summary>深色標題列(Windows 10 1903+ / Windows 11)。</summary>
    public static void UseDarkTitleBar(IntPtr hwnd)
    {
        int on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
    }
}
