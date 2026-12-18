using System.Runtime.InteropServices;

namespace RobloxMultiLauncher.Services;

/// <summary>視窗外框細節:深色、Windows 11 圓角與細邊框(舊版 Windows 會自動忽略)。</summary>
public static class Chrome
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Apply(IntPtr hwnd)
    {
        int dark = 1, round = 2, border = 0x40302B; // 邊框色 #2B3040(COLORREF 為 BGR)
        DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
    }
}
