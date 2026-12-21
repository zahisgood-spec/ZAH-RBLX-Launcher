using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using RobloxMultiLauncher.Services;
using Shapes = System.Windows.Shapes;

namespace RobloxMultiLauncher;

/// <summary>主題商店分頁:目前主題的大預覽、開場動畫是否跟隨主題、全部主題的卡片。</summary>
public partial class ThemesView : UserControl
{
    /// <summary>一張主題卡的所有可變部分,滑過 / 選取時一起更新。</summary>
    private sealed class TileRef
    {
        public string Id = "";
        public Grid Root = null!;          // 卡片 + 下面的層板
        public Border Tile = null!;
        public Shapes.Ellipse ShelfGlow = null!;
        public Border Active = null!;
        public TextBlock Hint = null!;
        public TranslateTransform Lift = null!;
        public DropShadowEffect Glow = null!;
        public SolidColorBrush Edge = null!;
        public TranslateTransform GlintX = null!;
        public Grid Pv = null!;
        public Color Spark;
        public bool Hover, Focus;
    }

    /// <summary>預覽圖的兩層:背景(星空)與前景(介面),滑鼠移動時往相反方向飄,做出景深。</summary>
    private sealed record PreviewParts(TranslateTransform Back, TranslateTransform Front);

    private const double TileMin = 236;   // 卡片最小寬度,視窗寬就多排幾欄
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly Dictionary<string, TileRef> _tiles = new();
    private readonly Grid _heroHost = new();
    private readonly DropShadowEffect _heroGlow = new() { BlurRadius = 46, ShadowDepth = 0, Opacity = .3, Color = Colors.Transparent };
    private const string FAll = "", FNew = "新品";   // 篩選鍵:空字串 = 全部
    private readonly List<(string Key, Border Chip, TextBlock Label)> _chips = new();
    private string _filter = FAll;
    private string? _heroId;
    private ThemeDef? _hot;   // 滑鼠(或鍵盤)正停在哪張卡上:大預覽先顯示它
    private bool _loading;

    public ThemesView()
    {
        InitializeComponent();
        HeroPreview.Child = _heroHost;
        // 倒影:直接取大預覽的畫面倒過來,所以淡入換主題、視差飄移都會跟著映出來
        Reflection.Fill = new VisualBrush(_heroHost)
        {
            Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = new Rect(0, .78, 1, .22),
        };
        HeroPreview.Effect = _heroGlow;
        HeroPreview.MouseMove += (_, e) => Tilt(e.GetPosition(HeroPreview));
        HeroPreview.MouseLeave += (_, _) => Tilt(null);
        ThemeGrid.SizeChanged += (_, e) => { if (e.WidthChanged) Relayout(e.NewSize.Width); };
        Build();
        Loc.Changed += () => { Build(); Refresh(); };   // 換語言時主題名稱也要跟著換
    }

    /// <summary>切到這一頁時:同步畫面,標題與卡片依序浮上來。</summary>
    public void OnShown()
    {
        Refresh();
        Rise(Hdr, 0);
        Rise(Hero, 70);
        for (int i = 0; i < ThemeGrid.Children.Count; i++) Rise(ThemeGrid.Children[i], 160 + i * 45);
        Scroll.ScrollToTop();
    }

    /// <summary>主題被別的地方換掉(例如 Ctrl+K)時呼叫,更新上方資訊、大預覽與選取框。</summary>
    public void Refresh()
    {
        Sync();
        _loading = true;
        IntroFollowSw.IsChecked = UiSettings.Current.IntroStyle == "theme";
        _loading = false;
        Mark(true);
    }

