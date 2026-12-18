using System.Runtime.InteropServices;

namespace RobloxMultiLauncher.Services;

public enum ClickButton { Left, Right, Middle }

/// <summary>用 Windows 的 SendInput 送出滑鼠點擊與鍵盤按鍵(跟一般連點器、巨集軟體用的是同一個 API)。</summary>
public static class InputService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    private static INPUT Mouse(uint flags) =>
        new() { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = flags } } };

    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001, KEYEVENTF_KEYUP = 0x0002;

    /// <summary>
    /// 這些鍵在實體鍵盤上屬於「擴充鍵」(方向鍵、Insert/Delete/Home/End/PageUp/PageDown、右 Ctrl / 右 Alt 等)。
    /// 不加 KEYEVENTF_EXTENDEDKEY 的話,送出的掃描碼會跟數字鍵盤同一組,某些遊戲會當成數字鍵盤的按鍵。
    /// </summary>
    private static bool IsExtended(ushort vk) => vk switch
    {
        0x21 or 0x22 or 0x23 or 0x24 => true,   // PageUp / PageDown / End / Home
        0x25 or 0x26 or 0x27 or 0x28 => true,   // 左 / 上 / 右 / 下
        0x2C or 0x2D or 0x2E => true,           // PrintScreen / Insert / Delete
        0x5B or 0x5C or 0x5D => true,           // 左 Win / 右 Win / 選單鍵
        0x6F or 0x90 => true,                   // 數字鍵盤的 ÷ 與 NumLock
        0xA3 or 0xA5 => true,                   // 右 Ctrl / 右 Alt
        _ => false,
    };

    private static INPUT Key(ushort vk, bool up) => new()
    {
        type = 1,
        u = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = (ushort)MapVirtualKey(vk, 0),
                dwFlags = (up ? KEYEVENTF_KEYUP : 0u) | (IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0u),
            },
        },
    };

    private static void Send(INPUT[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

    /// <summary>在目前游標位置點擊 times 次(按下 + 放開算一次)。</summary>
    public static void Click(ClickButton button, int times)
    {
        var (down, up) = button switch
        {
            ClickButton.Right => (0x0008u, 0x0010u),
            ClickButton.Middle => (0x0020u, 0x0040u),
            _ => (0x0002u, 0x0004u),
        };
        var arr = new INPUT[times * 2];
        for (int i = 0; i < times; i++)
        {
            arr[i * 2] = Mouse(down);
            arr[i * 2 + 1] = Mouse(up);
        }
        Send(arr);
    }

    public static void KeyDown(ushort vk) => Send(new[] { Key(vk, false) });
    public static void KeyUp(ushort vk) => Send(new[] { Key(vk, true) });
    public static void KeyTap(ushort vk) => Send(new[] { Key(vk, false), Key(vk, true) });
}
