using System.Windows.Media.Animation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

public partial class App : Application
{
    private static readonly HashSet<Window> Hooked = new();
    private static Mutex? _singleInstance;
    private static bool _showingCrash;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 只允許開一份:兩份多開器同時跑會搶同一把 Roblox 鎖,狀態會一直亂跳
        _singleInstance = new Mutex(true, @"Local\RobloxMultiLauncher.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("多開器已經在執行中了。請看看工作列或系統匣,不需要重複開啟。", "已經開啟");
            Shutdown();
            return;
        }
        base.OnStartup(e);
        LoginWindow.SweepStale();   // 清掉上次殘留的登入暫存資料夾
        Services.Fx.Hook();   // 點擊爆裂、掃光、視窗進場
        // 只有第一次使用才顯示歡迎介面與教學,之後直接進主畫面
        if (!UiSettings.Current.WelcomeShown)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;   // 歡迎窗關掉時不要結束程式
            new WelcomeWindow().ShowDialog();
            MainWindow = null;
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            UiSettings.Current.WelcomeShown = true;           // 記住已看過
            UiSettings.Save();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { UiSettings.Flush(); } catch { }
        try { _singleInstance?.ReleaseMutex(); } catch { }
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>意料之外的錯誤:記進紀錄、跳出友善提示,程式繼續跑,而不是直接閃退。</summary>
    private static void ReportCrash(Exception? ex, string where)
    {
        try
        {
            Log(ex, where);
            if (_showingCrash) return;
            _showingCrash = true;
            try
            {
                MessageBox.Show(
                    "剛剛發生了一個意外錯誤,但程式還在運作。\n如果問題一直重複,請把「啟動紀錄」頁的內容回報給作者。\n\n" + (ex?.Message ?? "未知錯誤"),
                    "發生錯誤", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { _showingCrash = false; }
        }
        catch { }
    }

    private static void Log(Exception? ex, string where) =>
        LogStore.Append(new Models.LogEntry { Level = "err", Account = "系統", Message = $"未處理的錯誤({where}):{ex?.GetType().Name} {ex?.Message}" });

    public App()
    {
        DispatcherUnhandledException += (_, e) => { ReportCrash(e.Exception, "UI"); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception, "AppDomain");
        TaskScheduler.UnobservedTaskException += (_, e) => { Log(e.Exception, "Task"); e.SetObserved(); };

        // 所有視窗開啟時:套用外框細節(圓角、邊框),並接上自訂標題列的按鈕。
        // 置頂由各視窗自己決定(主視窗的釘選按鈕、工具箱的開關),這裡不處理。
        // 全域音效引擎(音效 + 背景音樂);缺檔或失敗都會靜默略過
        AudioService.Init();
        Motion.HookButtons();
        Motion.HookSpotlight();
        Loc.Start();   // 介面語言(繁中 / English)

        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler(OnButtonClicked));
        EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.MouseEnterEvent, new MouseEventHandler(OnButtonHover));
    }

    private static void OnButtonClicked(object sender, RoutedEventArgs e)
    {
        // 單選鈕 = 選取音;開關 = 開/關音;其餘按鈕 = 點擊音
        if (sender is RadioButton) AudioService.Play("select");
        else if (sender is ToggleButton tb) AudioService.Play(tb.IsChecked == true ? "toggle_on" : "toggle_off");
        else AudioService.Play("click");
    }

    private static void OnButtonHover(object sender, MouseEventArgs e)
    {
        if (sender is UIElement { IsEnabled: true }) AudioService.Play("hover");
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window w) return;

        // 視窗初次顯示時柔和淡入，避免突兀跳出。
        if (!w.IsLoaded) return;

        // 主視窗開啟 = 電影開場音 + 背景音樂;其他視窗(對話框)= 開啟 / 關閉音
        if (w is MainWindow)
        {
            if (UiSettings.Current.IntroEnabled) AudioService.Play("intro");
            AudioService.StartBgm();
        }
        else
        {
            if (w.Tag as string != "snd") AudioService.Play("open");
            w.Closed += (_, _) => AudioService.Play("close");
        }
        try
        {
            w.Opacity = 0;
            var fade = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(180)))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            w.BeginAnimation(Window.OpacityProperty, fade);
        }
        catch { /* 動畫失敗不影響視窗功能 */ }

        var handle = new WindowInteropHelper(w).Handle;
        if (handle != IntPtr.Zero) Chrome.Apply(handle);

        // 套用 DarkWindow 樣式的視窗:接上範本裡的最小化 / 關閉按鈕
        if (w.Template != null && Hooked.Add(w))
        {
            if (w.Template.FindName("PART_Close", w) is Button close) close.Click += (_, _) => w.Close();
            if (w.Template.FindName("PART_Min", w) is Button min) min.Click += (_, _) => w.WindowState = WindowState.Minimized;
            w.Closed += (_, _) => Hooked.Remove(w);
        }
    }
}
