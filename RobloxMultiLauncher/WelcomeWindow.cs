using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>每次開啟的歡迎典禮:感謝下載 → 選語言 → 彩帶歡迎 → 功能教學 → 放大淡出。</summary>
public sealed class WelcomeWindow : Window
{
    /// <summary>主畫面開好後要不要跑教學。</summary>
    public static bool TourRequested { get; set; }

    private const double W = 940, H = 640;
    private static readonly Random Rng = new();
    private readonly Grid _root = new() { Width = W, Height = H, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly Canvas _fx = new() { IsHitTestVisible = false };
    private readonly StackPanel _body = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private bool _leaving;

    public WelcomeWindow()
    {
        Title = "Welcome"; Width = W; Height = H; Tag = "snd";
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft JhengHei UI");
        MouseLeftButtonDown += (_, _) => DragMove();

        _root.Clip = new RectangleGeometry(new Rect(0, 0, W, H), 34, 34);
        _root.Background = new SolidColorBrush(Color.FromRgb(5, 5, 7));
        _root.Children.Add(_fx);
        _root.Children.Add(_body);
        Motion.Aurora(_root);
        _root.Children.Add(new Border { CornerRadius = new CornerRadius(34), BorderThickness = new Thickness(1.5), BorderBrush = Flow.Brush("a66"), IsHitTestVisible = false });
        Content = _root;

        Loaded += (_, _) => { AudioService.Play("whoosh"); Stars(); Spotlight(); ShowThanks(); };
    }

    private void ShowThanks()
    {
        _body.Children.Clear();
        Add(Emblem(), 0);

        // 標題一個字一個字落下
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        int delay = 400;
        foreach (char ch in "感謝您的下載")
        {
            var letter = Headline(ch.ToString(), 66);
            letter.Opacity = 0;
            var scale = new ScaleTransform(2.4, 2.4);
            letter.RenderTransformOrigin = new Point(0.5, 0.5);
            letter.RenderTransform = scale;
            var begin = TimeSpan.FromMilliseconds(delay);
            letter.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(350)) { BeginTime = begin });
            var land = new DoubleAnimation(1, TimeSpan.FromMilliseconds(650)) { BeginTime = begin, EasingFunction = new BackEase { Amplitude = 0.7 } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, land);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, land);
            line.Children.Add(letter);
            delay += 130;
        }
        Add(line, 300, 22);
        Add(Label("Thank you for downloading", 24, 0.85), 1300, 4);
        Add(Label("展-RBLX多開器  ·  展商城 ZAH-SHOP", 14, 0.5), 1550, 18);
        var go = new Button { Content = "繼續  Continue", Style = (Style)Application.Current.FindResource("BtnPrimary"),
            Width = 240, Height = 54, FontSize = 16, IsDefault = true, Cursor = Cursors.Hand };
        go.Click += (_, _) => { Confetti(); ShowLanguage(); };
        Add(go, 1800, 34);

        // 煙火
        foreach (var (x, y, ms) in new[] { (180.0, 160.0, 1100), (760.0, 130.0, 1450), (810.0, 430.0, 1900), (140.0, 450.0, 2300) })
            Firework(x, y, ms);
    }

    private void Firework(double x, double y, int delay)
    {
        for (int i = 0; i < 28; i++)
        {
            double angle = i * Math.PI * 2 / 28, r = 60 + Rng.NextDouble() * 75;
            var dot = new Ellipse { Width = 5, Height = 5, Opacity = 0, Fill = Flow.Brush(i % 2 == 0 ? "aFF" : "tFF") };
            Canvas.SetLeft(dot, x); Canvas.SetTop(dot, y);
            _fx.Children.Add(dot);
            var begin = TimeSpan.FromMilliseconds(delay);
            var time = TimeSpan.FromMilliseconds(1200);
            var move = new DoubleAnimation(x + Math.Cos(angle) * r, time) { BeginTime = begin, EasingFunction = new QuinticEase() };
            move.Completed += (_, _) => _fx.Children.Remove(dot);
            dot.BeginAnimation(Canvas.LeftProperty, move);
            dot.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(y + Math.Sin(angle) * r + 26, time) { BeginTime = begin, EasingFunction = new QuinticEase() });
            dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, time) { BeginTime = begin, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
        }
    }

    // 跟著滑鼠走的柔光
    private void Spotlight()
    {
        var fill = new RadialGradientBrush(Color.FromArgb(34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        var move = new TranslateTransform(W / 2 - 230, H / 2 - 230);
        _fx.Children.Add(new Ellipse { Width = 460, Height = 460, Fill = fill, RenderTransform = move });
        _root.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(_root);
            move.X = p.X - 230; move.Y = p.Y - 230;
        };
    }

    private void ShowLanguage()
    {
        _body.Children.Clear();
        Add(Emblem(), 0);
        Add(Headline("Hello · 你好", 54), 350, 18);
        Add(Label("選擇語言  /  Choose your language", 16, 0.6), 550, 10);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Card("繁", "繁體中文", () => ShowHello("zh")));
        row.Children.Add(Card("A", "English", () => ShowHello("en")));
        Add(row, 750, 34);
    }

    private void ShowHello(string lang)
    {
        Loc.SetLanguage(lang);
        bool en = lang == "en";
        _body.Children.Clear();
        AudioService.Play("whoosh");
        Confetti();
        Add(Emblem(), 0);
        Add(Headline(en ? "Welcome" : "歡迎使用", 72), 200, 14);
        Add(Label("展-RBLX多開器", 26, 0.95), 600, 4);
        Add(Label(en ? "All your accounts. One beautiful place." : "所有帳號,一個華麗的舞台。", 16, 0.6), 800, 12);
        var go = new Button { Content = en ? "Get started" : "開始使用", Style = (Style)Application.Current.FindResource("BtnPrimary"),
            Width = 260, Height = 56, FontSize = 17, IsDefault = true, Cursor = Cursors.Hand };
        go.Click += (_, _) => { TourRequested = true; Leave(); };
        go.Content = en ? "Take the tour" : "開始教學";
        Add(go, 1000, 30);
        var skip = new Button { Content = en ? "Skip and launch" : "跳過,直接進入", Style = (Style)Application.Current.FindResource("BtnBase"),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Opacity = 0.8 };
        skip.Click += (_, _) => { TourRequested = false; Leave(); };
        Add(skip, 1100, 8);
        var back = new Button { Content = en ? "Change language" : "重選語言", Style = (Style)Application.Current.FindResource("BtnBase"),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Opacity = 0.6 };
        back.Click += (_, _) => ShowLanguage();
        Add(back, 1150, 8);
    }

    // 依序彈出
    private void Add(FrameworkElement el, int delay, double top = 0)
    {
        el.HorizontalAlignment = HorizontalAlignment.Center;
        var host = new Grid { Margin = new Thickness(0, top, 0, 0), Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center };
        var move = new TranslateTransform(0, 44);
        host.RenderTransform = move;
        host.Children.Add(el);
        _body.Children.Add(host);
        var begin = TimeSpan.FromMilliseconds(delay);
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(600)) { BeginTime = begin });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(900))
            { BeginTime = begin, EasingFunction = new BackEase { Amplitude = 0.5 } });
    }

    private static FrameworkElement Emblem()
    {
        var g = new Grid { Width = 170, Height = 170 };
        foreach (var (size, thick, sec, key) in new[] { (168.0, 1.5, 9.0, "bFF"), (136.0, 3.0, 4.0, "aFF") })
        {
            var spin = new RotateTransform();
            var stroke = new LinearGradientBrush(Colors.Transparent, Colors.Transparent, 45);
            BindingOperations.SetBinding(stroke.GradientStops[1], GradientStop.ColorProperty, Flow.Bind(key));
            g.Children.Add(new Ellipse { Width = size, Height = size, Stroke = stroke, StrokeThickness = thick,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = spin });
            spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(sec)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        // 向外擴散的脈衝波
        var pulse = new ScaleTransform(1, 1);
        var wave = new Ellipse { Width = 110, Height = 110, Stroke = Flow.Brush("aFF"), StrokeThickness = 2,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = pulse };
        g.Children.Add(wave);
        var grow = new DoubleAnimation(1, 2.1, TimeSpan.FromSeconds(2.2)) { RepeatBehavior = RepeatBehavior.Forever };
        pulse.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        pulse.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        wave.BeginAnimation(OpacityProperty, new DoubleAnimation(0.7, 0, TimeSpan.FromSeconds(2.2)) { RepeatBehavior = RepeatBehavior.Forever });
        g.Children.Add(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png")), Width = 96, Height = 96 });
        return g;
    }

    private static TextBlock Label(string s, double size, double opacity) => new()
    { Text = s, FontSize = size, Opacity = opacity, Foreground = Brushes.White, TextAlignment = TextAlignment.Center };

    private static TextBlock Headline(string s, double size)
    {
        var fill = new LinearGradientBrush(Colors.White, Colors.White, 90);
        BindingOperations.SetBinding(fill.GradientStops[1], GradientStop.ColorProperty, Flow.Bind("tFF"));
        var t = Label(s, size, 1);
        t.FontWeight = FontWeights.Bold; t.Foreground = fill;
        // 一道光掃過標題
        var sweep = new TranslateTransform(-1, 0);
        var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.3), RelativeTransform = sweep };
        foreach (var (alpha, at) in new[] { (175, 0.3), (255, 0.5), (175, 0.7) })
            mask.GradientStops.Add(new GradientStop(Color.FromArgb((byte)alpha, 255, 255, 255), at));
        t.OpacityMask = mask;
        sweep.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-1, 1, TimeSpan.FromSeconds(2.8)) { RepeatBehavior = RepeatBehavior.Forever });
        return t;
    }

    private static Button Card(string glyph, string name, Action act)
    {
        var stack = new StackPanel();
        stack.Children.Add(Label(glyph, 40, 1));
        stack.Children.Add(Label(name, 15, 0.75));
        var lift = new TranslateTransform();
        var b = new Button { Content = stack, Style = (Style)Application.Current.FindResource("BtnBase"), Width = 200, Height = 126,
            Margin = new Thickness(11, 0, 11, 0), Cursor = Cursors.Hand, RenderTransform = lift };
        void Move(double y) => lift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(y, TimeSpan.FromMilliseconds(350)) { EasingFunction = new BackEase { Amplitude = 0.6 } });
        b.MouseEnter += (_, _) => { Move(-10); b.Background = Flow.Brush("a40"); b.BorderBrush = Flow.Brush("aFF"); };
        b.MouseLeave += (_, _) => { Move(0); b.ClearValue(BackgroundProperty); b.ClearValue(BorderBrushProperty); };
        b.Click += (_, _) => act();
        return b;
    }

    // 一直往上飄的光點
    private void Stars()
    {
        for (int i = 0; i < 60; i++)
        {
            double size = 1.5 + Rng.NextDouble() * 3, sec = 6 + Rng.NextDouble() * 9;
            var dot = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = 0.15 + Rng.NextDouble() * 0.5 };
            Canvas.SetLeft(dot, Rng.NextDouble() * W);
            _fx.Children.Add(dot);
            dot.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(H + 10, -10, TimeSpan.FromSeconds(sec))
                { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-Rng.NextDouble() * sec) });
        }
    }

    // 兩側噴出的彩帶
    private void Confetti()
    {
        string[] keys = { "aFF", "bFF", "tFF" };
        for (int i = 0; i < 90; i++)
        {
            bool left = i % 2 == 0;
            var spin = new RotateTransform();
            var bit = new Rectangle { Width = 7, Height = 13, RadiusX = 2, RadiusY = 2, Fill = Flow.Brush(keys[i % 3]), RenderTransform = spin };
            _fx.Children.Add(bit);
            var time = TimeSpan.FromSeconds(1.6 + Rng.NextDouble());
            double x0 = left ? -10 : W + 10, x1 = left ? Rng.NextDouble() * W * 0.7 : W - Rng.NextDouble() * W * 0.7;
            var x = new DoubleAnimation(x0, x1, time) { EasingFunction = new CubicEase() };
            var y = new DoubleAnimationUsingKeyFrames();
            y.KeyFrames.Add(new EasingDoubleKeyFrame(H * 0.8, KeyTime.FromPercent(0)));
            y.KeyFrames.Add(new EasingDoubleKeyFrame(20 + Rng.NextDouble() * 280, KeyTime.FromPercent(0.4), new CubicEase()));
            y.KeyFrames.Add(new EasingDoubleKeyFrame(H + 30, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseIn }));
            y.Duration = time;
            x.Completed += (_, _) => _fx.Children.Remove(bit);
            bit.BeginAnimation(Canvas.LeftProperty, x);
            bit.BeginAnimation(Canvas.TopProperty, y);
            spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, Rng.Next(-900, 900), time));
        }
    }

    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        AudioService.Play("whoosh");
        var zoom = new ScaleTransform(1, 1);
        _root.RenderTransform = zoom;
        var grow = new DoubleAnimation(1.1, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(420));
        fade.Completed += (_, _) => Close();
        _root.BeginAnimation(OpacityProperty, fade);
    }
}
