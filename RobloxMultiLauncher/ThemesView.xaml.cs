using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>主題商店分頁:目前主題、開場動畫是否跟隨主題、全部主題的卡片。</summary>
public partial class ThemesView : UserControl
{
    private readonly Dictionary<string, (Border Tile, TextBlock Badge, Color Spark)> _tiles = new();
    private bool _loading;

    public ThemesView()
    {
        InitializeComponent();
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

    /// <summary>主題被別的地方換掉(例如 Ctrl+K)時呼叫,更新上方資訊與選取框。</summary>
    public void Refresh()
    {
        var t = Themes.Current;
        var c = t.Cols;
        CurName.Text = Loc.IsEn ? t.En : t.Zh;
        CurDesc.Text = Loc.IsEn ? t.DescEn : t.DescZh;
        CurDots.Children.Clear();
        for (int i = 0; i < 5; i++)
            CurDots.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), Fill = new SolidColorBrush(c[K.Stop0 + i]),
                Stroke = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), StrokeThickness = 1,
            });
        string st = UiSettings.Current.IntroStyle;
        string label = st == "theme" ? IntroName(t.Intro) : st == "random" ? "隨機" : IntroName(st);
        CurIntro.Text = Loc.T("開場動畫搭配:") + Loc.T(label);
        _loading = true;
        IntroFollowSw.IsChecked = UiSettings.Current.IntroStyle == "theme";
        _loading = false;
        Mark();
    }

    private static string IntroName(string id) => id switch
    {
        "warp" => "躍遷", "glitch" => "故障", "rain" => "數位雨", "converge" => "聚能", _ => "經典",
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

    // ---------- 主題卡 ----------
    private void Build()
    {
        ThemeGrid.Children.Clear();
        _tiles.Clear();
        foreach (var t in Themes.All)
        {
            var tile = MakeTile(t, out var badge);
            _tiles[t.Id] = (tile, badge, t.Cols[K.Spark]);
            ThemeGrid.Children.Add(tile);
        }
        Mark();
    }

    /// <summary>一張主題卡:用該主題自己的顏色畫迷你預覽,所以不管現在用哪套都看得到真實樣子。</summary>
    private Border MakeTile(ThemeDef t, out TextBlock badge)
    {
        var c = t.Cols;
        static SolidColorBrush B(Color x) => new(x);

        var mock = new Grid();
        mock.Children.Add(new Border { Width = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(9), CornerRadius = new CornerRadius(8), Background = B(c[K.Side]) });
        mock.Children.Add(new Border { Margin = new Thickness(56, 9, 9, 34), CornerRadius = new CornerRadius(8), Background = B(c[K.Card]) });
        mock.Children.Add(new Border
        {
            Height = 12, Margin = new Thickness(56, 0, 9, 11), VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(6),
            Background = new LinearGradientBrush(c[K.Stop0 + 1], c[K.Stop0], 0),
        });
        var preview = new Border { Height = 84, CornerRadius = new CornerRadius(11), Background = B(c[K.Bg]), BorderBrush = B(Color.FromArgb(40, 255, 255, 255)), BorderThickness = new Thickness(1), Child = mock };

        var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 11, 0, 0) };
        for (int i = 0; i < 5; i++)
            dots.Children.Add(new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Margin = new Thickness(0, 0, 6, 0), Fill = B(c[K.Stop0 + i]) });

        var name = new TextBlock { Text = Loc.IsEn ? t.En : t.Zh, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = B(c[K.TextMain]), Margin = new Thickness(0, 9, 0, 0) };
        var desc = new TextBlock { Text = Loc.IsEn ? t.DescEn : t.DescZh, FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = B(c[K.TextDim]), Margin = new Thickness(0, 3, 0, 0) };
        badge = new TextBlock { Text = Loc.T("使用中"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = B(c[K.Spark]), Margin = new Thickness(0, 7, 0, 0), Visibility = Visibility.Collapsed };

        var body = new StackPanel();
        body.Children.Add(preview); body.Children.Add(dots); body.Children.Add(name); body.Children.Add(desc); body.Children.Add(badge);

        var scale = new ScaleTransform(1, 1);
        var tile = new Border
        {
            Width = 210, Margin = new Thickness(0, 0, 14, 14), Padding = new Thickness(12), CornerRadius = new CornerRadius(16),
            Background = B(Color.FromArgb(0xE6, c[K.InputBg].R, c[K.InputBg].G, c[K.InputBg].B)),
            BorderBrush = B(Color.FromArgb(40, 255, 255, 255)), BorderThickness = new Thickness(1.5),
            Cursor = Cursors.Hand, RenderTransformOrigin = new Point(.5, .5), RenderTransform = scale, Child = body,
        };
        void Zoom(double to)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        tile.MouseEnter += (_, _) => Zoom(1.04);
        tile.MouseLeave += (_, _) => Zoom(1);
        tile.MouseLeftButtonUp += (_, _) => Pick(t);
        return tile;
    }

    private void Pick(ThemeDef t)
    {
        if (UiSettings.Current.Theme == t.Id) return;
        Themes.Apply(t.Id);
        AudioService.Play("select");
        Refresh();
    }

    /// <summary>目前使用的主題:亮邊框 + 「使用中」。</summary>
    private void Mark()
    {
        string cur = UiSettings.Current.Theme;
        foreach (var (id, v) in _tiles)
        {
            bool on = id == cur;
            v.Tile.BorderBrush = on ? new SolidColorBrush(v.Spark) : new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            v.Tile.BorderThickness = new Thickness(on ? 2 : 1.5);
            v.Badge.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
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
        move.Completed += (_, _) => el.RenderTransform = keep;   // 動畫結束還給卡片原本的縮放效果
        shift.BeginAnimation(TranslateTransform.YProperty, move);
    }
}
