using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

public partial class MainWindow : Window
{
    private static readonly string[] MutexNames = { "ROBLOX_singletonMutex", "ROBLOX_singletonEvent" };

    private static readonly (string Label, string Hint, bool NeedsValue, string Placeholder)[] JoinUi =
    {
        ("自動配對", "進入系統分配的伺服器。地點編號留空 = 只開啟遊戲程式，不進遊戲。", false, ""),
        ("指定伺服器", "加入某個公開伺服器：需要上方的地點編號，並在下方欄位貼上該伺服器的代碼（長串編號格式）。", true, "伺服器代碼"),
        ("私人伺服器", "貼上私人伺服器的連結（一般連結或分享連結皆可）。", true, "私人伺服器連結"),
        ("跟隨好友", "輸入好友的使用者名稱或數字編號，所有帳號會加入他目前所在的遊戲（需符合平台的好友與隱私設定）。", true, "好友的使用者名稱或編號"),
    };

    private static readonly Regex SafeCode = new("^[A-Za-z0-9_\\-]{1,64}$");
    private static readonly SemaphoreSlim LaunchLock = new(1, 1);
    private static int MaxAttempts => Math.Clamp(UiSettings.Current.MaxAttempts, 1, 8);

    private readonly MutexHolder _mutex = new();
    private readonly ObservableCollection<AccountVm> _accounts = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _failurePromptShown;
    private List<GameEntry> _games = GameStore.Load();
    private int _joinMode;
    private bool _autoArrange { get => UiSettings.Current.AutoArrange; set { UiSettings.Current.AutoArrange = value; UiSettings.Save(); } }

    private static int CooldownSeconds => Math.Clamp(UiSettings.Current.CooldownSeconds, UiSettings.MinCooldown, UiSettings.MaxCooldown); // 每啟動成功一個,要等這麼久才能開下一個
    private int _cooldownLeft;
    private bool _cooldownRunning;
    private bool _launchAllRunning;
    private bool _cancelLaunch;               // 使用者按了「停止啟動」
    private int _batchIndex, _batchTotal;     // 批次啟動進度
    private const string Cancelled = "";      // LaunchAccountAsync 的回傳值:被使用者停止

    public MainWindow()
    {
        InitializeComponent();
        Motion.Aurora(RootGrid);
            Starfield.Attach(RootGrid);
            Christmas.Attach(RootGrid, DockBar);
        Motion.Dock(NavHost);
        Loaded += (_, _) => Cinema.Attach(RootGrid);
        HookTour();
        foreach (var d in AccountStore.Load()) _accounts.Add(new AccountVm(d));
        AccountList.ItemsSource = _accounts;
        InitAccountTools();
        InitConsole();
        VersionText.Text = "v" + AppConfig.VersionText;
        VersionText.Cursor = System.Windows.Input.Cursors.Hand;   // 點版本號 = 開啟更新日誌
        VersionText.ToolTip = "查看更新日誌";
        VersionText.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; ChangelogWindow.Open(this, false); };
        Topmost = UiSettings.Current.MainTopmost;
        UpdatePinUi();
        UpdateAudioUi();
        bool introOn = UiSettings.Current.IntroEnabled || !SkipIntro();
        SettingsPage.SettingChanged += OnSettingChanged;
        AudioBtn.MouseWheel += AudioBtn_MouseWheel;
        _volumeLabelTimer.Tick += (_, _) => { _volumeLabelTimer.Stop(); UpdateAudioUi(); };

        Loaded += (_, _) =>
        {
            Loc.Sweep(this);
            if (AccountStore.LoadFailed)
                Dispatcher.BeginInvoke(new Action(() => MessageBox.Show(
                    "帳號資料檔暫時讀不到(可能被防毒或雲端備份軟體鎖住),帳號清單因此是空的。\n為了不蓋掉原本的資料,這次執行期間不會儲存帳號變更。\n請關閉其他可能鎖住檔案的程式後,重新開啟本軟體。",
                    "帳號資料讀取失敗", MessageBoxButton.OK, MessageBoxImage.Warning)));
            if (introOn) BuildIntroFx();
            _ = ShowAudioHintAsync(introOn ? 4000 : 900);
            ToolsPage.Attach(this);
            GamesPage.PlaceSelected += id => _ = PlayFromExploreAsync(id);
            TryAcquire();
            ApplyJoinMode();
            UpdateAutoArrangeText();
            InitAntiIdleAll();
            InitEco();
            InitInsights();
            LogPage.StatsRequested += OpenStats;
            RefreshPresetBar();
            UpdateGameName();
            Refresh();
            _timer.Tick += (_, _) => { Refresh(); CheckAutoMutexStatus(); };
            _timer.Start();
            _ = LoadProfilesAsync();
            UpdateService.StartAuto();   // 背景檢查 GitHub 有沒有新版本
            _ = ShowWhatsNewAsync(introOn ? 7000 : 2000);   // 更新後第一次開啟:告訴使用者這次改了什麼
        };
        Closed += (_, _) => { FinalizeInsights(); _timer.Stop(); ToolsPage.OnHidden(); LogPage.OnHidden(); _mutex.Dispose(); AudioService.Shutdown(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Chrome.Apply(new WindowInteropHelper(this).Handle);
    }

    // ---------- 自訂標題列 ----------
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        bool max = WindowState == WindowState.Maximized;
        // 無邊框視窗最大化時會往螢幕外溢出一圈,內縮補回來
        RootGrid.Margin = max ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        MaxBtn.Content = max ? "\uE923" : "\uE922";
    }