    /// <summary>
    /// 大預覽區顯示「正在看的主題」:滑過某張卡時是那套的預覽,沒有的話是目前使用的主題。
    /// 預覽時標題換成「預覽中」,並提示點一下就會套用。
    /// </summary>
    private void Sync()
    {
        var cur = Themes.Current;
        var t = _hot ?? cur;
        bool pv = t.Id != cur.Id;
        var c = t.Cols;

        CurLabel.Text = Loc.T(pv ? "預覽中" : "目前使用");
        CurName.Text = Loc.IsEn ? t.En : t.Zh;
        CurDesc.Text = Loc.IsEn ? t.DescEn : t.DescZh;
        PreviewHint.Text = Loc.T("點一下卡片就會套用");
        To(PreviewHint, OpacityProperty, pv ? 1 : 0, 200);

        // 五個寶石色:互相疊在一起的圓點,外圈用卡片色切開
        CurDots.Children.Clear();
        for (int i = 0; i < 5; i++)
            CurDots.Children.Add(new Shapes.Ellipse
            {
                Width = 28, Height = 28, Margin = new Thickness(i == 0 ? 0 : -8, 0, 0, 0),
                Fill = new SolidColorBrush(c[K.Stop0 + i]),
                Stroke = Th.Brush("Card"), StrokeThickness = 3,
            });

        string st = UiSettings.Current.IntroStyle;
        string label = pv || st == "theme" ? IntroName(t.Intro) : st == "random" ? "隨機" : IntroName(st);
        CurIntro.Text = Loc.T("開場動畫搭配:") + Loc.T(label);

        ShowHeroPreview(t);
    }

    private void Hot(ThemeDef? t)
    {
        _hot = t;
        Sync();
    }

    /// <summary>大預覽跟著滑鼠:星空與介面往相反方向小幅飄移。</summary>
    private void Tilt(Point? p)
    {
        if (_heroHost.Children.Count == 0 || _heroHost.Children[^1] is not Viewbox { Tag: PreviewParts parts }) return;
        double nx = 0, ny = 0;
        if (p is { } q && HeroPreview.ActualWidth > 0 && HeroPreview.ActualHeight > 0)
        {
            nx = q.X / HeroPreview.ActualWidth - .5;
            ny = q.Y / HeroPreview.ActualHeight - .5;
        }
        To(parts.Back, TranslateTransform.XProperty, -nx * 18, 260);
        To(parts.Back, TranslateTransform.YProperty, -ny * 12, 260);
        To(parts.Front, TranslateTransform.XProperty, nx * 7, 260);
        To(parts.Front, TranslateTransform.YProperty, ny * 5, 260);
    }

    private static string IntroName(string id) => id switch
    {
        "warp" => "躍遷", "glitch" => "故障", "rain" => "數位雨", "converge" => "聚能", "xmas" => "聖誕", _ => "經典",
    };

