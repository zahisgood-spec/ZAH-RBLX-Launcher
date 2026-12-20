using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Interop;
using System.Windows.Threading;
using RobloxMultiLauncher.Services;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace RobloxMultiLauncher;

public partial class ToolsView : UserControl
{
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);

    private const int WM_HOTKEY = 0x0312, HkClick = 1, HkKey = 2;
    private const uint VkF6 = 0x75, VkF7 = 0x76;

    private static readonly string[] BtnNames = { "左鍵", "右鍵", "中鍵" };
    private static readonly string[] TypeNames = { "單擊", "雙擊" };
    private static readonly string[] KeyModes = { "連按(一直敲)", "按住不放" };

    private readonly AutoClicker _clicker = new();
    private readonly KeySpammer _keys = new();
    private readonly DispatcherTimer _ui = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private int _btnIdx, _typeIdx, _keyModeIdx;
    private ushort _vk = 0x20; // Space
    private bool _clickPending, _keyPending;
    private int _clickGen, _keyGen;
    private IntPtr _hwnd;

    private long _lastClickCount, _lastKeyCount;
    private DateTime _lastTick = DateTime.UtcNow;
    private double _clickCps, _keyCps;

    public ToolsView()
    {
        InitializeComponent();
        ClickBtnMode.Content = BtnNames[_btnIdx];
        ClickTypeBtn.Content = TypeNames[_typeIdx];
        KeyModeBtn.Content = KeyModes[_keyModeIdx];

        _clicker.Stopped += () => Dispatcher.InvokeAsync(UpdateUi);
        _keys.Stopped += () => Dispatcher.InvokeAsync(UpdateUi);
        _ui.Tick += (_, _) => Tick();
    }

    /// <summary>由主視窗呼叫一次:取得視窗控制代碼並掛上快捷鍵訊息處理。</summary>
    public void Attach(Window owner)
    {
        _hwnd = new WindowInteropHelper(owner).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
    }

    /// <summary>切到工具箱頁面時:註冊 F6 / F7、開始更新畫面。</summary>
    public void OnShown()
    {
        if (_hwnd == IntPtr.Zero) return;
        bool a = RegisterHotKey(_hwnd, HkClick, 0, VkF6);
        bool b = RegisterHotKey(_hwnd, HkKey, 0, VkF7);
        HotkeyNote.Text = (!a || !b) ? "⚠ F6 / F7 快捷鍵被其他程式占用,請改用按鈕開始與停止。" : "";
        RefreshClientInfo();
        UpdateUi();
        _ui.Start();
        PlayIntro();
    }

    /// <summary>離開工具箱頁面(或關閉程式)時:停止所有工具並釋放快捷鍵。</summary>
    public void OnHidden()
    {
        _ui.Stop();
        _clickPending = _keyPending = false;
        _clicker.Stop();
        _keys.Stop();
        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, HkClick);
            UnregisterHotKey(_hwnd, HkKey);
        }
        UpdateUi();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == HkClick) { ToggleClicker(true); handled = true; }
            else if (id == HkKey) { ToggleKeys(true); handled = true; }
        }
        return IntPtr.Zero;
    }

    /// <summary>連點 / 連按間隔的下限(毫秒)。填 0 會無延遲狂送輸入,吃滿一顆 CPU 核心並塞爆輸入佇列。</summary>
    private const double MinIntervalMs = 5;

    private static double Num(TextBox box, double def, double min, double max)
    {
        if (!double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) v = def;
        v = Math.Clamp(v, min, max);
        box.Text = v.ToString(CultureInfo.InvariantCulture);
        return v;
    }

    // ---------- 連點器 ----------
    private void ClickBtnMode_Click(object sender, RoutedEventArgs e)
    {
        _btnIdx = (_btnIdx + 1) % BtnNames.Length;
        ClickBtnMode.Content = BtnNames[_btnIdx];
    }

    private void ClickType_Click(object sender, RoutedEventArgs e)
    {
        _typeIdx = (_typeIdx + 1) % TypeNames.Length;
        ClickTypeBtn.Content = TypeNames[_typeIdx];
    }

    private void ClickToggle_Click(object sender, RoutedEventArgs e) => ToggleClicker(false);

    private async void ToggleClicker(bool fromHotkey)
    {
        if (_clicker.IsRunning || _clickPending)
        {
            _clickPending = false;
            _clicker.Stop();
            UpdateUi();
            return;
        }

        double interval = Num(IntervalBox, 100, MinIntervalMs, 3_600_000);
        double jitter = Num(JitterBox, 0, 0, 90);
        long max = (long)Num(CountBox, 0, 0, 1_000_000_000);
        int delay = fromHotkey ? 0 : (int)Num(DelayBox, 3, 0, 60);

        int gen = ++_clickGen;
        _clickPending = true;
        for (int s = delay; s > 0 && _clickPending && gen == _clickGen; s--)
        {
            ClickToggleBtn.Content = $"{s} 秒後開始…(再按一次取消)";
            ClickStatus.Text = "請把滑鼠移到要點擊的位置";
            await Task.Delay(1000);
        }
        if (!_clickPending || gen != _clickGen) { UpdateUi(); return; }

        _clickPending = false;
        _lastClickCount = 0;
        _clickCps = 0;
        _clicker.Start((ClickButton)_btnIdx, _typeIdx == 1, interval, jitter, max);
        UpdateUi();
    }

    // ---------- 按鍵連按 ----------
    private void KeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Tab / Shift+Tab 照常移動鍵盤焦點,否則鍵盤焦點會卡在這個輸入框出不去(要綁定 Tab 請按 Ctrl+Tab)
        if (e.Key == Key.Tab && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) return;
        e.Handled = true;
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (key == Key.None || vk == 0) return;
        _vk = (ushort)vk;
        KeyBox.Text = key.ToString();
    }

    private void KeyMode_Click(object sender, RoutedEventArgs e)
    {
        _keyModeIdx = (_keyModeIdx + 1) % KeyModes.Length;
        KeyModeBtn.Content = KeyModes[_keyModeIdx];
    }

    private void KeyToggle_Click(object sender, RoutedEventArgs e) => ToggleKeys(false);

    private async void ToggleKeys(bool fromHotkey)
    {
        if (_keys.IsRunning || _keyPending)
        {
            _keyPending = false;
            _keys.Stop();
            UpdateUi();
            return;
        }

        double interval = Num(KeyIntervalBox, 50, MinIntervalMs, 3_600_000);
        long max = (long)Num(KeyCountBox, 0, 0, 1_000_000_000);
        int delay = fromHotkey ? 0 : (int)Num(KeyDelayBox, 3, 0, 60);

        int gen = ++_keyGen;
        _keyPending = true;
        for (int s = delay; s > 0 && _keyPending && gen == _keyGen; s--)
        {
            KeyToggleBtn.Content = $"{s} 秒後開始…(再按一次取消)";
            KeyStatus.Text = "請切換到要輸入按鍵的視窗";
            await Task.Delay(1000);
        }
        if (!_keyPending || gen != _keyGen) { UpdateUi(); return; }

        _keyPending = false;
        _lastKeyCount = 0;
        _keyCps = 0;
        _keys.Start(_vk, _keyModeIdx == 1, interval, 0, max);
        UpdateUi();
    }

    // ---------- 畫面更新 ----------
    private void Tick()
    {
        var now = DateTime.UtcNow;
        double dt = (now - _lastTick).TotalSeconds;
        if (dt >= 0.5)
        {
            long c = _clicker.Count, k = _keys.Count;
            _clickCps = (c - _lastClickCount) / dt;
            _keyCps = (k - _lastKeyCount) / dt;
            _lastClickCount = c;
            _lastKeyCount = k;
            _lastTick = now;
        }
        UpdateUi();
    }

    private void UpdateUi()
    {
        if (!_clickPending)
        {
            if (_clicker.IsRunning)
            {
                ClickToggleBtn.Content = "■  停止連點(F6)";
                ClickStatus.Text = $"連點中 · 已點擊 {_clicker.Count:N0} 次 · 約 {_clickCps:N0} 次/秒";
            }
            else
            {
                ClickToggleBtn.Content = "▶  開始連點(F6)";
                ClickStatus.Text = _clicker.StopReason.Length > 0
                    ? $"已停止 · 共點擊 {_clicker.Count:N0} 次({_clicker.StopReason})"
                    : "尚未啟動";
            }
        }

        if (!_keyPending)
        {
            if (_keys.IsRunning)
            {
                KeyToggleBtn.Content = "■  停止連按(F7)";
                KeyStatus.Text = _keys.Holding
                    ? $"按住 {KeyBox.Text} 中…"
                    : $"連按中 · 已按 {_keys.Count:N0} 次 · 約 {_keyCps:N0} 次/秒";
            }
            else
            {
                KeyToggleBtn.Content = "▶  開始連按(F7)";
                KeyStatus.Text = _keys.StopReason.Length > 0
                    ? $"已停止 · 共按 {_keys.Count:N0} 次({_keys.StopReason})"
                    : "尚未啟動";
            }
        }
        UpdateLive();
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    /// <summary>左側儀表:狀態文字 + 顏色、累計數字、主按鈕換成停止樣式、運行中卡片亮綠邊。</summary>
    private void UpdateLive()
    {
        ApplyLive(ClickCard, ClickStateDot, ClickState, ClickToggleBtn, ClickCountText, ClickCpsText,
                  _clicker.IsRunning, _clickPending, _clicker.Count, _clickCps, "累計點擊");
        ApplyLive(KeyCard, KeyStateDot, KeyState, KeyToggleBtn, KeyCountText, KeyCpsText,
                  _keys.IsRunning, _keyPending, _keys.Count, _keyCps, "累計按鍵");
    }

    private void ApplyLive(Border card, Ellipse dot, TextBlock state, Button toggle, TextBlock count, TextBlock cps,
                           bool running, bool pending, long total, double perSec, string idleLabel)
    {
        string key = running ? "Good" : pending ? "Warn" : "TextDim";
        dot.Fill = Res(key);
        state.Foreground = Res(key);
        state.Text = running ? "運行中" : pending ? "倒數中" : "待命";
        count.Text = total.ToString("N0");
        cps.Text = running ? $"{idleLabel} · 約 {perSec:N0} 次/秒" : idleLabel;

        var want = (Style)FindResource(running || pending ? "BtnSoftDanger" : "BtnPrimary");
        if (!ReferenceEquals(toggle.Style, want)) toggle.Style = want;

        if (running)
        {
            card.BorderBrush = Res("Good");
            card.Effect ??= new DropShadowEffect { Color = Color.FromRgb(0x3D, 0xDC, 0x97), BlurRadius = 26, ShadowDepth = 0, Opacity = 0.28 };
        }
        else
        {
            card.ClearValue(Border.BorderBrushProperty);
            card.Effect = null;
        }
    }

    // ---------- 入場動畫 ----------
    /// <summary>每次切到工具箱:標題先滑入,四張卡片再依序浮上來。</summary>
    private void PlayIntro()
    {
        Rise(Hdr, 0);
        int i = 1;
        foreach (UIElement el in Sections.Children) Rise(el, 80 * i++);
    }

    private static void Rise(UIElement el, int delayMs)
    {
        var shift = new TranslateTransform(0, 18);
        el.RenderTransform = shift;
        var begin = TimeSpan.FromMilliseconds(delayMs);
        el.Opacity = 0;
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { BeginTime = begin });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(460))
        {
            BeginTime = begin,
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    // ---------- 客戶端效能 ----------
    private void RefreshClientInfo() =>
        ClientInfo.Text = $"目前偵測到 {ClientToolsService.Count()} 個 Roblox 客戶端";

    private void ShowPerf(string what, int ok, int total)
    {
        RefreshClientInfo();
        PerfResult.Text = total == 0
            ? "沒有運行中的客戶端。"
            : $"{what}:成功 {ok}/{total}" + (ok < total ? "(部分客戶端拒絕存取)" : "");
    }

    private void LowPriority_Click(object sender, RoutedEventArgs e)
    {
        var (ok, total) = ClientToolsService.SetPriority(ProcessPriorityClass.BelowNormal);
        ShowPerf("設為低優先順序", ok, total);
    }

    private void NormalPriority_Click(object sender, RoutedEventArgs e)
    {
        var (ok, total) = ClientToolsService.SetPriority(ProcessPriorityClass.Normal);
        ShowPerf("還原一般優先順序", ok, total);
    }

    private void TrimMemory_Click(object sender, RoutedEventArgs e)
    {
        var (ok, total, freed) = ClientToolsService.TrimMemory();
        ShowPerf($"釋放記憶體(約 {freed} MB)", ok, total);
    }

    private bool _pulsing;

    /// <summary>測試防閒置:對每個運行中的客戶端立刻做一次(切到前景、按空白鍵、切回)。</summary>
    private async void TestAntiIdle_Click(object sender, RoutedEventArgs e)
    {
        if (_pulsing) return;
        _pulsing = true;
        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;
        PerfResult.Text = "測試防閒置中…請不要動滑鼠與鍵盤";
        try
        {
            var (ok, total) = await KeepAliveService.PulseAllAsync();
            RefreshClientInfo();
            PerfResult.Text = total == 0
                ? "沒有運行中的客戶端。"
                : $"防閒置測試:成功 {ok}/{total}" + (ok < total ? "(部分視窗拿不到焦點,請確認沒有被其他程式擋住)" : "");
        }
        catch (Exception ex) { PerfResult.Text = "防閒置測試失敗:" + ex.Message; }
        finally
        {
            _pulsing = false;
            if (btn != null) btn.IsEnabled = true;
        }
    }

    private void MinimizeAll_Click(object sender, RoutedEventArgs e)
    {
        var (ok, total) = ClientToolsService.ShowAll(true);
        ShowPerf("最小化視窗", ok, total);
    }

    private void RestoreAll_Click(object sender, RoutedEventArgs e)
    {
        var (ok, total) = ClientToolsService.ShowAll(false);
        ShowPerf("還原視窗", ok, total);
    }

    // ---------- 清理 ----------
    private static string FormatBytes(long b) =>
        b >= 1024 * 1024 ? $"{b / 1024.0 / 1024.0:N1} MB" : $"{b / 1024.0:N0} KB";

    private bool _cleaning;

    private async void RunClean(string what, Func<ClientToolsService.CleanResult> clean)
    {
        if (_cleaning) return;
        if (MessageBox.Show($"要{what}嗎?", "清理", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _cleaning = true;
        CleanResult.Text = "清理中…";
        try
        {
            // 暫存檔很多時刪檔要好幾秒:放到背景執行,不要凍結整個視窗
            var r = await Task.Run(clean);
            CleanResult.Text = r.Blocked
                ? "請先關閉所有 Roblox 客戶端再清理。"
                : $"{what}完成:刪除 {r.Files:N0} 個檔案,釋放約 {FormatBytes(r.Bytes)}。";
        }
        catch (Exception ex)
        {
            CleanResult.Text = $"清理失敗:{ex.Message}";
        }
        finally { _cleaning = false; }
    }

    private void CleanLogs_Click(object sender, RoutedEventArgs e) =>
        RunClean("清除紀錄檔", ClientToolsService.CleanLogs);

    private void CleanCache_Click(object sender, RoutedEventArgs e) =>
        RunClean("清除下載暫存", ClientToolsService.CleanDownloadCache);
}
