using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>標題列「音效」按鈕點開的面板:一鍵靜音、主音量、背景音樂、介面音效、試聽、離開視窗淡出。</summary>
public static class AudioPopup
{
    private static DateTime _lastClosed = DateTime.MinValue;
    private static bool _open;

    private const double Inner = 320;           // 內容寬度
    private const double Chrome = 2 * 18 + 2 * 14; // 內距 + 外距(陰影空間)

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
    private static Style Sty(string key) => (Style)Application.Current.FindResource(key);
    private static readonly FontFamily Icon = (FontFamily)Application.Current.FindResource("IconFont");

    public static void Show(FrameworkElement anchor, Action onChanged)
    {
        if (_open || (DateTime.UtcNow - _lastClosed).TotalMilliseconds < 250) return; // 再點一次 = 關閉
        _open = true;
        var s = UiSettings.Current;
        var syncs = new List<Action>();   // 狀態改變時,統一刷新面板上所有控制項
        Border? cardRef = null;
        void Sync() { foreach (var a in syncs) a(); if (cardRef != null) Loc.Sweep(cardRef); }

        var stack = new StackPanel { Width = Inner };

        // ───────── 標題 + 一鍵靜音 ─────────
        var head = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new Border
        {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Background = Res("AccentGrad"), Margin = new Thickness(0, 0, 11, 0),
            Child = new TextBlock
            {
                Text = "\uE767", FontFamily = Icon, FontSize = 18, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        });
        var tt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        tt.Children.Add(new TextBlock { Text = "音效與音樂", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Res("TextMain") });
        tt.Children.Add(new TextBlock { Text = "聲音設定", FontSize = 11.5, Foreground = Res("TextDim"), Margin = new Thickness(0, 1, 0, 0) });
        title.Children.Add(tt);
        head.Children.Add(title);

        var muteLbl = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var muteIco = new TextBlock { FontFamily = Icon, FontSize = 13, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        var muteBd = new Border { CornerRadius = new CornerRadius(15), Padding = new Thickness(12, 6, 13, 6), BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand };
        var muteRow = new StackPanel { Orientation = Orientation.Horizontal };
        muteRow.Children.Add(muteIco); muteRow.Children.Add(muteLbl);
        muteBd.Child = muteRow;
        muteBd.MouseLeftButtonUp += (_, _) =>
        {
            bool unmuted = AudioService.ToggleMute();
            Sync(); onChanged();
            if (unmuted) AudioService.Play("toggle_on");
        };
        Grid.SetColumn(muteBd, 1);
        head.Children.Add(muteBd);
        syncs.Add(() =>
        {
            bool allOff = !s.BgmOn && !s.SfxOn;
            muteIco.Text = allOff ? "\uE767" : "\uE74F";
            muteLbl.Text = allOff ? "取消靜音" : "全部靜音";
            muteBd.Background = new SolidColorBrush(allOff ? Color.FromArgb(0x33, 0x3D, 0xDC, 0x97) : Color.FromArgb(0x22, 0xFF, 0x5C, 0x6C));
            muteBd.BorderBrush = new SolidColorBrush(allOff ? Color.FromArgb(0x99, 0x3D, 0xDC, 0x97) : Color.FromArgb(0x77, 0xFF, 0x5C, 0x6C));
            var fg = new SolidColorBrush(allOff ? Color.FromRgb(0x3D, 0xDC, 0x97) : Color.FromRgb(0xFF, 0x8A, 0x96));
            muteIco.Foreground = fg; muteLbl.Foreground = fg;
        });
        stack.Children.Add(head);

        // ───────── 主音量 ─────────
        stack.Children.Add(Card(SliderCard("🔊", "主音量", "所有聲音的總音量", () => s.MasterVolume, v => s.MasterVolume = v, true, null, syncs)));

        // ───────── 背景音樂 ─────────
        stack.Children.Add(Card(SliderCard("🎵", "背景音樂", "循環播放的配樂", () => s.BgmVolume, v => s.BgmVolume = v, false,
            new SwitchSpec(() => s.BgmOn, on => { s.BgmOn = on; AudioService.ApplySettings(); Sync(); onChanged(); }), syncs), 10));

        // ───────── 介面音效 ─────────
        stack.Children.Add(Card(SliderCard("🔔", "介面音效", "按鈕、轉場、提示音", () => s.SfxVolume, v => s.SfxVolume = v, true,
            new SwitchSpec(() => s.SfxOn, on => { s.SfxOn = on; Sync(); onChanged(); }), syncs), 10));

        // ───────── 離開視窗淡出 ─────────
        var quiet = new Grid { Margin = new Thickness(2, 14, 2, 0) };
        quiet.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        quiet.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var qt = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        qt.Children.Add(new TextBlock { Text = "放在背景時靜音", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Res("TextMain") });
        qt.Children.Add(new TextBlock
        {
            Text = "縮小或切去玩遊戲、其他視窗時,音效立刻停止、音樂淡出,回來就恢復。",
            FontSize = 11.5, Foreground = Res("TextDim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
        });
        quiet.Children.Add(qt);
        var qsw = new ToggleButton { Style = Sty("SwitchStyle"), IsChecked = s.QuietWhenInactive, VerticalAlignment = VerticalAlignment.Center };
        qsw.Click += (_, _) => s.QuietWhenInactive = qsw.IsChecked == true;
        Grid.SetColumn(qsw, 1);
        quiet.Children.Add(qsw);
        stack.Children.Add(quiet);

        // ───────── 試聽 / 恢復預設 ─────────
        var foot = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var test = FooterButton("▶  試聽音效", true);
        test.Click += async (_, _) =>
        {
            foreach (var n in new[] { "select", "toggle_on", "ok", "launch" })
            {
                AudioService.Play(n);
                await Task.Delay(n == "ok" ? 900 : 450);
            }
        };
        var reset = FooterButton("恢復預設", false);
        reset.Click += (_, _) =>
        {
            var d = new UiSettings();
            s.BgmOn = d.BgmOn; s.SfxOn = d.SfxOn; s.MasterVolume = d.MasterVolume; s.BgmVolume = d.BgmVolume;
            s.SfxVolume = d.SfxVolume; s.QuietWhenInactive = d.QuietWhenInactive; qsw.IsChecked = s.QuietWhenInactive;
            AudioService.ApplySettings(); Sync(); onChanged();
        };
        Grid.SetColumn(test, 0); Grid.SetColumn(reset, 2);
        foot.Children.Add(test); foot.Children.Add(reset);
        stack.Children.Add(foot);

        Sync();

        // ───────── 彈出動畫 ─────────
        var scale = new ScaleTransform(0.94, 0.94);
        var shift = new TranslateTransform(0, -8);
        var card = new Border
        {
            Margin = new Thickness(14),
            Padding = new Thickness(18),
            CornerRadius = new CornerRadius(18),
            Background = new LinearGradientBrush(Color.FromRgb(0x1F, 0x18, 0x3C), Color.FromRgb(0x13, 0x11, 0x1C), 90),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(0x99, 0xB1, 0x97, 0xFF), Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), 90),
            BorderThickness = new Thickness(1.2),
            Effect = new DropShadowEffect { Color = Color.FromRgb(0x7B, 0x4D, 0xFF), BlurRadius = 34, ShadowDepth = 6, Opacity = 0.55 },
            Child = stack,
            Opacity = 0,
            RenderTransformOrigin = new Point(0.85, 0),
            RenderTransform = new TransformGroup { Children = { scale, shift } },
        };

        cardRef = card;

        var pop = new Popup
        {
            AllowsTransparency = true,
            StaysOpen = false,
            Placement = PlacementMode.Bottom,
            PlacementTarget = anchor,
            HorizontalOffset = anchor.ActualWidth - (Inner + Chrome) + 14,
            VerticalOffset = 6,
            PopupAnimation = PopupAnimation.None,
            Child = card,
        };
        pop.Opened += (_, _) =>
        {
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var pep = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 };
            card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = pep });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = pep });
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
            AudioService.Play("open");
            Loc.Sweep(card);
        };
        pop.Closed += (_, _) =>
        {
            _open = false;
            _lastClosed = DateTime.UtcNow;
            UiSettings.Save();
            onChanged();
        };
        pop.IsOpen = true;
    }

    // ───────── 小元件 ─────────
    private sealed record SwitchSpec(Func<bool> Get, Action<bool> Set);

    private static Border Card(UIElement child, double top = 0) => new()
    {
        Margin = new Thickness(0, top, 0, 0),
        Padding = new Thickness(14, 12, 14, 12),
        CornerRadius = new CornerRadius(14),
        Background = new SolidColorBrush(Color.FromArgb(0x66, 0x1E, 0x1B, 0x2C)),
        BorderBrush = Res("Line"),
        BorderThickness = new Thickness(1),
        Child = child,
    };

    /// <summary>一張設定卡:圖示 + 標題 + 說明 + (可選)開關,下面一條滑桿和百分比。</summary>
    private static UIElement SliderCard(string emoji, string name, string desc, Func<double> get, Action<double> set, bool previewSound,
        SwitchSpec? sw, List<Action> syncs)
    {
        var root = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        top.Children.Add(new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Res("AccentSoft"), Margin = new Thickness(0, 0, 11, 0),
            Child = new TextBlock
            {
                Text = emoji, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 16,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        });
        var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        tx.Children.Add(new TextBlock { Text = name, FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = Res("TextMain") });
        tx.Children.Add(new TextBlock { Text = desc, FontSize = 11, Foreground = Res("TextDim"), Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(tx, 1);
        top.Children.Add(tx);

        ToggleButton? toggle = null;
        if (sw != null)
        {
            toggle = new ToggleButton { Style = Sty("SwitchStyle"), VerticalAlignment = VerticalAlignment.Center };
            toggle.Click += (_, _) => sw.Set(toggle.IsChecked == true);
            Grid.SetColumn(toggle, 2);
            top.Children.Add(toggle);
        }
        root.Children.Add(top);

        var row = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        var slider = new Slider { Style = Sty("AudioSlider"), Minimum = 0, Maximum = 1, Value = get() };
        var pct = new TextBlock
        {
            FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Res("Accent"),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(pct, 1);
        row.Children.Add(slider); row.Children.Add(pct);
        root.Children.Add(row);

        void Refresh() => pct.Text = $"{(int)Math.Round(slider.Value * 100)}%";
        slider.ValueChanged += (_, _) => { set(slider.Value); Refresh(); };
        if (previewSound) slider.PreviewMouseLeftButtonUp += (_, _) => AudioService.Play("select");

        syncs.Add(() =>
        {
            slider.Value = get(); Refresh();
            if (toggle != null && sw != null)
            {
                toggle.IsChecked = sw.Get();
                row.IsEnabled = sw.Get();
                row.Opacity = sw.Get() ? 1 : 0.4;
            }
        });
        return root;
    }

    private static Button FooterButton(string text, bool primary)
    {
        var b = new Button
        {
            Style = Sty(primary ? "BtnPrimary" : "BtnGhost"), Content = text, Height = 36, FontSize = 13, FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        return b;
    }
}
