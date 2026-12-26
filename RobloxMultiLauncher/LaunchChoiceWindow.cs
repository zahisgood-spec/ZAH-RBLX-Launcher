using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>
/// 探索頁按下啟動後跳出的選擇視窗:
/// 1) 目前帳號 = 用這台電腦上已登入的 Roblox 直接進入;
/// 2) 我軟體上的帳號 = 勾選要用哪些帳號進入(可複選,依序啟動)。
/// 紫粉主題與主視窗一致,進場 / 選取 / 離場都有動畫。對外介面與舊版相同。
/// </summary>
public class LaunchChoiceWindow : Window
{
    /// <summary>true = 用電腦上目前登入的帳號;false = 用 SelectedAccounts。</summary>
    public bool UseCurrent { get; private set; }
    public List<AccountVm> SelectedAccounts { get; } = new();

    // ───────── 色彩(與 App.xaml 一致) ─────────
    private static string? FlowKey(string hex)
    {
        var rgb = hex[^6..].ToUpperInvariant();
        var group = rgb is "FA233B" or "FF5A6E" ? "a" : rgb is "FB5C74" ? "b" : null;
        return group == null ? null : group + (hex.Length == 9 ? hex[1..3] : "FF");
    }
    private static Color C(string hex) => FlowKey(hex) is { } k ? RobloxMultiLauncher.Services.Flow.Now[k] : (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush Br(string hex) => FlowKey(hex) is { } k ? RobloxMultiLauncher.Services.Flow.Brush(k) : new(C(hex));
    private static LinearGradientBrush AccentGrad() => new(C("#DBB56D"), C("#FB5C74"), 45);

    private static readonly Color CDim = C("#C6C1B8");
    private static readonly Color CWarn = C("#FFB84D");
    private static readonly Color CGood = C("#3DDC97");

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static readonly IEasingFunction EaseOut = new QuinticEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction Pop = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 };

    // ───────── 狀態 ─────────
    private sealed class RowState
    {
        public AccountVm Acc = null!;
        public bool Free;
        public bool Checked;
        public Action<bool, bool> Paint = (_, _) => { };
    }

    private readonly List<RowState> _rows = new();
    private readonly List<(UIElement El, int Delay)> _reveals = new();
    private readonly List<Action> _cleanups = new();
    private bool _useAccounts;
    private bool _closing;

    private Action<bool, bool> _paintCurrent = (_, _) => { };
    private Action<bool, bool> _paintAccounts = (_, _) => { };

    private Border _rootCard = null!;
    private readonly ScaleTransform _rootScale = new(0.94, 0.94);
    private readonly TranslateTransform _rootShift = new(0, 18);

    private FrameworkElement _listHost = null!;
    private Border _allBtn = null!;
    private readonly TextBlock _allText = new();
    private readonly TextBlock _countText = new();

    private readonly SolidColorBrush _hintBrush = new(CDim);
    private readonly TextBlock _hintIcon = new();
    private readonly TextBlock _hintText = new();
    private string _lastHint = "";

    private readonly Button _okBtn = new();
    private readonly TextBlock _okText = new();