    private void UpdatePinUi()
    {
        PinBtn.Content = Topmost ? "\uE840" : "\uE718";
        PinBtn.Foreground = Res(Topmost ? "Accent" : "TextDim");
        PinBtn.ToolTip = Topmost ? "取消視窗置頂" : "視窗置頂";
    }

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        UiSettings.Current.MainTopmost = Topmost;
        UiSettings.Save();
        UpdatePinUi();
        if (_page == "settings") SettingsPage.LoadValues();
        ShowToast(Topmost ? "視窗已置頂,會浮在其他視窗上面" : "已取消視窗置頂", "mute");
    }

    // ---------- 設定頁 ----------
    private void OnSettingChanged(string key)
    {
        switch (key)
        {
            case "topmost": Topmost = UiSettings.Current.MainTopmost; UpdatePinUi(); break;
            case "audio": UpdateAudioUi(); break;
            case "arrange": UpdateAutoArrangeText(); break;
            case "language": UpdatePinUi(); UpdateAudioUi(); Refresh(); break;
            case "welcome": ReplayWelcome(); break;
            case "changelog": ChangelogWindow.Open(this, false); break;
            case "stats": OpenStats(); break;
        }
    }

    /// <summary>更新後第一次開啟,等開場動畫播完再跳出「這次更新了什麼」。</summary>
    private async Task ShowWhatsNewAsync(int delayMs)
    {
        if (Changelog.Unseen().Count == 0) return;
        await Task.Delay(delayMs);
        if (!IsVisible || WelcomeWindow.TourRequested) return;
        ChangelogWindow.Open(this, true);
    }

    /// <summary>設定頁的「重新導覽歡迎介面」:再播一次歡迎畫面,選了「開始導覽」就在主畫面上走一遍功能導覽。</summary>
    private void ReplayWelcome()
    {
        WelcomeWindow.TourRequested = false;
        new WelcomeWindow { Owner = this, Topmost = Topmost }.ShowDialog();

        // 歡迎畫面裡可能換了語言:設定頁與標題列要跟著更新
        UpdatePinUi(); UpdateAudioUi(); Refresh();
        SettingsPage.LoadValues();

        if (WelcomeWindow.TourRequested) StartTour();
    }

    /// <summary>設定裡關閉開場動畫時:拿掉開場時間軸,主介面直接顯示。成功回傳 true。</summary>
    private bool SkipIntro()
    {
        try
        {
            bool removed = false;
            foreach (var tr in RootGrid.Triggers.OfType<EventTrigger>())
            {
                var bs = tr.Actions.OfType<BeginStoryboard>()
                    .FirstOrDefault(b => b.Storyboard.Children.Any(t => Storyboard.GetTargetName(t) == "IntroGlow"));
                if (bs == null) continue;
                tr.Actions.Remove(bs);
                removed = true;
                break;
            }
            if (!removed) return false;
            Intro.Visibility = Visibility.Collapsed;
            Shell.Opacity = 1;
            SideBar.Opacity = 1; SideT.X = 0;
            HeaderPanel.Opacity = 1; HeaderT.Y = 0;
            StatusBarHost.Opacity = 1; StatusBarT.Y = 0;
            NavHost.Opacity = 1; NavT.Y = 0;
            ListHost.Opacity = 1; ListT.Y = 0;
            return true;
        }
        catch { return false; }
    }

    // ---------- 開場動畫的程式碼特效(標題逐字、火花、飄浮光點)----------
    private void BuildIntroFx()
    {
        try
        {
            var rnd = new Random(7);
            static Color Lerp(Color a, Color b, double f) => Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var st = IntroStyles.Pick();   // 隨機(或設定固定)的開場風格
            if (!st.IsClassic) ApplyIntroPalette(st);

            // 標題:逐字落下,之後白光從左掃到右(對應音效的琶音與光波)
            const string title = "展-RBLX多開器";
            var cA = st.TitleA;
            var cB = st.TitleB;
            for (int i = 0; i < title.Length; i++)
            {
                var col = Lerp(cA, cB, i / (double)(title.Length - 1));
                var brush = new SolidColorBrush(col);
                var tt = new TranslateTransform();
                var tsc = new ScaleTransform(1, 1);
                var tb = new TextBlock
                {
                    Text = title[i].ToString(), FontSize = 28, FontWeight = FontWeights.Bold,
                    Foreground = brush, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new TransformGroup { Children = { tsc, tt } },
                };
                IntroTitle.Children.Add(tb);
                var begin = TimeSpan.FromSeconds(0.95 + i * 0.065);
                AnimateLetter(st.TitleMode, tb, tsc, tt, begin, i, rnd);
                brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(col, Colors.White, TimeSpan.FromMilliseconds(170))
                {
                    BeginTime = TimeSpan.FromSeconds(2.35 + i * 0.06), AutoReverse = true,
                });
            }

            // 火花:撞擊瞬間從 logo 中心向外迸出
            Color[] sc = st.Sparks;
            for (int i = 0; i < 44; i++)
            {
                double ang = rnd.NextDouble() * Math.PI * 2, dist = 70 + rnd.NextDouble() * 210, size = 2 + rnd.NextDouble() * 4;
                double dur = 0.7 + rnd.NextDouble() * 0.8;
                var begin = TimeSpan.FromSeconds(0.85 + rnd.NextDouble() * 0.04);
                var move = new TranslateTransform();
                var shrink = new ScaleTransform(1, 1);
                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = size, Height = size, Fill = new SolidColorBrush(sc[rnd.Next(sc.Length)]), Opacity = 0,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new TransformGroup { Children = { shrink, move } },
                };
                System.Windows.Controls.Canvas.SetLeft(dot, 88 - size / 2);
                System.Windows.Controls.Canvas.SetTop(dot, 88 - size / 2);
                IntroSparks.Children.Add(dot);
                var d = TimeSpan.FromSeconds(dur);
                move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Math.Cos(ang) * dist, d) { BeginTime = begin, EasingFunction = ease });
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Math.Sin(ang) * dist + 36, d) { BeginTime = begin, EasingFunction = ease });
                dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, d) { BeginTime = begin, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
                shrink.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.2, d) { BeginTime = begin });
                shrink.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0.2, d) { BeginTime = begin });
            }

            // 進度條下方的狀態文字(用程式碼動畫,才能跟著語言)
            var status = new ObjectAnimationUsingKeyFrames();
            status.KeyFrames.Add(new DiscreteObjectKeyFrame(Loc.T("載入音效引擎…"), KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.5))));
            status.KeyFrames.Add(new DiscreteObjectKeyFrame(Loc.T("檢查多開狀態…"), KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.95))));
            status.KeyFrames.Add(new DiscreteObjectKeyFrame(Loc.T("準備就緒"), KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.4))));
            IntroStatus.BeginAnimation(TextBlock.TextProperty, status);

            // 背景飄浮光點
            double w = ActualWidth > 100 ? ActualWidth : 1280, h = ActualHeight > 100 ? ActualHeight : 860;
            for (int i = 0; i < 46; i++)
            {
                double size = 1.5 + rnd.NextDouble() * 2.2, x = rnd.NextDouble() * w, y = h * (0.35 + rnd.NextDouble() * 0.65);
                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = size, Height = size, Opacity = 0,
                    Fill = new SolidColorBrush(rnd.Next(3) == 0 ? st.DustB : st.DustA),
                };
                System.Windows.Controls.Canvas.SetLeft(dot, x);
                System.Windows.Controls.Canvas.SetTop(dot, y);
                IntroDust.Children.Add(dot);
                var begin = TimeSpan.FromSeconds(rnd.NextDouble() * 1.0);
                dot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.25 + rnd.NextDouble() * 0.5, TimeSpan.FromSeconds(0.9 + rnd.NextDouble()))
                    { BeginTime = begin, AutoReverse = true, RepeatBehavior = new RepeatBehavior(2) });
                dot.BeginAnimation(System.Windows.Controls.Canvas.TopProperty, new DoubleAnimation(y, y - 90 - rnd.NextDouble() * 160, TimeSpan.FromSeconds(3.6))
                    { BeginTime = begin });
            }

            // 非經典風格:加上程式繪製的特效層(躍遷 / 故障 / 數位雨 / 聚能)
            if (!st.IsClassic && SystemParameters.ClientAreaAnimation) IntroFxLayer.Attach(Intro, st, IntroLogo);
        }
        catch { /* 特效失敗不影響主程式 */ }
    }

    // ---------- 音效與音樂 ----------
    private bool _eqOn;

    private void UpdateAudioUi()
    {
        var u = UiSettings.Current;
        bool muted = !u.BgmOn && !u.SfxOn;
        AudioIcon.Text = muted ? "\uE74F" : "\uE767";
        AudioLabel.Text = muted ? "已靜音" : "音效";
        AudioBtn.Tag = muted ? "muted" : null;
        AudioBtn.ToolTip = muted ? "音效與音樂(已全部關閉)- 點一下調整" : "音效與音樂設定(滾輪調音量)";
        AudioEq.Visibility = muted ? Visibility.Collapsed : Visibility.Visible;

        // 背景音樂開著時,三條等化器會跳動;只開音效時靜止
        bool eq = !muted && u.BgmOn;
        if (eq == _eqOn) return;
        _eqOn = eq;
        var bars = new[] { EqS1, EqS2, EqS3 };
        double[] secs = { 0.52, 0.78, 0.63 };
        for (int i = 0; i < bars.Length; i++)
        {
            if (eq)
                bars[i].BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromSeconds(secs[i]))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase(),
                });
            else
            {
                bars[i].BeginAnimation(ScaleTransform.ScaleYProperty, null);
                bars[i].ScaleY = 0.4 + 0.15 * i;
            }
        }
    }

    // 第一次使用時,開場動畫結束後彈出提示,指向「音效」按鈕
    private async Task ShowAudioHintAsync(int delayMs = 4000)
    {
        try
        {
            if (UiSettings.Current.AudioHintShown) return;
            UiSettings.Current.AudioHintShown = true;
            UiSettings.Save();
            await Task.Delay(delayMs);

            AudioHint.Visibility = Visibility.Visible;
            AudioHint.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
            AudioHintT.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(500))
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 } });
            AudioService.Play("info");

            // 按鈕彈跳 3 下吸引注意
            var st = new ScaleTransform(1, 1);
            AudioBtn.RenderTransform = st;
            var bounce = new DoubleAnimation(1, 1.14, TimeSpan.FromMilliseconds(260))
                { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), EasingFunction = new SineEase() };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, bounce);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, bounce);

            await Task.Delay(8000);
            HideAudioHint();
        }
        catch { }
    }

    private void HideAudioHint()
    {
        if (AudioHint.Visibility != Visibility.Visible) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
        fade.Completed += (_, _) => AudioHint.Visibility = Visibility.Collapsed;
        AudioHint.BeginAnimation(OpacityProperty, fade);
    }

    private const string FeedbackUrl = "https://zahisgood-spec.github.io/ZAH-RBLX-Launcher/feedback/";

    private void Feedback_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(FeedbackUrl) { UseShellExecute = true }); }
        catch
        {
            try { Clipboard.SetText(FeedbackUrl); } catch { }
            MessageBox.Show(Loc.T("無法自動開啟瀏覽器,網址已複製到剪貼簿,請自己貼到瀏覽器開啟。") + "\n" + FeedbackUrl,
                            Loc.T("意見箱"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AudioBtn_Click(object sender, RoutedEventArgs e)
    {
        HideAudioHint();
        AudioPopup.Show(AudioBtn, () => { UpdateAudioUi(); if (_page == "settings") SettingsPage.LoadValues(); });
    }

    // ---------- 滾輪調主音量 ----------
    private readonly DispatcherTimer _volumeLabelTimer = new() { Interval = TimeSpan.FromSeconds(1.2) };

    private void AudioBtn_MouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        var u = UiSettings.Current;
        u.MasterVolume = Math.Clamp(Math.Round(u.MasterVolume + (e.Delta > 0 ? 0.05 : -0.05), 2), 0, 1);
        UiSettings.SaveSoon();
        AudioLabel.Text = $"{(int)Math.Round(u.MasterVolume * 100)}%";
        _volumeLabelTimer.Stop(); _volumeLabelTimer.Start();
        AudioService.Play("select");
        if (_page == "settings") SettingsPage.LoadValues();
        e.Handled = true;
    }

    // ---------- 快捷鍵:Ctrl+1~5 換頁、Ctrl+M 靜音 ----------
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control || e.IsRepeat) return;
        string? page = e.Key switch
        {
            System.Windows.Input.Key.D1 => "accounts",
            System.Windows.Input.Key.D2 => "games",
            System.Windows.Input.Key.D3 => "tools",
            System.Windows.Input.Key.D4 => "themes",
            System.Windows.Input.Key.D5 => "log",
            System.Windows.Input.Key.D6 => "settings",
            _ => null,
        };
        if (e.Key == System.Windows.Input.Key.K) { Palette.Toggle(RootGrid, PaletteItems()); e.Handled = true; return; }
        if (page != null) { ShowPage(page); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.M)
        {
            bool unmuted = AudioService.ToggleMute();
            UiSettings.Save();
            UpdateAudioUi();
            if (_page == "settings") SettingsPage.LoadValues();
            ShowToast(unmuted ? "已取消靜音" : "已全部靜音", "mute");
            e.Handled = true;
        }
    }

    // ---------- Ctrl+K 指令面板 ----------
    private (string Title, string Hint, Action Run)[] PaletteItems() => BasePaletteItems().Concat(GroupPaletteItems()).Concat(PresetPaletteItems()).ToArray();

    private (string Title, string Hint, Action Run)[] BasePaletteItems() => new (string, string, Action)[]
    {
        ("前往 帳號(主頁)", "accounts home Ctrl+1", () => ShowPage("accounts")),
        ("前往 遊戲", "games explore Ctrl+2", () => ShowPage("games")),
        ("前往 工具箱", "tools Ctrl+3", () => ShowPage("tools")),
        ("前往 紀錄", "log history Ctrl+4", () => ShowPage("log")),
        ("前往 設定", "settings Ctrl+5", () => ShowPage("settings")),
        ("前往 主題商店", "themes theme store skin Ctrl+6", () => ShowPage("themes")),
        ("使用統計", "stats statistics usage hours playtime 統計 時數 遊玩 掉線", () => OpenStats()),
        ("全部啟動 / 停止批次", "launch all start", () => LaunchAll_Click(this, new RoutedEventArgs())),
        ("排列所有 Roblox 視窗", "arrange windows tile", () => Arrange_Click(this, new RoutedEventArgs())),
        ("關閉所有 Roblox", "kill all close", () => KillAll_Click(this, new RoutedEventArgs())),
        ("切換視窗置頂", "pin topmost", () => PinBtn_Click(this, new RoutedEventArgs())),
        ("下一個主題", "theme skin color next 換膚 主題 配色", () =>
        {
            var t = Themes.Next();
            ThemesPage.Refresh();
            ShowToast(string.Format(Loc.T("主題:{0}"), Loc.IsEn ? t.En : t.Zh), "ok");
        }),
        ("靜音 / 取消靜音", "mute audio sound Ctrl+M", () =>
        {
            bool unmuted = AudioService.ToggleMute();
            UiSettings.Save();
            UpdateAudioUi();
            ShowToast(unmuted ? "已取消靜音" : "已全部靜音", "mute");
        }),
    };

    // 批次啟動到一半關閉視窗:先確認
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && _launchAllRunning && MessageBox.Show("還有帳號正在排隊啟動,確定要關閉嗎?", "正在批次啟動",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            e.Cancel = true;
    }

    private void MinBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaxBtn_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    // ---------- 提示訊息(Toast):不擋住操作、幾秒後自動消失 ----------
    private Brush Res(string key) => (Brush)FindResource(key);

    private async void ShowToast(string message, string kind = "info")
    {
        message = Loc.T(message);
        string snd = kind switch { "ok" => "ok", "warn" => "warn", "err" => "error", "mute" => "", _ => "info" };
        if (snd.Length > 0) AudioService.Play(snd);
        string glyph, color;
        switch (kind)
        {
            case "ok": glyph = "\uE73E"; color = "Good"; break;
            case "warn": glyph = "\uE7BA"; color = "Warn"; break;
            case "err": glyph = "\uE711"; color = "Danger"; break;
            default: glyph = "\uE946"; color = "Accent"; break;
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 16, Foreground = Res(color),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
        });
        row.Children.Add(new TextBlock
        {
            Text = message, Foreground = Res("TextMain"), FontSize = 13, MaxWidth = 340,
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        });

        var slide = new TranslateTransform(60, 0);
        var timeLeft = new ScaleTransform(1, 1);
        var body = new StackPanel();
        body.Children.Add(row);
        body.Children.Add(new Border
        {
            Height = 3, CornerRadius = new CornerRadius(2), Background = Res(color),
            Margin = new Thickness(0, 10, 0, 0), RenderTransform = timeLeft,
        });
        var card = new Border
        {
            Background = Res("CardGrad"),
            BorderBrush = Res("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 20, 12),
            Margin = new Thickness(0, 8, 0, 0),
            Child = body,
            Opacity = 0,
            RenderTransform = slide,
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.5, Color = Colors.Black },
        };
        while (ToastHost.Children.Count >= 4) ToastHost.Children.RemoveAt(0); // 同時最多 4 則,避免狂按時堆滿畫面
        ToastHost.Children.Add(card);

        card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(60, 0, TimeSpan.FromMilliseconds(460))
        {
            EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut },
        });
        timeLeft.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(3200)));

        await Task.Delay(3200);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300));
        fade.Completed += (_, _) => ToastHost.Children.Remove(card);
        card.BeginAnimation(OpacityProperty, fade);
    }

    private static void Log(string level, string who, string message) =>
        LogStore.Append(new LogEntry { Level = level, Account = who, Message = message });

    // ---------- 鎖 ----------
    private void TryAcquire()
    {
        _mutex.Dispose();
        bool acquired = _mutex.Acquire(MutexNames);

        if (acquired)
        {
            StatusDot.Fill = (Brush)FindResource("Good");
            StatusHalo.Fill = StatusDot.Fill;
            StatLock.Text = "已準備好";
            StatLock.Foreground = StatusDot.Fill;
            MutexStatus.Text = "多開功能已準備好";
            MutexHint.Text = "狀態會自動每秒檢查，現在可以直接啟動遊戲。";
            CloseRobloxButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            StatusDot.Fill = (Brush)FindResource("Warn");
            StatusHalo.Fill = StatusDot.Fill;
            StatLock.Text = "需要檢查";
            StatLock.Foreground = StatusDot.Fill;
            MutexStatus.Text = "目前無法準備多開功能";
            MutexHint.Text = "程式正在自動檢查。如果仍無法準備好，請按下方按鈕關閉遊戲視窗，再重新檢查。";
            CloseRobloxButton.Visibility = Visibility.Visible;
        }
    }

    // 程式啟動後會由計時器每秒自動檢查；不需要使用者按「檢查」按鈕。
    // 只有使用者明確按下「關閉 Roblox」時，才會關閉遊戲程序。
    private void CheckAutoMutexStatus()
    {
        if (_mutex.IsHeld)
        {
            _failurePromptShown = false;
            CloseRobloxButton.Visibility = Visibility.Collapsed;
            return;
        }

        TryAcquire();
    }

    private void CloseRobloxAndRetry_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "要關閉目前所有 Roblox 遊戲視窗並重新檢查多開功能嗎？\n\n請先確認已儲存遊戲進度。",
            "關閉 Roblox 並重新檢查",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes) return;

        ForgetAllWatches();
        MarkAllExpectedExit();
        ClientProcessService.KillAll();
        _mutex.Dispose();
        TryAcquire();
        Refresh();
        if (_mutex.IsHeld)
            ShowToast("已準備好，可以啟動遊戲。", "ok");
        else
            ShowToast("仍無法準備好，請關閉其他多開工具後稍候自動重試。", "warn");
    }

    // ---------- 狀態刷新 ----------
    private void Refresh()
    {
        var live = ClientProcessService.List();
        var pids = live.Select(r => r.Pid).ToHashSet();
        foreach (var a in _accounts)
            if (a.Pid != 0 && !pids.Contains(a.Pid)) { a.Pid = 0; OnClientEnded(a); }
        ClientCount.Text = live.Count.ToString();
        AccountCount.Text = _accounts.Count.ToString();
        StatAccounts.Text = AccountCount.Text;
        if (StatRunning.Text != live.Count.ToString()) Bump(StatRunning);
        StatRunning.Text = live.Count.ToString();
        EmptyState.Visibility = _accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>數字改變時彈一下,讓人注意到。</summary>
    private static void Bump(FrameworkElement el)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var s = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = s;
        var pop = new DoubleAnimation(1.8, 1, TimeSpan.FromMilliseconds(520))
        { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    // ---------- 帳號資料與頭像 ----------
    private void SaveAccounts()
    {
        if (!AccountStore.Save(_accounts.Select(a => a.Data)))
            ShowToast("無法儲存帳號資料(磁碟已滿或檔案被其他程式鎖住)", "warn");
        RefreshPresetBar();   // 帳號增減後,組合上的帳號數量要跟著更新
    }

    /// <summary>補齊舊帳號缺的 UserId,同步最新的顯示名稱,並載入頭像。</summary>
    private async Task LoadProfilesAsync()
    {
        bool changed = false;
        try
        {
            foreach (var a in _accounts.Where(a => a.Data.UserId == 0).ToList())
            {
                try
                {
                    var u = await RobloxAuth.GetUserAsync(AccountStore.Decrypt(a.Data.Cookie));
                    a.Data.UserId = u.Id; a.Data.Name = u.Name; a.Data.DisplayName = u.DisplayName;
                    a.RefreshProfile();
                    changed = true;
                }
                catch { }
                await Task.Delay(500);
            }

            var ids = _accounts.Select(a => a.Data.UserId).Where(i => i != 0).ToList();
            if (ids.Count == 0) { if (changed) SaveAccounts(); return; }

            var users = await RobloxPublicApi.GetUsersByIdsAsync(ids);
            foreach (var a in _accounts)
            {
                if (!users.TryGetValue(a.Data.UserId, out var u)) continue;
                if (a.Data.Name != u.Name || a.Data.DisplayName != u.Display)
                {
                    a.Data.Name = u.Name; a.Data.DisplayName = u.Display;
                    a.RefreshProfile();
                    changed = true;
                }
            }
            if (changed) SaveAccounts();

            var heads = await RobloxPublicApi.GetHeadshotsAsync(ids);
            foreach (var a in _accounts)
                if (heads.TryGetValue(a.Data.UserId, out var url)) a.SetAvatar(url);
        }
        catch
        {
            /* 頭像抓不到不影響使用;但已經補到的帳號資料要存起來 */
            if (changed) { try { SaveAccounts(); } catch { } }
        }
    }

    private void AddAccount_Click(object sender, RoutedEventArgs e) => AddAccount(null);

    /// <summary>target 不是 null = 從右鍵選單「重新登入」進來:登入的必須是同一個帳號。</summary>
    private void AddAccount(AccountVm? target)
    {
        AccountData? result = null;
        var login = new LoginWindow { Owner = this, Topmost = Topmost };
        if (login.ShowDialog() == true) result = login.Result;
        else if (login.InitFailed)
        {
            MessageBox.Show("無法開啟內建登入視窗(可能沒有安裝 WebView2 Runtime),改用手動貼上 Cookie。", "改用手動新增");
            var manual = new AddAccountWindow { Owner = this, Topmost = Topmost };
            if (manual.ShowDialog() == true) result = manual.Result;
        }
        if (result == null) return;

        if (target != null)
        {
            bool same = target.Data.UserId != 0
                ? result.UserId == target.Data.UserId
                : string.Equals(result.Name, target.Data.Name, StringComparison.OrdinalIgnoreCase);
            if (!same && MessageBox.Show(
                    $"你登入的是「{result.Name}」,不是「{target.Title}」。\n要把「{result.Name}」新增 / 更新到清單嗎?\n(「{target.Title}」的登入資訊不會被更新)",
                    "不是同一個帳號", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        }

        var existing = _accounts.FirstOrDefault(a =>
            (result.UserId != 0 && a.Data.UserId == result.UserId) || a.Data.Name == result.Name);
        if (existing != null)
        {
            existing.Data.Cookie = result.Cookie; // 同一個帳號:更新 Cookie
            existing.Data.Name = result.Name;
            existing.Data.UserId = result.UserId;
            existing.Data.DisplayName = result.DisplayName;
            existing.RefreshProfile();
            ShowToast("這個帳號已經在清單裡,已更新它的登入資訊", "ok");
        }
        else
        {
            _accounts.Add(new AccountVm(result));
            ApplyCooldown();
            ShowToast($"已新增帳號「{(string.IsNullOrEmpty(result.DisplayName) ? result.Name : result.DisplayName)}」", "ok");
        }
        SaveAccounts();
        Refresh();
        _ = LoadProfilesAsync();
    }

    private void DeleteRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AccountVm acc }) return;
        if (acc.Busy)   // 啟動流程還在跑:刪掉的話客戶端仍會被開起來,卻不在清單裡
        {
            ShowToast("這個帳號正在啟動中,請等它完成或先停止啟動再刪除", "warn");
            return;
        }
        if (MessageBox.Show($"要刪除帳號「{acc.Title}」嗎?\n(不會關閉已開啟的客戶端)", "刪除帳號",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        ForgetWatch(acc);
        EndSession(acc.Data.Id, "closed");   // 客戶端可能還開著,但帳號已經不在清單裡,遊玩時段先結算
        _accounts.Remove(acc);
        SaveAccounts();
        Refresh();
    }

    // ---------- 遊戲清單與進入方式 ----------
    /// <summary>成功啟動後記進「繼續遊玩」。只開 Roblox / 跟隨好友沒有固定的遊戲,不記錄。</summary>
    private void RecordRecent(JoinTarget target)
    {
        if (target.Kind is JoinKind.App or JoinKind.Follow || target.PlaceId.Length == 0) return;
        RecentStore.Record(target.PlaceId, KnownGameName(target.PlaceId) ?? "");
        // 成功進入遊戲後,如果還沒收藏,問一次要不要收藏(同一個遊戲每次開程式只問一次)
        string pid = target.PlaceId;
        Dispatcher.BeginInvoke(new Action(() => _ = OfferFavoriteAsync(pid)));
    }

    private readonly HashSet<string> _favAsked = new();
    // 查過但沒結果的 Place ID:60 秒內不重查,之後允許再試(可能只是剛好斷網)
    private readonly Dictionary<string, DateTime> _nameLookupDone = new();
    private bool LookupRecentlyDone(string id) =>
        _nameLookupDone.TryGetValue(id, out var t) && DateTime.UtcNow - t < TimeSpan.FromSeconds(60);

    private bool IsFavorite(string placeId) => _games.Any(g => g.PlaceId == placeId);

    /// <summary>確保知道遊戲名稱(查不到就回傳 null)。</summary>
    private async Task<string?> EnsureGameNameAsync(string placeId)
    {
        var known = KnownGameName(placeId);
        if (known != null) return known;
        try { await GameCatalog.ResolveAsync(new[] { placeId }); } catch { }
        return KnownGameName(placeId);
    }

    private async Task OfferFavoriteAsync(string placeId)
    {
        if (IsFavorite(placeId) || !_favAsked.Add(placeId)) return;
        string name = await EnsureGameNameAsync(placeId) ?? $"遊戲 {placeId}";
        if (IsFavorite(placeId)) return;
        var r = MessageBox.Show($"已進入「{name}」。\n要把它加入收藏嗎?之後可以在探索遊戲的「我的收藏」一鍵進入。",
            "加入收藏", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes) await AddFavoriteAsync(placeId);
    }

    private async Task AddFavoriteAsync(string placeId)
    {
        if (IsFavorite(placeId)) return;
        string? known = await EnsureGameNameAsync(placeId);
        string name = known ?? $"遊戲 {placeId}";   // 只用在提示文字,不寫進收藏
        _games = GameStore.Load();
        if (!_games.Any(g => g.PlaceId == placeId))
        {
            // 查不到名稱就存空字串:之後 API 查得到時,探索頁的卡片才會自動補上真正的名稱
            _games.Add(new GameEntry { Name = known ?? "", PlaceId = placeId });
            if (!GameStore.Save(_games))
            {
                _games.RemoveAll(g => g.PlaceId == placeId);
                ShowToast("無法儲存收藏(磁碟已滿或檔案被其他程式鎖住)", "warn");
                return;
            }
        }
        UpdateGameName();
        ShowToast($"已收藏「{name}」", "ok");
    }

    private async void FavAdd_Click(object sender, RoutedEventArgs e)
    {
        string id = PlaceIdBox.Text.Trim();
        if (id.Length > 0 && IsDigits(id)) await AddFavoriteAsync(id);
    }

    /// <summary>用收藏、最近遊玩、探索頁查過的資料找遊戲名稱;都沒有就回傳 null。</summary>
    private string? KnownGameName(string placeId)
    {
        var fav = _games.FirstOrDefault(g => g.PlaceId == placeId)?.Name;
        if (!string.IsNullOrWhiteSpace(fav)) return fav;
        var recent = RecentStore.Load().FirstOrDefault(r => r.PlaceId == placeId)?.Name;
        if (!string.IsNullOrWhiteSpace(recent)) return recent;
        var cached = GameCatalog.Cached(placeId)?.Name;
        return string.IsNullOrWhiteSpace(cached) ? null : cached;
    }

    private void UpdateGameName()
    {
        string id = PlaceIdBox.Text.Trim();
        FavAddBtn.Visibility = Visibility.Collapsed;
        if (id.Length == 0) { GameNameText.Text = "← 輸入遊戲地點編號，或按「選擇」挑選遊戲（留空 = 只開啟遊戲程式）"; return; }
        if (!IsDigits(id)) { GameNameText.Text = "地點編號只能是數字"; return; }

        string? name = KnownGameName(id);
        if (name != null)
        {
            bool fav = IsFavorite(id);
            GameNameText.Text = fav ? name : $"{name}(未收藏)";
            FavAddBtn.Visibility = fav ? Visibility.Collapsed : Visibility.Visible;
            return;
        }

        if (LookupRecentlyDone(id))
        {
            GameNameText.Text = "(查不到遊戲名稱,可能不是公開遊戲)";
            FavAddBtn.Visibility = Visibility.Visible;
            return;
        }

        GameNameText.Text = "正在查詢遊戲名稱…";
        ScheduleLookup(id);
    }

    // 輸入 9 位數不要發 9 次請求,也不要把打到一半的垃圾 ID 塞進快取:停手 0.4 秒後才查
    private readonly DispatcherTimer _lookupTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _lookupTimerHooked;
    private string _pendingLookupId = "";
    private readonly HashSet<string> _lookupInFlight = new();

    private void ScheduleLookup(string id)
    {
        _pendingLookupId = id;
        if (!_lookupTimerHooked)
        {
            _lookupTimerHooked = true;
            _lookupTimer.Tick += (_, _) =>
            {
                _lookupTimer.Stop();
                string pending = _pendingLookupId;
                if (PlaceIdBox.Text.Trim() != pending) return;   // 使用者又改了,等下一輪
                if (LookupRecentlyDone(pending) || KnownGameName(pending) != null) return;
                if (!_lookupInFlight.Add(pending)) return;       // 同一個 ID 已經在查了
                _ = LookupNameAsync(pending);
            };
        }
        _lookupTimer.Stop();
        _lookupTimer.Start();
    }

    private async Task LookupNameAsync(string id)
    {
        try { await EnsureGameNameAsync(id); }
        finally { _lookupInFlight.Remove(id); }
        _nameLookupDone[id] = DateTime.UtcNow;
        if (PlaceIdBox.Text.Trim() == id) UpdateGameName(); // 使用者沒有在查詢期間改掉 ID 才更新
    }

    private void PlaceIdBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (GameNameText != null) UpdateGameName();
    }

    // ---------- 從探索頁直接進入遊戲 ----------
    /// <summary>
    /// 探索頁按下啟動:填入 Place ID,跳出選擇視窗 ——
    /// 「目前帳號」= 用電腦上已登入的 Roblox 直接進入;
    /// 「我軟體上的帳號」= 勾選帳號後依序啟動(每個間隔冷卻秒數)。
    /// </summary>
    private async Task PlayFromExploreAsync(string placeId)
    {
        _joinMode = 0;
        JoinAutoRadio.IsChecked = true;
        PlaceIdBox.Text = placeId;

        if (!_mutex.IsHeld) { ShowPage("accounts"); await BuildTargetAsync(); return; } // 會跳出「多開尚未就緒」提示

        var dlg = new LaunchChoiceWindow(placeId, _accounts.ToList());
        if (dlg.ShowDialog() != true) return;

        if (dlg.UseCurrent)
        {
            QuickLaunch_Click(this, new RoutedEventArgs());
            return;
        }

        ShowPage("accounts");
        if (_launchAllRunning)
        {
            ShowToast("目前正在批次啟動中,請稍後再試", "warn");
            return;
        }
        // 先鎖住再等待:解析分享連結可能要好幾秒,期間不能讓第二條佇列溜進來(跟「全部啟動」的做法一致)
        _launchAllRunning = true; UpdateLaunchAllText();
        JoinTarget? target = null;
        try { target = await BuildTargetAsync(); } catch { }
        if (target == null) { _launchAllRunning = false; _cancelLaunch = false; UpdateLaunchAllText(); return; }
        AudioService.Play("launch");
        await LaunchQueueAsync(dlg.SelectedAccounts, target);
    }

    private void PickGame_Click(object sender, RoutedEventArgs e) => ShowPage("games");

    private void ApplyJoinMode()
    {
        var ui = JoinUi[_joinMode];
        JoinHint.Text = ui.Hint;
        JoinValueBox.Visibility = ui.NeedsValue ? Visibility.Visible : Visibility.Collapsed;
        JoinValueBox.ToolTip = ui.Placeholder;
    }

    private void JoinRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return; // 視窗初始化時 IsChecked 會先觸發一次,略過
        if (sender is RadioButton { Tag: string t } && int.TryParse(t, out int i) && i >= 0 && i < JoinUi.Length)
        {
            _joinMode = i;
            JoinValueBox.Text = "";
            ApplyJoinMode();
        }
    }

    private static bool IsDigits(string s) => s.All(c => c is >= '0' and <= '9');

    /// <summary>依畫面設定組出要加入的目標;格式不對會跳提示並回傳 null。</summary>
    private Task<JoinTarget?> BuildTargetAsync() => BuildTargetAsync(_joinMode, PlaceIdBox.Text.Trim(), JoinValueBox.Text.Trim());

    /// <summary>依指定的進入方式 / Place ID / 附加值組出目標(主畫面與「啟動組合」共用)。</summary>
    private async Task<JoinTarget?> BuildTargetAsync(int joinMode, string placeId, string val)
    {
        if (!_mutex.IsHeld)
        {
            MessageBox.Show("請先確認左側「多開狀態」顯示已就緒，再啟動遊戲。", "多開功能尚未就緒");
            return null;
        }
        if (!IsDigits(placeId))
        {
            MessageBox.Show("Place ID 只能是數字,或留空只開啟 Roblox。", "Place ID");
            return null;
        }

        switch (joinMode)
        {
            case 0:
                return placeId.Length == 0 ? JoinTarget.App : new JoinTarget(JoinKind.Game, placeId);

            case 1:
                if (placeId.Length == 0 || !Guid.TryParse(val, out var job))
                {
                    MessageBox.Show("指定伺服器需要填 Place ID,以及 GUID 格式的 JobId。", "指定伺服器");
                    return null;
                }
                return new JoinTarget(JoinKind.GameJob, placeId, JobId: job.ToString());

            case 2:
                if (!LinkParser.TryParse(val, out var link) || link == null)
                {
                    MessageBox.Show("看不懂這個連結。請貼含 privateServerLinkCode 的私人伺服器連結,或 roblox.com/share 分享連結。", "私人伺服器");
                    return null;
                }
                if (link.LinkCode.Length > 0)
                    return new JoinTarget(JoinKind.Private, link.PlaceId, LinkCode: link.LinkCode);
                try
                {
                    if (_accounts.Count == 0) { MessageBox.Show("解析分享連結需要至少一個帳號,請先新增帳號。", "私人伺服器"); return null; }
                    // 第一個帳號的 Cookie 可能已失效:最多換 3 個帳號試,任何一個解析成功就行
                    string pid = "", code = "";
                    Exception? resolveErr = null;
                    bool resolved = false;
                    foreach (var cand in _accounts.Take(3).ToList())
                    {
                        try
                        {
                            (pid, code) = await RobloxAuth.ResolveShareLinkAsync(AccountStore.Decrypt(cand.Data.Cookie), link.ShareCode!);
                            resolved = true;
                            break;
                        }
                        catch (Exception inner) { resolveErr = inner; }
                    }
                    if (!resolved) throw resolveErr ?? new Exception("解析失敗");
                    if (!IsDigits(pid) || pid.Length == 0 || !SafeCode.IsMatch(code)) throw new Exception("回傳資料格式不正確");
                    return new JoinTarget(JoinKind.Private, pid, LinkCode: code);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("解析分享連結失敗:" + ex.Message, "私人伺服器");
                    return null;
                }

            case 3:
                if (val.Length == 0) { MessageBox.Show("請輸入好友的使用者名稱或 ID。", "跟隨好友"); return null; }
                if (long.TryParse(val, out long uid) && uid > 0) return new JoinTarget(JoinKind.Follow, UserId: uid);
                try
                {
                    var map = await RobloxPublicApi.GetIdsByNamesAsync(new[] { val });
                    if (map.TryGetValue(val, out long id)) return new JoinTarget(JoinKind.Follow, UserId: id);
                    MessageBox.Show($"找不到使用者「{val}」。", "跟隨好友");
                }
                catch { MessageBox.Show("查詢使用者失敗,請稍後再試。", "跟隨好友"); }
                return null;
        }
        return null;
    }

    // ---------- 啟動 ----------
    /// <summary>啟動單一帳號(失敗會自動重試),成功回傳 null,失敗回傳錯誤訊息。</summary>
    private async Task<string?> LaunchAccountAsync(AccountVm acc, JoinTarget target, Func<bool>? cancelled = null)
    {
        acc.Busy = true;
        acc.Progress = "排隊中…";
        await LaunchLock.WaitAsync(); // 一次只啟動一個,才能正確對應 PID
        try
        {
            string cookie;
            try { cookie = AccountStore.Decrypt(acc.Data.Cookie); }
            catch
            {
                Log("err", acc.Title, "無法解密 Cookie(可能換了 Windows 使用者)");
                return $"{acc.Title}:無法解密 Cookie(可能換了 Windows 使用者),請刪除後重新登入此帳號";
            }

            string lastErr = "未知錯誤";
            HashSet<int>? pendingBefore = null;   // 上一次已送出啟動、但客戶端還沒出現時,記住當時的程序清單
            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                // 排隊中的帳號也要等冷卻結束,避免連按幾個「啟動」時繞過 25 秒限制
                while (_cooldownLeft > 0 && cancelled?.Invoke() != true)
                {
                    acc.Progress = $"冷卻中,{_cooldownLeft} 秒後啟動…";
                    await Task.Delay(300);
                }
                if (cancelled?.Invoke() == true) return Cancelled;
                Cinema.Start(_batchTotal > 1 ? $"{acc.Title}({_batchIndex}/{_batchTotal})" : acc.Title);
                acc.Progress = attempt == 1 ? "取得登入票證…" : $"第 {attempt}/{MaxAttempts} 次嘗試…";
                Log("info", acc.Title, $"開始啟動:{target.Describe()}(第 {attempt}/{MaxAttempts} 次)");
                int waitSec;
                try
                {
                    int pid = 0;
                    // 上一次的客戶端可能只是啟動慢(Roblox 更新、硬碟慢):重試前先確認它是不是其實已經出現了,
                    // 否則同一個帳號會被開兩次,Roblox 會踢掉舊連線,PID 也會配錯
                    if (pendingBefore != null)
                    {
                        acc.Progress = "確認上一次的客戶端…";
                        pid = await ClientProcessService.WaitNewAsync(pendingBefore, TimeSpan.FromSeconds(1));
                        if (pid != 0) Log("info", acc.Title, "上一次啟動的客戶端稍後才出現,沿用它(不重複開啟)");
                    }
                    if (pid == 0)
                    {
                        // 核對 Cookie 實際屬於哪個帳號,避免開錯
                        var who = await RobloxAuth.GetUserAsync(cookie);
                        Log("info", acc.Title, $"[修正版2] Cookie 實際帳號:@{who.Name}({who.Id})");
                        if (who.Id != acc.Data.UserId)
                            throw new InvalidOperationException($"這筆資料的 Cookie 是 @{who.Name} 的,請刪除後重新登入此帳號");
                        string ticket = await RobloxAuth.GetTicketAsync(cookie); // 票證很快過期,每次嘗試都重新取
                        // 沿用第一次送出前的程序清單當基準,這樣遲到的客戶端不會被當成「別人開的」
                        var before = pendingBefore ?? ClientProcessService.List().Select(r => r.Pid).ToHashSet();
                        LaunchService.LaunchWithTicket(ticket, target);
                        pendingBefore = before;

                        acc.Progress = "等待客戶端啟動…";
                        pid = await ClientProcessService.WaitNewAsync(before, TimeSpan.FromSeconds(40));
                    }
                    if (pid != 0)
                    {
                        pendingBefore = null;
                        acc.Progress = "確認客戶端狀態…";
                        if (await ClientProcessService.StaysHealthyAsync(pid, TimeSpan.FromSeconds(10)))
                        {
                            acc.Pid = pid;
                            OnClientStarted(acc, target);
                            Log("ok", acc.Title, $"啟動成功(PID {pid})");
                            acc.Data.LastLaunchUtc = DateTime.UtcNow;   // 記下最近啟動時間
                            acc.RefreshProfile();
                            try { SaveAccounts(); } catch { }
                            RecordRecent(target);
                            StartCooldown();
                            Cinema.Finish(true);
                            return null;
                        }
                        lastErr = "客戶端啟動後立刻關閉,或出現錯誤視窗";
                    }
                    else lastErr = "客戶端沒有出現";
                    waitSec = 5 + attempt * 5;
                }
                catch (RateLimitException rl)
                {
                    lastErr = rl.Message;
                    waitSec = (int)Math.Clamp(rl.RetryAfter.TotalSeconds, 15, 90);
                }
                catch (AuthExpiredException ex)
                {
                    Log("err", acc.Title, ex.Message);
                    return $"{acc.Title}:{ex.Message}";
                }
                catch (InvalidOperationException ex) // 沒裝客戶端、參數不合法:重試沒用
                {
                    Log("err", acc.Title, ex.Message);
                    return $"{acc.Title}:{ex.Message}";
                }
                catch (Exception ex)
                {
                    lastErr = ex.Message;
                    waitSec = 5 + attempt * 5;
                }

                Log("warn", acc.Title, $"失敗:{lastErr}");
                if (attempt == MaxAttempts) break;
                for (int s = waitSec; s > 0 && cancelled?.Invoke() != true; s--)
                {
                    acc.Progress = $"{lastErr},{s} 秒後重試({attempt}/{MaxAttempts})";
                    await Task.Delay(1000);
                }
            }
            Log("err", acc.Title, $"放棄:{lastErr}(已自動重試 {MaxAttempts} 次)");
            StatsStore.AddEvent("launch_fail", acc.Title, lastErr);
            return $"{acc.Title}:{lastErr}(已自動重試 {MaxAttempts} 次)";
        }
        finally
        {
            Cinema.Finish(cancelled?.Invoke() == true ? null : false);   // 成功時已收過,這裡不會重播
            LaunchLock.Release();
            acc.Busy = false;
            acc.Progress = "";
        }
    }

    private async void LaunchRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AccountVm acc } || _cooldownLeft > 0 || acc.Busy || acc.IsRunning) return;
        // 立刻標記忙碌:避免在「解析連結」等待期間連點兩下,同一個帳號被開兩次
        acc.Busy = true; acc.Progress = "準備中…";
        JoinTarget? target = null;
        try { target = await BuildTargetAsync(); } catch { }
        if (target == null) { acc.Busy = false; acc.Progress = ""; return; }
        AudioService.Play("launch");
        acc.Busy = true;
        target = await PickServerAsync(target, 1);
        acc.Busy = false;
        var err = await LaunchAccountAsync(acc, target);
        if (err != null) MessageBox.Show(err, "啟動失敗");
        else if (_autoArrange) await ArrangeAsync(true);
    }

    private async void LaunchAll_Click(object sender, RoutedEventArgs e)
    {
        if (_launchAllRunning) // 進行中再按一次 = 停止
        {
            if (_cancelLaunch) return;
            _cancelLaunch = true;
            UpdateLaunchAllText();
            ShowToast("會在目前這個步驟完成後停止", "mute");
            return;
        }
        if (_cooldownLeft > 0) return;
        _launchAllRunning = true; UpdateLaunchAllText(); // 先鎖住,避免連按兩次開出兩條佇列
        JoinTarget? target = null;
        try { target = await BuildTargetAsync(); } catch { }
        if (target == null) { _launchAllRunning = false; _cancelLaunch = false; UpdateLaunchAllText(); return; }
        AudioService.Play("launch");
        await LaunchQueueAsync(_accounts.Where(a => a.CanLaunch).ToList(), target);
    }

    /// <summary>依序啟動指定的帳號(每個之間等冷卻),結束後自動排列視窗並回報結果。</summary>
    private async Task LaunchQueueAsync(List<AccountVm> queue, JoinTarget target, bool? arrange = null)
    {
        _launchAllRunning = true;
        _batchIndex = 0;
        _batchTotal = queue.Count;
        UpdateLaunchAllText();
        var errors = new List<string>();
        int ok = 0;
        try
        {
            var picked = await PickServerAsync(target, queue.Count(a => !a.IsRunning));
            if (picked != target)
            {
                foreach (var a in queue)   // 自動重連也回到同一個伺服器(連續失敗會改回自動配對)
                    if (_watches.TryGetValue(a.Data.Id, out var w)) w.Target = picked;
                target = picked;
            }
            foreach (var acc in queue)
            {
                _batchIndex++;
                UpdateLaunchAllText();
                while (_cooldownLeft > 0 && !_cancelLaunch) await Task.Delay(250); // 等上一個帳號的倒數結束
                if (_cancelLaunch) break;
                if (acc.Busy || acc.IsRunning) continue;
                var err = await LaunchAccountAsync(acc, target, () => _cancelLaunch);
                if (err == Cancelled) break;
                if (err != null)
                {
                    errors.Add(err);
                    await Task.Delay(3000);
                }
                else ok++;
            }
        }
        finally
        {
            bool stopped = _cancelLaunch;
            _launchAllRunning = false;
            _cancelLaunch = false;
            _batchTotal = 0;
            UpdateLaunchAllText();
            if (stopped) ShowToast($"已停止啟動,成功 {ok} 個帳號", "mute");
        }

        if ((arrange ?? _autoArrange) && ok > 0) await ArrangeAsync(true);
        if (errors.Count > 0) MessageBox.Show(string.Join("\n", errors), "部分帳號啟動失敗");
        else if (ok > 0 && ok == queue.Count) ShowToast($"已啟動 {ok} 個帳號", "ok");
    }

    private void QuickLaunch_Click(object sender, RoutedEventArgs e)
    {
        string placeId = PlaceIdBox.Text.Trim();
        if (!_mutex.IsHeld) { MessageBox.Show("請先確認左側「多開狀態」顯示已就緒，再啟動遊戲。", "多開功能尚未就緒"); return; }
        if (!IsDigits(placeId)) { MessageBox.Show("Place ID 只能是數字,或留空只開啟 Roblox。", "Place ID"); return; }
        try
        {
            AudioService.Play("launch");
            LaunchService.Launch(placeId);
            Log("info", "快速開啟", placeId.Length == 0 ? "只開啟遊戲程式" : $"遊戲 {placeId}");
            if (placeId.Length > 0) RecordRecent(new JoinTarget(JoinKind.Game, placeId));
            ShowToast("已用目前登入的帳號啟動", "ok");
        }
        catch (Exception ex) { MessageBox.Show("啟動失敗:" + ex.Message); }
    }

    // ---------- 啟動冷卻(倒數) ----------
    /// <summary>啟動成功後開始倒數;倒數期間所有「啟動」按鈕都會鎖住並顯示剩餘秒數。</summary>
    private async void StartCooldown()
    {
        _cooldownLeft = CooldownSeconds;
        ApplyCooldown();
        if (_cooldownRunning) return; // 已經在倒數,只重設秒數
        _cooldownRunning = true;
        try
        {
            while (_cooldownLeft > 0)
            {
                await Task.Delay(1000);
                _cooldownLeft--;
                ApplyCooldown();
            }
            AudioService.Play("ready");
        }
        finally { _cooldownRunning = false; }
    }

    private void ApplyCooldown()
    {
        foreach (var a in _accounts) a.Cooldown = _cooldownLeft;
        CooldownBar.Maximum = CooldownSeconds;
        CooldownBar.Value = _cooldownLeft;
        UpdateLaunchAllText();
    }

    private void UpdateLaunchAllText()
    {
        LaunchAllBtn.Tag = _launchAllRunning ? "stop" : null;
        if (_launchAllRunning)
        {
            LaunchAllBtn.Content = _cancelLaunch ? "停止中…"
                : _batchTotal > 0 ? $"停止啟動 {_batchIndex}/{_batchTotal}" : "停止啟動";
            LaunchAllBtn.IsEnabled = !_cancelLaunch;
        }
        else if (_cooldownLeft > 0)
        {
            LaunchAllBtn.Content = $"冷卻中 {_cooldownLeft} 秒";
            LaunchAllBtn.IsEnabled = false;
        }
        else
        {
            LaunchAllBtn.Content = "全部啟動";
            LaunchAllBtn.IsEnabled = true;
        }
    }

    // ---------- 視窗排列 ----------
    private void UpdateAutoArrangeText() => AutoArrangeToggle.IsChecked = _autoArrange;

    private void AutoArrange_Click(object sender, RoutedEventArgs e)
    {
        _autoArrange = !_autoArrange;
        UpdateAutoArrangeText();
    }

    private async void Arrange_Click(object sender, RoutedEventArgs e) => await ArrangeAsync(false);

    private async Task ArrangeAsync(bool quiet)
    {
        var pids = _accounts.Where(a => a.Pid != 0).Select(a => a.Pid)
            // 自動排列時,省資源模式縮小的視窗不要叫出來
            .Where(pid => !(quiet && _eco.TryGetValue(pid, out var s) && s.MinimizedByUs && WindowService.IsMinimized(pid))).ToList();
        if (pids.Count == 0)
        {
            if (!quiet) ShowToast("目前沒有運行中的客戶端", "warn");
            return;
        }
        int n = 0;
        for (int i = 0; i < 8; i++) // 視窗剛開時可能還沒建立好,最多等約 12 秒
        {
            n = WindowService.Arrange(pids, SavedBoundsByPid());
            if (n >= pids.Count) break;
            await Task.Delay(1500);
        }
        Log("info", "系統", $"已排列 {n}/{pids.Count} 個視窗");
        if (!quiet)
        {
            if (n < pids.Count) ShowToast($"只排列了 {n}/{pids.Count} 個視窗,其餘可能還在載入", "warn");
            else ShowToast($"已排列 {n} 個視窗", "ok");
        }
    }

    // ---------- 頁面切換(全部在同一個視窗內)----------
    private string _page = "accounts";

    private void ShowAccounts_Click(object sender, RoutedEventArgs e) => ShowPage("accounts");
    private void OpenTools_Click(object sender, RoutedEventArgs e) => ShowPage("tools");
    private void OpenLog_Click(object sender, RoutedEventArgs e) => ShowPage("log");
    private void OpenSettings_Click(object sender, RoutedEventArgs e) => ShowPage("settings");
    private void OpenThemes_Click(object sender, RoutedEventArgs e) => ShowPage("themes");

    private FrameworkElement PageOf(string name) => name switch
    {
        "tools" => ToolsPage,
        "log" => LogPage,
        "settings" => SettingsPage,
        "themes" => ThemesPage,
        "games" => GamesPage,
        _ => AccountsPage,
    };

    private void ShowPage(string name)
    {
        if (name == _page) return;
        string prev = _page;
        _page = name;
        AudioService.Play("whoosh");

        // 離開頁面時的收尾
        if (prev == "tools") ToolsPage.OnHidden();   // 停止連點器/連按並釋放 F6、F7
        else if (prev == "log") LogPage.OnHidden();
        else if (prev == "games") { _games = GameStore.Load(); UpdateGameName(); }

        var target = PageOf(name);
        foreach (var p in new FrameworkElement[] { AccountsPage, GamesPage, ToolsPage, LogPage, SettingsPage, ThemesPage })
            p.Visibility = ReferenceEquals(p, target) ? Visibility.Visible : Visibility.Collapsed;

        // 進入頁面時的準備
        if (name == "tools") ToolsPage.OnShown();
        else if (name == "log") LogPage.OnShown();
        else if (name == "games") GamesPage.Reload();
        else if (name == "settings") SettingsPage.OnShown();
        else if (name == "themes") ThemesPage.OnShown();
        else if (name == "accounts") UpdateAutoArrangeText();

        Motion.Enter(target);

        // 頁面轉場:往右邊的分頁就從右邊滑進來,反之從左邊,讓人知道自己移動的方向。
        if (SystemParameters.ClientAreaAnimation)
        {
            int dir = Math.Sign(Array.IndexOf(PageOrder, name) - Array.IndexOf(PageOrder, prev));
            var slide = new TranslateTransform();
            var scale = new ScaleTransform(1, 1);
            var transition = new TransformGroup();
            transition.Children.Add(scale);
            transition.Children.Add(slide);
            target.RenderTransformOrigin = new Point(0.5, 0.5);
            target.RenderTransform = transition;

            static DoubleAnimation Ease(double from, double to, int ms) => new(from, to, TimeSpan.FromMilliseconds(ms))
            { EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 } };

            target.BeginAnimation(OpacityProperty, Ease(0, 1, 380));
            slide.BeginAnimation(TranslateTransform.XProperty, Ease(72 * dir, 0, 560));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(0.97, 1, 560));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(0.97, 1, 560));
        }
        UpdateNavUi();
    }

    private void UpdateNavUi()
    {
        void Set(Button b, bool on)
        {
            b.Background = Brushes.Transparent;   // 選取底色改由 NavPill 滑過去
            if (on) MovePill(b);
            b.Foreground = Brushes.White;
        }
        Set(NavAccounts, _page == "accounts");
        Set(NavGames, _page == "games");
        Set(NavTools, _page == "tools");
        Set(NavLog, _page == "log");
        Set(NavSettings, _page == "settings");
        Set(NavThemes, _page == "themes");
    }

    /// <summary>把導覽列的光塊滑到目前分頁;同時跟著 Dock 放大效果一起縮放。</summary>
    private void MovePill(Button target)
    {
        double to = VisualTreeHelper.GetOffset(target).X - 3;   // 3 = NavPill 自己的左邊距
        double from = _pillSlide.X;
        _pillSlide.X = to;
        var group = new TransformGroup();
        if (target.RenderTransform is ScaleTransform dock) group.Children.Add(dock);
        group.Children.Add(_pillSlide);
        var stretch = new ScaleTransform(1, 1, 43, 31);   // 液態拉伸:移動時拉長,到位回彈
        group.Children.Insert(group.Children.Count - 1, stretch);
        NavPill.RenderTransform = group;
        if (SystemParameters.ClientAreaAnimation && Math.Abs(to - from) > 1)
            stretch.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 1 + Math.Min(0.7, Math.Abs(to - from) / 300),
                TimeSpan.FromMilliseconds(190)) { AutoReverse = true, EasingFunction = new SineEase() });
        if (!SystemParameters.ClientAreaAnimation) return;
        _pillSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        });
    }

    private readonly TranslateTransform _pillSlide = new();
    private static readonly string[] PageOrder = { "accounts", "games", "tools", "log", "settings", "themes" };

    // ---------- 關閉 ----------
    private void KillRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AccountVm guardAcc }) ForgetWatch(guardAcc);   // 自己關的,不要再自動重連
        if (sender is Button { Tag: AccountVm acc } && acc.Pid != 0)
        {
            MarkExpectedExit(acc);
            ClientProcessService.Kill(acc.Pid);
            AudioService.Play("kill");
            Log("info", acc.Title, "已關閉客戶端");
        }
        Refresh();
    }

    private void KillAll_Click(object sender, RoutedEventArgs e)
    {
        ForgetAllWatches();
        MarkAllExpectedExit();
        ClientProcessService.KillAll();
        AudioService.Play("kill");
        Log("info", "系統", "已關閉所有客戶端");
        Refresh();
        ShowToast("已關閉所有客戶端", "mute");
    }

    // ---------- 帳號卡片入場動畫 ----------
    /// <summary>帳號卡片出現時依序淡入上滑(依在清單裡的位置錯開)。</summary>
    private void AccRow_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Grid row || row.RenderTransform is not TranslateTransform shift) return;
        if (shift.IsFrozen) { shift = shift.Clone(); row.RenderTransform = shift; }

        int index = 0;
        if (ItemsControl.ContainerFromElement(AccountList, row) is ListBoxItem item)
            index = Math.Max(0, AccountList.ItemContainerGenerator.IndexFromContainer(item));

        var begin = TimeSpan.FromMilliseconds(Math.Min(index, 8) * 70);
        row.Opacity = 0;
        row.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { BeginTime = begin });
        shift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(480))
            {
                BeginTime = begin,
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            });
    }
}