    private void IntroFollow_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = UiSettings.Current;
        if (IntroFollowSw.IsChecked == true) s.IntroStyle = "theme";
        else if (s.IntroStyle == "theme") s.IntroStyle = "random";
        UiSettings.Save();
        Refresh();
    }

    // ---------- 大預覽 ----------
    /// <summary>換主題時新的預覽疊在舊的上面淡入,光暈顏色跟著換成新主題的主色。</summary>
    private void ShowHeroPreview(ThemeDef t)
    {
        if (_heroId == t.Id) return;
        bool first = _heroId == null;
        _heroId = t.Id;

        var next = BuildPreview(t);
        _heroHost.Children.Add(next);
        var spark = t.Cols[K.Spark];

        if (first || !SystemParameters.ClientAreaAnimation)
        {
            while (_heroHost.Children.Count > 1) _heroHost.Children.RemoveAt(0);
            _heroGlow.Color = spark;
            Tint(t, 0);
            return;
        }

        next.Opacity = 0;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        fade.Completed += (_, _) =>
        {
            // 只清掉比新預覽更底層的舊預覽,連點時上面還在淡入的不受影響
            int idx = _heroHost.Children.IndexOf(next);
            for (int i = idx - 1; i >= 0; i--) _heroHost.Children.RemoveAt(i);
        };
        next.BeginAnimation(OpacityProperty, fade);
        ToColor(_heroGlow, DropShadowEffect.ColorProperty, spark, 420);
        Tint(t, 420);
    }

    /// <summary>聚光燈與展示台的光,換成這套主題的星光色與主色。</summary>
    private void Tint(ThemeDef t, int ms)
    {
        var star = t.Cols[K.Star];
        var spark = t.Cols[K.Spark];
        ToColor(SpotTop, GradientStop.ColorProperty, Al(star, 70), ms);
        ToColor(SpotBottom, GradientStop.ColorProperty, Al(star, 0), ms);
        ToColor(PlatCore, GradientStop.ColorProperty, Al(spark, 150), ms);
        ToColor(PlatEdge, GradientStop.ColorProperty, Al(spark, 0), ms);
    }

    // ---------- 主題卡 ----------
    private void Build()
    {
        ThemeGrid.Children.Clear();
        _tiles.Clear();
        foreach (var t in Themes.All) _tiles[t.Id] = MakeTile(t);
        BuildChips();
        ApplyFilter(false);
        Mark(false);
    }

    // ---------- 分類篩選 ----------
    private static bool Matches(ThemeDef t, string key) =>
        key == FAll || (key == FNew ? Themes.IsNew(t.Id) : Themes.TagsOf(t.Id).Contains(key));

    private static string TagName(string zh) => !Loc.IsEn ? zh : zh switch
    {
        "暖色" => "Warm", "冷色" => "Cool", "霓虹" => "Neon", "自然" => "Nature", "極簡" => "Minimal", "新品" => "New", _ => zh,
    };

    /// <summary>展示櫃上方的分類:全部、各分類、新品,每個後面標出有幾套。</summary>
    private void BuildChips()
    {
        FilterBar.Children.Clear();
        _chips.Clear();
        var keys = new List<string> { FAll };
        keys.AddRange(Themes.Categories);
        keys.Add(FNew);
        foreach (var key in keys)
        {
            int n = Themes.All.Count(t => Matches(t, key));
            var label = new TextBlock { Text = key == FAll ? Loc.T("全部") : TagName(key), FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var count = new TextBlock
            {
                Text = n.ToString(), FontSize = 10.5, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("TextDim"),
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(label); row.Children.Add(count);
            var chip = new Border
            {
                CornerRadius = new CornerRadius(15), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 8),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Child = row, Focusable = true,
            };
            AutomationProperties.SetName(chip, label.Text);
            string k = key;
            chip.MouseEnter += (_, _) => { if (_filter != k) chip.Background = Br(Al(Colors.White, 0x22)); };
            chip.MouseLeave += (_, _) => StyleChips();
            chip.MouseLeftButtonUp += (_, _) => SetFilter(k);
            chip.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Space)) return;
                SetFilter(k); e.Handled = true;
            };
            FilterBar.Children.Add(chip);
            _chips.Add((key, chip, label));
        }
        StyleChips();
    }

    private void StyleChips()
    {
        foreach (var (key, chip, label) in _chips)
        {
            bool on = key == _filter;
            chip.Background = on ? (Brush)FindResource("AccentSoft") : Br(Al(Colors.White, 0x12));
            chip.BorderBrush = on ? (Brush)FindResource("Accent") : (Brush)FindResource("Line");
            label.Foreground = (Brush)FindResource(on ? "TextMain" : "TextDim");
        }
    }

    private void SetFilter(string key)
    {
        if (_filter == key) return;
        _filter = key;
        AudioService.Play("select");
        StyleChips();
        ApplyFilter(true);
    }

    /// <summary>只把符合分類的卡片放進展示櫃;換分類時卡片依序浮上來。</summary>
    private void ApplyFilter(bool animate)
    {
        // 被拿掉的卡片可能還停在「滑過」狀態,先全部歸位
        foreach (var r in _tiles.Values) { r.Hover = false; r.Focus = false; Restyle(r, false); }
        _hot = null;

        ThemeGrid.Children.Clear();
        int shown = 0;
        foreach (var t in Themes.All)
        {
            if (!Matches(t, _filter)) continue;
            var r = _tiles[t.Id];
            ThemeGrid.Children.Add(r.Root);
            if (animate) Rise(r.Root, shown * 40);
            shown++;
        }
        CountTxt.Text = shown == Themes.All.Length ? shown.ToString() : $"{shown} / {Themes.All.Length}";
        Relayout(ThemeGrid.ActualWidth);
        if (_heroId != null) Sync();
    }

    /// <summary>依可用寬度決定一排放幾張,卡片寬度均分,右邊不會留一條空白。</summary>
    private void Relayout(double width)
    {
        if (width <= 0) return;
        int cols = Math.Clamp((int)((width + 14) / (TileMin + 14)), 1, 4);
        if (ThemeGrid.Columns != cols) ThemeGrid.Columns = cols;
    }

    /// <summary>
    /// 用該主題自己的顏色畫一個縮小的多開器畫面(星空、側欄、遊戲卡、底部控制列),
    /// 所以不管現在用哪套都看得到真實樣子。座標以 320×190 為準,外面的 Viewbox 負責縮放。
    /// </summary>
    private static Viewbox BuildPreview(ThemeDef t)
    {
        var c = t.Cols;
        const double W = 320, H = 190;
        Color S(int i) => c[K.Stop0 + i % 5];

        var cv = new Canvas
        {
            Width = W, Height = H, Background = Br(c[K.Bg]),
            Clip = new RectangleGeometry(new Rect(0, 0, W, H), 14, 14),
        };

        var bt = new TranslateTransform();
        var ft = new TranslateTransform();
        var back = new Canvas { Width = W, Height = H, RenderTransform = bt };
        var front = new Canvas { Width = W, Height = H, RenderTransform = ft };
        cv.Children.Add(back);
        cv.Children.Add(front);

        // 星雲
        Nebula(back, c[K.Neb0], -70, -80, 270, 230);
        Nebula(back, c[K.Neb1], 150, -70, 260, 210);
        Nebula(back, c[K.Neb2], 40, 80, 300, 200);

        // 星點與連線(用主題 id 當種子,同一套主題每次畫出來都一樣)
        int seed = 17;
        foreach (char ch in t.Id) seed = seed * 31 + ch;
        var rng = new Random(seed);
        var pts = new List<Point>();
        for (int i = 0; i < 34; i++) pts.Add(new Point(rng.NextDouble() * W, rng.NextDouble() * H));
        int lines = 0;
        for (int i = 0; i < pts.Count && lines < 16; i++)
            for (int j = i + 1; j < pts.Count && lines < 16; j++)
            {
                if ((pts[i] - pts[j]).Length > 48) continue;
                back.Children.Add(new Shapes.Line
                {
                    X1 = pts[i].X, Y1 = pts[i].Y, X2 = pts[j].X, Y2 = pts[j].Y,
                    Stroke = Br(Al(c[K.Star], 46)), StrokeThickness = .6,
                });
                lines++;
            }
        foreach (var p in pts)
        {
            double d = 1 + rng.NextDouble() * 1.5;
            Put(back, new Shapes.Ellipse { Width = d, Height = d, Fill = Br(Al(c[K.Star], (byte)(110 + rng.Next(120)))) }, p.X, p.Y);
        }

        var hair = Br(Al(Colors.White, 26));

        // 側欄:標誌 + 四個選單,第一個是選取中(主色漸層 + 光暈)
        Put(front, new Border
        {
            Width = 44, Height = 170, CornerRadius = new CornerRadius(10), Background = Br(Al(c[K.Side], 0xE8)),
            BorderBrush = hair, BorderThickness = new Thickness(1),
        }, 10, 10);
        Put(front, Box(20, 20, 7, Grad(S(0), S(1), 45)), 22, 20);
        for (int i = 0; i < 4; i++)
        {
            var item = Box(24, 20, 7, i == 0 ? Grad(S(0), S(2), 45) : Br(Al(c[K.Card2], 0xD0)));
            if (i == 0) item.Effect = new DropShadowEffect { Color = c[K.Spark], BlurRadius = 10, ShadowDepth = 0, Opacity = .55 };
            Put(front, item, 20, 54 + i * 26);
        }

        // 上方列:搜尋框 + 兩個頭像
        var search = Box(124, 18, 9, Br(c[K.InputBg]));
        search.BorderBrush = hair; search.BorderThickness = new Thickness(1);
        Put(front, search, 66, 12);
        Put(front, Box(44, 3, 1.5, Br(Al(c[K.TextDim], 0x90))), 80, 19.5);
        Put(front, new Shapes.Ellipse { Width = 18, Height = 18, Fill = Grad(S(2), S(3), 45) }, 268, 12);
        Put(front, new Shapes.Ellipse { Width = 18, Height = 18, Fill = Grad(S(4), S(0), 45) }, 288, 12);

        // 三張遊戲卡,中間那張是選取中
        for (int k = 0; k < 3; k++)
        {
            double x = 66 + k * 82;
            var card = new Border
            {
                Width = 74, Height = 98, CornerRadius = new CornerRadius(10),
                Background = new LinearGradientBrush(c[K.CardTop], c[K.CardBot], 90),
                BorderBrush = k == 1 ? Br(Al(c[K.Spark], 0xB0)) : Br(Al(c[K.Card2], 0xFF)), BorderThickness = new Thickness(1),
            };
            Put(front, card, x, 42);
            Put(front, Box(62, 50, 7, Grad(S(k * 2), S(k * 2 + 2), 45)), x + 6, 48);
            Put(front, new Shapes.Ellipse { Width = 22, Height = 22, Fill = Br(Al(Colors.White, 40)) }, x + 36, 56);
            Put(front, Box(44, 5, 2.5, Br(Al(c[K.TextMain], 0xE0))), x + 6, 105);
            Put(front, Box(30, 4, 2, Br(Al(c[K.TextDim], 0xA0))), x + 6, 115);
            Put(front, Box(62, 12, 6, Grad(S(0), S(1), 0)), x + 6, 124);
        }

        // 底部控制列:進度條 + 啟動鈕
        var bar = Box(244, 32, 10, Br(Al(c[K.Card], 0xE6)));
        bar.BorderBrush = Br(Al(c[K.Card2], 0xFF)); bar.BorderThickness = new Thickness(1);
        Put(front, bar, 66, 148);
        Put(front, new Shapes.Ellipse { Width = 12, Height = 12, Fill = Grad(S(0), S(1), 45) }, 78, 158);
        Put(front, Box(150, 5, 2.5, Br(c[K.Card2])), 98, 161.5);
        Put(front, Box(96, 5, 2.5, Grad(S(0), S(3), 0)), 98, 161.5);
        Put(front, Box(48, 16, 8, Grad(S(0), S(1), 0)), 252, 156);

        // 外框
        cv.Children.Add(new Shapes.Rectangle
        {
            Width = W, Height = H, RadiusX = 14, RadiusY = 14, Stroke = Br(Al(Colors.White, 40)), StrokeThickness = 1.2,
            IsHitTestVisible = false,
        });

        return new Viewbox { Stretch = Stretch.Uniform, Child = cv, Tag = new PreviewParts(bt, ft) };
    }

    private static void Nebula(Canvas cv, Color col, double x, double y, double w, double h)
    {
        // 主題裡的星雲色很淡,預覽縮小後要加強才看得到
        byte a = (byte)Math.Min(170, col.A * 3.2);
        var fill = new RadialGradientBrush();
        fill.GradientStops.Add(new GradientStop(Al(col, a), 0));
        fill.GradientStops.Add(new GradientStop(Al(col, 0), 1));
        Put(cv, new Shapes.Ellipse { Width = w, Height = h, Fill = fill }, x, y);
    }

    private TileRef MakeTile(ThemeDef t)
    {
        var c = t.Cols;
        var sp = c[K.Spark];
        string title = Loc.IsEn ? t.En : t.Zh;

        // 名稱 + 右側狀態(使用中 / 滑過時出現「套用」)
        var name = new TextBlock
        {
            Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = Br(c[K.TextMain]),
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var active = new Border
        {
            CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 2), Background = Br(sp),
            VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
            Child = new TextBlock { Text = Loc.T("使用中"), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Br(c[K.Bg]) },
        };
        var hint = new TextBlock
        {
            Text = Loc.T("套用"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Br(sp),
            VerticalAlignment = VerticalAlignment.Center, Opacity = 0,
        };
        var chip = new Grid { Margin = new Thickness(8, 0, 0, 0) };
        chip.Children.Add(active); chip.Children.Add(hint);

        var head = new Grid { Margin = new Thickness(2, 12, 2, 0) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(chip, 1);
        head.Children.Add(name); head.Children.Add(chip);

        var desc = new TextBlock
        {
            Text = Loc.IsEn ? t.DescEn : t.DescZh, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = Br(c[K.TextDim]),
            Margin = new Thickness(2, 4, 2, 0), VerticalAlignment = VerticalAlignment.Top,
        };

        // 底部:五個寶石色 + 這套主題搭配的開場動畫
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 5; i++)
            dots.Children.Add(new Shapes.Ellipse
            {
                Width = 14, Height = 14, Margin = new Thickness(i == 0 ? 0 : -4, 0, 0, 0),
                Fill = Br(c[K.Stop0 + i]), Stroke = Br(Al(c[K.InputBg], 0xFF)), StrokeThickness = 1.5,
            });
        var introRow = new StackPanel { Orientation = Orientation.Horizontal };
        introRow.Children.Add(new TextBlock
        {
            Text = "\uE768", FontFamily = IconFont, FontSize = 8.5, Foreground = Br(c[K.TextDim]),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0),
        });
        introRow.Children.Add(new TextBlock { Text = Loc.T(IntroName(t.Intro)), FontSize = 10.5, Foreground = Br(c[K.TextDim]) });
        var intro = new Border
        {
            CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 9, 2), BorderThickness = new Thickness(1),
            BorderBrush = Br(Al(c[K.TextDim], 0x50)), Child = introRow, VerticalAlignment = VerticalAlignment.Center,
        };
        var foot = new Grid { Margin = new Thickness(2, 12, 2, 2) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(intro, 1);
        foot.Children.Add(dots); foot.Children.Add(intro);

        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var preview = BuildPreview(t);
        var glintX = new TranslateTransform(-140, 0);
        var white0 = Color.FromArgb(0, 255, 255, 255);
        var glint = new Border
        {
            Width = 80, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false,
            RenderTransform = new TransformGroup { Children = { new SkewTransform(-18, 0), glintX } },
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(white0, 0), new GradientStop(Color.FromArgb(60, 255, 255, 255), .5), new GradientStop(white0, 1),
            }, 0),
        };
        var pv = new Grid();
        pv.Children.Add(preview); pv.Children.Add(glint);
        if (Themes.IsNew(t.Id))
            pv.Children.Add(new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 1), Background = Br(sp), IsHitTestVisible = false,
                Child = new TextBlock { Text = TagName(FNew), FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Br(c[K.Bg]) },
            });
        pv.SizeChanged += (_, e) => pv.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 10, 10);
        var pills = new WrapPanel { Margin = new Thickness(2, 8, 2, 0) };
        foreach (var tag in Themes.TagsOf(t.Id))
            pills.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 0, 5, 4),
                Background = Br(Al(c[K.TextDim], 0x1E)),
                Child = new TextBlock { Text = TagName(tag), FontSize = 10, Foreground = Br(c[K.TextDim]) },
            });
        var info = new StackPanel();
        info.Children.Add(desc); info.Children.Add(pills);
        Grid.SetRow(head, 1); Grid.SetRow(info, 2); Grid.SetRow(foot, 3);
        body.Children.Add(pv); body.Children.Add(head); body.Children.Add(info); body.Children.Add(foot);

        var lift = new TranslateTransform();
        var glow = new DropShadowEffect { Color = sp, BlurRadius = 30, ShadowDepth = 0, Opacity = 0 };
        var edge = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255));
        var ib = c[K.InputBg];
        var tile = new Border
        {
            Margin = new Thickness(7, 0, 7, 0), Padding = new Thickness(10), CornerRadius = new CornerRadius(18),
            Background = Br(Color.FromArgb(0xE6, ib.R, ib.G, ib.B)), BorderBrush = edge, BorderThickness = new Thickness(1.5),
            Cursor = Cursors.Hand, RenderTransform = lift, Effect = glow, Child = body,
            Focusable = true, FocusVisualStyle = null,
        };
        AutomationProperties.SetName(tile, title);

        // 層板:一條會發亮的玻璃邊 + 下方一圈主題主色的反光
        var shelfGlow = new Shapes.Ellipse
        {
            Height = 18, Margin = new Thickness(34, 0, 34, 0), VerticalAlignment = VerticalAlignment.Top, Opacity = .3,
            IsHitTestVisible = false, Fill = new RadialGradientBrush(Al(sp, 130), Al(sp, 0)),
        };
        var shelfLine = new Border
        {
            Height = 2, CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Al(Colors.White, 0), 0), new GradientStop(Al(Colors.White, 90), .5), new GradientStop(Al(Colors.White, 0), 1),
            }, 0),
        };
        var shelf = new Grid { Height = 24, Margin = new Thickness(7, 5, 7, 8) };
        shelf.Children.Add(shelfGlow); shelf.Children.Add(shelfLine);
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(shelf, 1);
        root.Children.Add(tile); root.Children.Add(shelf);

        var r = new TileRef { Id = t.Id, Root = root, ShelfGlow = shelfGlow, Tile = tile, Active = active, Hint = hint, Lift = lift, Glow = glow, Edge = edge, GlintX = glintX, Pv = pv, Spark = sp };
        tile.MouseEnter += (_, _) => { r.Hover = true; Restyle(r, true); Sweep(r); Hot(t); };
        tile.MouseLeave += (_, _) => { r.Hover = false; Restyle(r, true); if (_hot?.Id == t.Id) Hot(null); };
        tile.GotKeyboardFocus += (_, _) => { r.Focus = true; Restyle(r, true); Hot(t); };
        tile.LostKeyboardFocus += (_, _) => { r.Focus = false; Restyle(r, true); if (_hot?.Id == t.Id && !r.Hover) Hot(null); };
        tile.MouseLeftButtonUp += (_, _) => { Pick(t); Keyboard.ClearFocus(); };
        tile.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            Pick(t); e.Handled = true;
        };
        return r;
    }

    /// <summary>預覽圖上掃過一道亮光。</summary>
    private static void Sweep(TileRef r)
    {
        if (!SystemParameters.ClientAreaAnimation || r.Pv.ActualWidth <= 0) return;
        r.GlintX.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-140, r.Pv.ActualWidth + 60, TimeSpan.FromMilliseconds(800)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
    }

    private void Pick(ThemeDef t)
    {
        if (UiSettings.Current.Theme == t.Id) return;
        Themes.Apply(t.Id);
        AudioService.Play("select");
        Refresh();
    }

    /// <summary>目前使用的主題:主色亮邊框 + 光暈 + 「使用中」;滑過或鍵盤選到的卡片會微微上浮並出現「套用」。</summary>
    private void Mark(bool animate)
    {
        foreach (var r in _tiles.Values) Restyle(r, animate);
    }

    private static void Restyle(TileRef r, bool animate)
    {
        bool on = r.Id == UiSettings.Current.Theme;
        bool hot = r.Hover || r.Focus;
        var sp = r.Spark;
        var edge = on ? sp : hot ? Color.FromArgb(170, sp.R, sp.G, sp.B) : Color.FromArgb(36, 255, 255, 255);
        int ms = animate ? 170 : 0;

        ToColor(r.Edge, SolidColorBrush.ColorProperty, edge, ms);
        To(r.Glow, DropShadowEffect.OpacityProperty, on ? .4 : hot ? .28 : 0, ms);
        To(r.Lift, TranslateTransform.YProperty, hot ? -4 : 0, ms);
        r.Active.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        r.Hint.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        To(r.Hint, OpacityProperty, hot && !on ? 1 : 0, ms);
        To(r.ShelfGlow, OpacityProperty, on ? .95 : hot ? .75 : .3, ms);
    }

    // ---------- 小工具 ----------
    private static SolidColorBrush Br(Color x) => new(x);
    private static Color Al(Color x, byte a) => Color.FromArgb(a, x.R, x.G, x.B);
    private static LinearGradientBrush Grad(Color a, Color b, double angle) => new(a, b, angle);
    private static Border Box(double w, double h, double r, Brush fill) =>
        new() { Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = fill };

    private static T Put<T>(Canvas cv, T el, double x, double y) where T : UIElement
    {
        Canvas.SetLeft(el, x); Canvas.SetTop(el, y);
        cv.Children.Add(el);
        return el;
    }

    /// <summary>數值動畫;ms = 0 或系統關閉動畫時直接設值。</summary>
    private static void To<T>(T el, DependencyProperty p, double v, int ms) where T : DependencyObject, IAnimatable
    {
        if (ms <= 0 || !SystemParameters.ClientAreaAnimation)
        {
            el.BeginAnimation(p, null);
            el.SetValue(p, v);
            return;
        }
        el.BeginAnimation(p, new DoubleAnimation(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private static void ToColor<T>(T el, DependencyProperty p, Color v, int ms) where T : DependencyObject, IAnimatable
    {
        if (ms <= 0 || !SystemParameters.ClientAreaAnimation)
        {
            el.BeginAnimation(p, null);
            el.SetValue(p, v);
            return;
        }
        el.BeginAnimation(p, new ColorAnimation(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private static void Rise(UIElement el, int delayMs)
    {
        var shift = new TranslateTransform(0, 18);
        var keep = el.RenderTransform;
        el.RenderTransform = shift;
        var begin = TimeSpan.FromMilliseconds(delayMs);
        el.Opacity = 0;
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { BeginTime = begin });
        var move = new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(460)) { BeginTime = begin, EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } };
        move.Completed += (_, _) => el.RenderTransform = keep;   // 動畫結束還給卡片原本的上浮效果
        shift.BeginAnimation(TranslateTransform.YProperty, move);
    }
}