    public LaunchChoiceWindow(string placeId, IReadOnlyList<AccountVm> accounts)
    {
        string gameName = GameCatalog.Cached(placeId)?.Name ?? "";
        string title = gameName.Length > 0 ? gameName : $"Place ID {placeId}";

        Title = "選擇啟動方式";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 700;
        Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        FontFamily = new FontFamily("Microsoft JhengHei UI");
        Foreground = Br("#F5F5F7");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var stack = new StackPanel();

        // ═════════ 標題列 ═════════
        var header = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 18) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };

        var badge = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 14, 0),
            Background = AccentGrad(),
            Effect = new DropShadowEffect { Color = C("#DBB56D"), BlurRadius = 18, ShadowDepth = 2, Opacity = 0.45 },
            Child = Glyph("\uE768", 20, Brushes.White),
        };
        Grid.SetColumn(badge, 0);
        header.Children.Add(badge);

        var titleBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleBox.Children.Add(new TextBlock
        {
            Text = "選擇啟動方式", FontSize = 20, FontWeight = FontWeights.Bold,
            Foreground = new LinearGradientBrush(C("#FFFFFF"), C("#FFD1D9"), 0),
        });
        var sub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        sub.Children.Add(new TextBlock { Text = "要進入", FontSize = 12.5, Foreground = Br("#C6C1B8"), VerticalAlignment = VerticalAlignment.Center });
        sub.Children.Add(new Border
        {
            Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(9, 2, 9, 3), CornerRadius = new CornerRadius(8),
            Background = Br("#2ADBB876"), MaxWidth = 260,
            Child = new TextBlock
            {
                Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Br("#FFD9DE"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            },
        });
        titleBox.Children.Add(sub);
        Grid.SetColumn(titleBox, 1);
        header.Children.Add(titleBox);

        var close = MakeCloseButton();
        Grid.SetColumn(close, 2);
        header.Children.Add(close);

        Reveal(header, 40);
        stack.Children.Add(header);

        // ═════════ 兩個選項卡 ═════════
        var (cardCurrent, paintCurrent) = BuildOption(
            "\uE77B", "目前帳號", "最快", "使用這台電腦上已登入的 Roblox 帳號,直接進入遊戲",
            () => SetMode(false));
        _paintCurrent = paintCurrent;
        cardCurrent.Margin = new Thickness(0, 0, 0, 10);
        Reveal(cardCurrent, 110);
        stack.Children.Add(cardCurrent);

        var (cardAccounts, paintAccounts) = BuildOption(
            "\uE716", "我軟體上的帳號", "多開", "套用到本軟體已新增的帳號(可複選,依序啟動)",
            () => SetMode(true));
        _paintAccounts = paintAccounts;
        Reveal(cardAccounts, 170);
        stack.Children.Add(cardAccounts);

        // ═════════ 帳號清單 ═════════
        var listHead = new Grid { Margin = new Thickness(4, 16, 2, 8) };
        listHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        listHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        listHead.Children.Add(new TextBlock
        {
            Text = "選擇帳號", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Br("#C6C1B8"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var headRight = new StackPanel { Orientation = Orientation.Horizontal };
        _countText.FontSize = 11.5;
        _countText.Foreground = Br("#C6C1B8");
        _countText.VerticalAlignment = VerticalAlignment.Center;
        _countText.Margin = new Thickness(0, 0, 10, 0);
        headRight.Children.Add(_countText);

        _allText.FontSize = 11.5;
        _allText.FontWeight = FontWeights.SemiBold;
        _allText.Foreground = Br("#DBB876");
        _allBtn = new Border
        {
            Padding = new Thickness(10, 3, 10, 4), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand,
            Background = Br("#2ADBB876"), Child = _allText,
        };
        _allBtn.MouseEnter += (_, _) => _allBtn.Background = Br("#44FF5A6E");
        _allBtn.MouseLeave += (_, _) => _allBtn.Background = Br("#2ADBB876");
        _allBtn.MouseLeftButtonUp += (_, _) => ToggleAll();
        headRight.Children.Add(_allBtn);
        Grid.SetColumn(headRight, 1);
        listHead.Children.Add(headRight);
        Reveal(listHead, 230);
        stack.Children.Add(listHead);

        var listPanel = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
        int idx = 0;
        foreach (var acc in accounts)
        {
            var row = new RowState { Acc = acc, Free = !acc.Busy && !acc.IsRunning };
            row.Checked = row.Free && accounts.Count(a => !a.Busy && !a.IsRunning) == 1; // 只有一個可用帳號才預先勾選,避免「點想要的帳號」反而取消它
            var el = BuildRow(row);
            Reveal(el, 270 + Math.Min(idx, 6) * 45);
            listPanel.Children.Add(el);
            _rows.Add(row);
            idx++;
        }
        if (_rows.Count == 0)
        {
            var empty = new Border
            {
                CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 16, 14, 16),
                Background = Br("#141416"), BorderBrush = Br("#39393F"), BorderThickness = new Thickness(1),
            };
            var es = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            es.Children.Add(Glyph("\uE77B", 22, Br("#6C6C70")));
            es.Children.Add(new TextBlock
            {
                Text = "還沒有新增帳號", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Br("#C9C4DE"),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 2),
            });
            es.Children.Add(new TextBlock
            {
                Text = "請先到「帳號」頁新增。", FontSize = 12, Foreground = Br("#C6C1B8"),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            empty.Child = es;
            Reveal(empty, 270);
            listPanel.Children.Add(empty);
        }

        var scroll = new ScrollViewer
        {
            Content = listPanel, MaxHeight = 214, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _listHost = new Grid { Children = { scroll } };
        stack.Children.Add(_listHost);

        // ═════════ 提示列 ═════════
        var hintBar = new Border
        {
            Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(12, 9, 12, 9), CornerRadius = new CornerRadius(10),
            Background = Br("#141416"), BorderBrush = Br("#39393F"), BorderThickness = new Thickness(1),
        };
        var hg = new Grid();
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _hintIcon.FontFamily = IconFont;
        _hintIcon.FontSize = 14;
        _hintIcon.Foreground = _hintBrush;
        _hintIcon.VerticalAlignment = VerticalAlignment.Center;
        _hintIcon.Margin = new Thickness(0, 1, 10, 0);
        _hintText.FontSize = 12.5;
        _hintText.Foreground = _hintBrush;
        _hintText.TextWrapping = TextWrapping.Wrap;
        _hintText.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_hintText, 1);
        hg.Children.Add(_hintIcon);
        hg.Children.Add(_hintText);
        hintBar.Child = hg;
        Reveal(hintBar, 380);
        stack.Children.Add(hintBar);

        // ═════════ 按鈕列 ═════════
        var buttons = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.Children.Add(new TextBlock
        {
            Text = "Esc 取消", FontSize = 11.5, Foreground = Br("#6C6C70"), VerticalAlignment = VerticalAlignment.Center,
        });
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
        var cancel = new Button { Content = "取消", MinWidth = 92, Height = 40 };
        ApplyStyle(cancel, "BtnBase", false);
        cancel.Click += (_, _) => Finish(false);

        var okContent = new StackPanel { Orientation = Orientation.Horizontal };
        okContent.Children.Add(Glyph("\uE768", 13, Brushes.White, new Thickness(0, 0, 8, 0)));
        _okText.Text = "啟動";
        okContent.Children.Add(_okText);
        _okBtn.Content = okContent;
        _okBtn.MinWidth = 136;
        _okBtn.Height = 40;
        _okBtn.Margin = new Thickness(10, 0, 0, 0);
        ApplyStyle(_okBtn, "BtnPrimary", true);
        _okBtn.Click += OnOk;
        btnRow.Children.Add(cancel);
        btnRow.Children.Add(_okBtn);
        Grid.SetColumn(btnRow, 1);
        buttons.Children.Add(btnRow);
        Reveal(buttons, 430);
        stack.Children.Add(buttons);

        // ═════════ 外框(漸層底 + 流動光暈 + 陰影) ═════════
        var glow = new RadialGradientBrush
        {
            Center = new Point(0.12, 0), GradientOrigin = new Point(0.12, 0), RadiusX = 0.95, RadiusY = 0.6,
        };
        glow.GradientStops.Add(new GradientStop(C("#42DBBB80"), 0));
        glow.GradientStops.Add(new GradientStop(C("#00DBBB80"), 1));
        var drift = TimeSpan.FromSeconds(5.5);
        var cA = new PointAnimation(new Point(0.12, 0), new Point(0.88, 0.04), drift)
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        var cB = cA.Clone();
        glow.BeginAnimation(RadialGradientBrush.CenterProperty, cA);
        glow.BeginAnimation(RadialGradientBrush.GradientOriginProperty, cB);

        var layers = new Grid();
        layers.Children.Add(new Border { CornerRadius = new CornerRadius(19), Background = glow, IsHitTestVisible = false });
        layers.Children.Add(new Border { Padding = new Thickness(24, 22, 24, 22), Child = stack });

        _rootCard = new Border
        {
            Margin = new Thickness(16),
            CornerRadius = new CornerRadius(20),
            Background = new LinearGradientBrush(C("#313136"), C("#0E0E10"), 90),
            BorderBrush = new LinearGradientBrush(C("#4DFF5A6E"), C("#18FFFFFF"), 90),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 34, ShadowDepth = 8, Opacity = 0.55 },
            Child = layers,
            Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { _rootScale, _rootShift } },
        };
        Content = _rootCard;

        // ═════════ 事件 ═════════
        Loaded += (_, _) => Intro();
        Closed += (_, _) => { foreach (var c in _cleanups) c(); };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Finish(false); e.Handled = true; }
            else if (e.Key == Key.Enter && Keyboard.FocusedElement is not Button && _okBtn.IsEnabled)
            { OnOk(this, new RoutedEventArgs()); e.Handled = true; }
        };

        // 預設:有可用的軟體帳號就選「我軟體上的帳號」(由使用者自己勾),否則選「目前帳號」
        _useAccounts = _rows.Any(r => r.Free);
        foreach (var r in _rows) r.Paint(r.Checked, false);
        UpdateState(false);
    }

    // ═════════════════════════════════════════════
    //  元件建構
    // ═════════════════════════════════════════════

    private static TextBlock Glyph(string g, double size, Brush fg, Thickness? margin = null) => new()
    {
        Text = g, FontFamily = IconFont, FontSize = size, Foreground = fg,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Margin = margin ?? new Thickness(0),
    };

    private static void ApplyStyle(Button b, string key, bool primary)
    {
        if (Application.Current?.TryFindResource(key) is Style s) { b.Style = s; return; }
        // 找不到主視窗樣式時的備用外觀
        b.Foreground = Brushes.White;
        b.FontWeight = FontWeights.SemiBold;
        b.Cursor = Cursors.Hand;
        b.Background = primary ? AccentGrad() : Br("#39393F");
        b.BorderBrush = Br("#39393F");
    }

    private Border MakeCloseButton()
    {
        var hover = new Border { CornerRadius = new CornerRadius(10), Background = Br("#1FFFFFFF"), Opacity = 0 };
        var b = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent,
            Child = new Grid { Children = { hover, Glyph("\uE711", 12, Br("#C6C1B8")) } },
        };
        b.MouseEnter += (_, _) => To(hover, OpacityProperty, 1, 140);
        b.MouseLeave += (_, _) => To(hover, OpacityProperty, 0, 180);
        b.MouseLeftButtonDown += (_, e) => e.Handled = true; // 避免觸發拖曳
        b.MouseLeftButtonUp += (_, _) => Finish(false);
        return b;
    }

    /// <summary>大選項卡:圖示徽章 + 標題/說明 + 單選圈。回傳卡片與「繪製選取狀態」的函式。</summary>
    private (Grid El, Action<bool, bool> Paint) BuildOption(string glyph, string title, string tag, string sub, Action onClick)
    {
        var root = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var cr = new CornerRadius(14);

        var baseBd = new Border { CornerRadius = cr, Background = Br("#27272B"), BorderBrush = Br("#39393F"), BorderThickness = new Thickness(1) };
        var selFill = new Border { CornerRadius = cr, Opacity = 0, IsHitTestVisible = false, Background = new LinearGradientBrush(C("#3AFA233B"), C("#26FB5C74"), 20) };
        var hover = new Border { CornerRadius = cr, Opacity = 0, IsHitTestVisible = false, Background = Br("#0DFFFFFF") };
        var selBorder = new Border
        {
            CornerRadius = cr, BorderThickness = new Thickness(1.5), Opacity = 0, IsHitTestVisible = false,
            BorderBrush = new LinearGradientBrush(C("#DBBF8A"), C("#E86BB5"), 45),
            Effect = new DropShadowEffect { Color = C("#DBB56D"), BlurRadius = 20, ShadowDepth = 0, Opacity = 0.38 },
        };
        root.Children.Add(baseBd);
        root.Children.Add(selFill);
        root.Children.Add(hover);
        root.Children.Add(selBorder);

        var g = new Grid { Margin = new Thickness(14, 14, 18, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 圖示徽章
        var glyphBrush = new SolidColorBrush(C("#AEAEB2"));
        var badgeFill = new Border
        {
            CornerRadius = new CornerRadius(13), Background = AccentGrad(), Opacity = 0,
            Effect = new DropShadowEffect { Color = C("#DBB56D"), BlurRadius = 14, ShadowDepth = 2, Opacity = 0.4 },
        };
        var badge = new Grid { Width = 46, Height = 46, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        badge.Children.Add(new Border { CornerRadius = new CornerRadius(13), Background = Br("#2C2C31"), BorderBrush = Br("#3D3D44"), BorderThickness = new Thickness(1) });
        badge.Children.Add(badgeFill);
        badge.Children.Add(Glyph(glyph, 21, glyphBrush));
        g.Children.Add(badge);

        // 文字
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock { Text = title, FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        titleRow.Children.Add(new Border
        {
            Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(7, 1, 7, 2), CornerRadius = new CornerRadius(6), Background = Br("#2ADBB876"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = tag, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Br("#DBB876") },
        });
        texts.Children.Add(titleRow);
        texts.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = Br("#C6C1B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), LineHeight = 17 });
        Grid.SetColumn(texts, 1);
        g.Children.Add(texts);

        // 單選圈
        var dotScale = new ScaleTransform(0, 0);
        var ringOn = new Ellipse { Stroke = new SolidColorBrush(C("#DBB876")), StrokeThickness = 2, Opacity = 0 };
        var dot = new Ellipse { Width = 10, Height = 10, Fill = AccentGrad(), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = dotScale };
        var radio = new Grid { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        radio.Children.Add(new Ellipse { Stroke = Br("#59503E"), StrokeThickness = 1.5 });
        radio.Children.Add(ringOn);
        radio.Children.Add(dot);
        Grid.SetColumn(radio, 2);
        g.Children.Add(radio);

        root.Children.Add(g);

        root.MouseEnter += (_, _) => To(hover, OpacityProperty, 1, 140);
        root.MouseLeave += (_, _) => To(hover, OpacityProperty, 0, 200);
        root.MouseLeftButtonUp += (_, _) => onClick();

        void Paint(bool on, bool anim)
        {
            int ms = anim ? 200 : 0;
            To(selFill, OpacityProperty, on ? 1 : 0, ms);
            To(selBorder, OpacityProperty, on ? 1 : 0, ms);
            To(badgeFill, OpacityProperty, on ? 1 : 0, ms);
            To(ringOn, OpacityProperty, on ? 1 : 0, ms);
            ToColor(glyphBrush, on ? Colors.White : C("#AEAEB2"), ms);
            To(dotScale, ScaleTransform.ScaleXProperty, on ? 1 : 0, anim ? 280 : 0, on ? Pop : EaseOut);
            To(dotScale, ScaleTransform.ScaleYProperty, on ? 1 : 0, anim ? 280 : 0, on ? Pop : EaseOut);
        }
        return (root, Paint);
    }

    /// <summary>帳號列:頭像 + 名稱/備註 + 勾選框(忙碌中的帳號顯示狀態標籤且不可選)。</summary>
    private Grid BuildRow(RowState st)
    {
        var acc = st.Acc;
        var cr = new CornerRadius(12);
        var root = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 6) };
        if (st.Free) root.Cursor = Cursors.Hand;

        var baseBd = new Border { CornerRadius = cr, Background = Br("#212125"), BorderBrush = Br("#39393F"), BorderThickness = new Thickness(1) };
        var selFill = new Border { CornerRadius = cr, Opacity = 0, IsHitTestVisible = false, Background = Br("#1FFF5A6E") };
        var selBorder = new Border { CornerRadius = cr, Opacity = 0, IsHitTestVisible = false, BorderThickness = new Thickness(1), BorderBrush = Br("#80FF5A6E") };
        var hover = new Border { CornerRadius = cr, Opacity = 0, IsHitTestVisible = false, Background = Br("#0AFFFFFF") };
        root.Children.Add(baseBd);
        root.Children.Add(selFill);
        root.Children.Add(hover);
        root.Children.Add(selBorder);

        var g = new Grid { Margin = new Thickness(12, 9, 14, 9), Opacity = st.Free ? 1 : 0.62 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // 頭像(有網路頭像用頭像,否則彩色底 + 首字)
        var initial = new TextBlock
        {
            Text = acc.Initial, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var avatar = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 0, 12, 0), Child = initial };
        void ApplyAvatar()
        {
            if (acc.Avatar is { } img)
            {
                avatar.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                initial.Visibility = Visibility.Collapsed;
            }
            else
            {
                avatar.Background = acc.AvatarBrush;
                initial.Visibility = Visibility.Visible;
            }
        }
        ApplyAvatar();
        PropertyChangedEventHandler onProp = (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(AccountVm.Avatar))
                Dispatcher.BeginInvoke(new Action(ApplyAvatar));
        };
        acc.PropertyChanged += onProp;
        _cleanups.Add(() => acc.PropertyChanged -= onProp);
        g.Children.Add(avatar);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = acc.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        texts.Children.Add(new TextBlock { Text = acc.Sub, FontSize = 11.5, Foreground = Br("#C6C1B8"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(texts, 1);
        g.Children.Add(texts);

        Action<bool, bool> paint;
        if (st.Free)
        {
            var checkScale = new ScaleTransform(0, 0);
            var fill = new Border { CornerRadius = new CornerRadius(7), Background = AccentGrad(), Opacity = 0 };
            var tick = Glyph("\uE73E", 12, Brushes.White);
            tick.RenderTransformOrigin = new Point(0.5, 0.5);
            tick.RenderTransform = checkScale;
            var box = new Grid { Width = 22, Height = 22, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            box.Children.Add(new Border { CornerRadius = new CornerRadius(7), BorderBrush = Br("#59503E"), BorderThickness = new Thickness(1.5), Background = Br("#141416") });
            box.Children.Add(fill);
            box.Children.Add(tick);
            Grid.SetColumn(box, 2);
            g.Children.Add(box);

            paint = (on, anim) =>
            {
                int ms = anim ? 180 : 0;
                To(selFill, OpacityProperty, on ? 1 : 0, ms);
                To(selBorder, OpacityProperty, on ? 1 : 0, ms);
                To(fill, OpacityProperty, on ? 1 : 0, ms);
                To(checkScale, ScaleTransform.ScaleXProperty, on ? 1 : 0, anim ? 260 : 0, on ? Pop : EaseOut);
                To(checkScale, ScaleTransform.ScaleYProperty, on ? 1 : 0, anim ? 260 : 0, on ? Pop : EaseOut);
            };

            root.MouseEnter += (_, _) => To(hover, OpacityProperty, 1, 130);
            root.MouseLeave += (_, _) => To(hover, OpacityProperty, 0, 180);
            root.MouseLeftButtonUp += (_, _) =>
            {
                if (!_useAccounts) { SetMode(true); if (st.Checked) return; } // 點到變暗的清單 → 切換到「我軟體上的帳號」,並勾選點到的帳號
                st.Checked = !st.Checked;
                AudioService.Play(st.Checked ? "toggle_on" : "toggle_off");
                st.Paint(st.Checked, true);
                UpdateState(true);
            };
        }
        else
        {
            var pill = new Border
            {
                Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(9, 3, 9, 4), CornerRadius = new CornerRadius(8),
                Background = Br("#1FFFB84D"), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 150,
                Child = new TextBlock { Text = acc.StatusText, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Br("#FFB84D"), TextTrimming = TextTrimming.CharacterEllipsis },
            };
            Grid.SetColumn(pill, 2);
            g.Children.Add(pill);
            paint = (_, _) => { };
        }
        st.Paint = paint;
        root.Children.Add(g);
        return root;
    }

    // ═════════════════════════════════════════════
    //  互動邏輯
    // ═════════════════════════════════════════════

    private void SetMode(bool accounts)
    {
        if (_useAccounts == accounts) return;
        _useAccounts = accounts;
        AudioService.Play("select");
        UpdateState(true);
    }

    private void ToggleAll()
    {
        var free = _rows.Where(r => r.Free).ToList();
        if (free.Count == 0) return;
        _useAccounts = true;
        AudioService.Play("select");
        bool on = !free.All(r => r.Checked);
        foreach (var r in free) { r.Checked = on; r.Paint(on, true); }
        UpdateState(true);
    }

    private void UpdateState(bool anim)
    {
        _paintCurrent(!_useAccounts, anim);
        _paintAccounts(_useAccounts, anim);

        var free = _rows.Where(r => r.Free).ToList();
        int picked = free.Count(r => r.Checked);

        _countText.Text = free.Count == 0 ? "" : $"已選 {picked} / {free.Count}";
        _allText.Text = free.Count > 0 && picked == free.Count ? "取消全選" : "全選";
        _allBtn.Visibility = free.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        To(_listHost, OpacityProperty, _useAccounts ? 1 : 0.4, anim ? 220 : 0);

        string text, glyph;
        Color color;
        bool ok;
        if (!_useAccounts)
        {
            text = "不會用到本軟體的帳號,也不會套用多開冷卻。";
            glyph = "\uE946"; color = CDim; ok = true;
            _okText.Text = "啟動";
        }
        else if (picked == 0)
        {
            text = _rows.Count == 0 ? "請先到「帳號」頁新增帳號,再回來啟動。" : "請至少勾選一個帳號。";
            glyph = "\uE7BA"; color = CWarn; ok = false;
            _okText.Text = "啟動";
        }
        else if (picked > 1)
        {
            text = $"已勾選 {picked} 個帳號,每個帳號之間會間隔約 {Math.Clamp(Services.UiSettings.Current.CooldownSeconds, Services.UiSettings.MinCooldown, Services.UiSettings.MaxCooldown)} 秒依序啟動。";
            glyph = "\uE73E"; color = CGood; ok = true;
            _okText.Text = $"啟動 {picked} 個帳號";
        }
        else
        {
            text = "已勾選 1 個帳號。";
            glyph = "\uE73E"; color = CGood; ok = true;
            _okText.Text = "啟動";
        }

        _okBtn.IsEnabled = ok;
        ToColor(_hintBrush, color, anim ? 220 : 0);
        _hintIcon.Text = glyph;
        if (text != _lastHint)
        {
            _lastHint = text;
            _hintText.Text = text;
            if (anim)
                _hintText.BeginAnimation(OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = EaseOut });
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (_closing || !_okBtn.IsEnabled) return;
        UseCurrent = !_useAccounts;
        SelectedAccounts.Clear();
        if (!UseCurrent)
            foreach (var r in _rows)
                if (r.Checked && r.Free) SelectedAccounts.Add(r.Acc);
        if (!UseCurrent && SelectedAccounts.Count == 0) return;
        Finish(true);
    }

    // ═════════════════════════════════════════════
    //  動畫
    // ═════════════════════════════════════════════

    private void Reveal(UIElement el, int delayMs)
    {
        el.Opacity = 0;
        el.RenderTransform = new TranslateTransform(0, 14);
        _reveals.Add((el, delayMs));
    }

    private void Intro()
    {
        From(_rootCard, OpacityProperty, 0, 1, 240);
        From(_rootScale, ScaleTransform.ScaleXProperty, 0.94, 1, 420, Pop);
        From(_rootScale, ScaleTransform.ScaleYProperty, 0.94, 1, 420, Pop);
        From(_rootShift, TranslateTransform.YProperty, 18, 0, 380, EaseOut);

        foreach (var (el, delay) in _reveals)
        {
            From(el, OpacityProperty, 0, 1, 320, EaseOut, delay);
            if (el.RenderTransform is TranslateTransform tt)
                From(tt, TranslateTransform.YProperty, 14, 0, 440, EaseOut, delay);
        }
    }

    /// <summary>離場動畫:淡出 + 縮小,結束後才真正回傳 DialogResult 並關閉。</summary>
    private void Finish(bool result)
    {
        if (_closing) return;
        _closing = true;

        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)) { EasingFunction = EaseOut };
        fade.Completed += (_, _) =>
        {
            try { DialogResult = result; }
            catch { Close(); }
        };
        _rootCard.BeginAnimation(OpacityProperty, fade);
        To(_rootScale, ScaleTransform.ScaleXProperty, 0.96, 170, EaseOut);
        To(_rootScale, ScaleTransform.ScaleYProperty, 0.96, 170, EaseOut);
        To(_rootShift, TranslateTransform.YProperty, 8, 170, EaseOut);
    }

    private static void To(IAnimatable target, DependencyProperty prop, double value, int ms, IEasingFunction? ease = null, int delayMs = 0)
    {
        target.BeginAnimation(prop, new DoubleAnimation(value, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = ease ?? EaseOut,
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
        });
    }

    private static void From(IAnimatable target, DependencyProperty prop, double from, double to, int ms, IEasingFunction? ease = null, int delayMs = 0)
    {
        target.BeginAnimation(prop, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = ease ?? EaseOut,
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
        });
    }

    private static void ToColor(SolidColorBrush brush, Color to, int ms)
    {
        brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut });
    }
}
