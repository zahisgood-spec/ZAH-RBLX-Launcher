using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>聖誕活動期間:到 2027/1/15 當天為止,之後主題與裝飾自動下架。</summary>
public static class Season
{
    public static readonly DateTime LastDay = new(2027, 1, 15);
    public static bool Active => DateTime.Today <= LastDay;
    public static string Wish(bool en) => DateTime.Today.Year == 2026
        ? (en ? "Merry Christmas" : "聖誕快樂") : (en ? "Happy New Year" : "新年快樂");
}

/// <summary>聖誕裝飾層:飄雪、頂端彩燈、雪人與聖誕樹。只在「聖誕節」主題顯示,不擋滑鼠。</summary>
public sealed class Christmas : FrameworkElement
{
    private readonly (double X, double Y, double R, double V, double Ph)[] _snow;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    private static SolidColorBrush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
    private static readonly Brush Snow = B("#CCFFFFFF"), White = B("#FFF7FBFF"), Shade = B("#FFC9DCE8"),
        Red = B("#FFD7263D"), Green = B("#FF1F8A4C"), Gold = B("#FFF4C542"), Blue = B("#FF4FB3E8"),
        Black = B("#FF1B1B1F"), Orange = B("#FFF28C28"), Brown = B("#FF7A4A2A");
    private static readonly Brush[] Bulbs = { Red, Gold, Green, Blue };

    public Christmas()
    {
        IsHitTestVisible = false;
        var r = new Random();
        _snow = Enumerable.Range(0, 70).Select(_ =>
            (r.NextDouble(), r.NextDouble(), 1 + r.NextDouble() * 2.2, .025 + r.NextDouble() * .05, r.NextDouble() * 6.28)).ToArray();
        _timer.Tick += (_, _) => { if (Window.GetWindow(this)?.IsActive == true && SystemParameters.ClientAreaAnimation) InvalidateVisual();
            // 軟體開著跨過最後一天:換回原本的主題
            if (!Season.Active) Themes.Apply(UiSettings.Current.XmasPrevTheme);
        };
        Loaded += (_, _) => { Themes.Changed += Refresh; Refresh(); };
        Unloaded += (_, _) => { Themes.Changed -= Refresh; _timer.Stop(); };
    }

    private FrameworkElement? _dock;   // 中間的按鈕列,雪人場景要讓開

    public static void Attach(Grid root, FrameworkElement dock)
    {
        var layer = new Christmas { _dock = dock };
        Grid.SetRowSpan(layer, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(layer, Math.Max(1, root.ColumnDefinitions.Count));
        Panel.SetZIndex(layer, 900);
        root.Children.Add(layer);
    }

    /// <summary>開場動畫用的聖誕場景,t = 開場經過秒數。</summary>
    internal static void Intro(DrawingContext dc, double w, double h, Point logo, double t, double dpi)
    {
        static double Out(double x) { x = Math.Clamp(x, 0, 1); return 1 - Math.Pow(1 - x, 3); }

        for (int i = 0; i < 110; i++)   // 大雪
        {
            double y = (i * .137 + t * (.08 + i % 5 * .025)) % 1 * h;
            double x = i * .618 % 1 * w + Math.Sin(t * 1.5 + i) * 18;
            dc.DrawEllipse(Snow, null, new Point(x, y), 1 + i % 4 * .7, 1 + i % 4 * .7);
        }

        // 彩燈從上方垂下,一顆顆點亮
        double drop = -40 * (1 - Out(t / .7));
        var wire = new Pen(Green, 2);
        for (int i = 0; i * 60 < w; i++)
        {
            var p = new Point(i * 60 + 30, 20 + drop);
            dc.DrawLine(wire, new Point(i * 60, 4 + drop), p);
            dc.DrawLine(wire, p, new Point(i * 60 + 60, 4 + drop));
            if (t < .2 + i * .035) continue;
            dc.DrawEllipse(Halos[i % 4], null, new Point(p.X, p.Y + 7), 20, 20);
            dc.DrawEllipse(Bulbs[i % 4], null, new Point(p.X, p.Y + 7), 5, 7);
        }

        // 聖誕老公公的雪橇剪影,飛過上空
        double sx = -200 + (w + 400) * Math.Clamp((t - .6) / 2.6, 0, 1), sy = 95 - Math.Sin(sx / w * Math.PI) * 45;
        var rein = new Pen(Gold, 1.5);
        for (int i = 0; i < 3; i++)
        {
            double x = sx + 40 + i * 36, y = sy + Math.Sin(t * 9 + i) * 3;
            dc.DrawEllipse(Brown, null, new Point(x, y), 11, 6);
            dc.DrawEllipse(Brown, null, new Point(x + 12, y - 7), 5, 4);
            dc.DrawLine(rein, new Point(x + 12, y - 10), new Point(x + 8, y - 18));
            dc.DrawLine(rein, new Point(x + 12, y - 10), new Point(x + 17, y - 17));
            dc.DrawLine(rein, new Point(x - 6, y + 4), new Point(x - 12, y + 13));
            dc.DrawLine(rein, new Point(x + 6, y + 4), new Point(x + 13, y + 12));
            dc.DrawLine(rein, new Point(x - 30, sy + 2), new Point(x, y));
        }
        dc.DrawRoundedRectangle(Red, rein, new Rect(sx - 34, sy - 5, 36, 16), 6, 6);
        dc.DrawEllipse(Red, null, new Point(sx - 14, sy - 12), 8, 9);
        dc.DrawEllipse(White, null, new Point(sx - 12, sy - 9), 5, 4);
        dc.DrawEllipse(Brown, null, new Point(sx - 30, sy - 10), 9, 9);

        // 雪人與聖誕樹從畫面底部升起
        double rise = 200 * (1 - Out((t - .35) / .8));
        dc.DrawEllipse(Ball, null, new Point(w * .16, h + 10 + rise), 190, 50);
        dc.DrawEllipse(Ball, null, new Point(w * .84, h + 10 + rise), 190, 50);
        dc.PushTransform(new ScaleTransform(2, 2, w * .16, h - 30));
        Tree(dc, w * .16, h - 30 + rise / 2, t);
        Present(dc, w * .16 + 30, h - 30 + rise / 2, 16, Red, Gold);
        dc.Pop();
        dc.PushTransform(new ScaleTransform(2, 2, w * .84, h - 30));
        Snowman(dc, w * .84, h - 30 + rise / 2, t);
        dc.Pop();

        // 撞擊瞬間:金色星星炸開
        double k = (t - .85) / 1.1;
        if (k is > 0 and < 1)
        {
            dc.PushOpacity(1 - k);
            for (int i = 0; i < 14; i++)
            {
                double a = i * Math.PI / 7, r = 90 + 200 * Out(k);
                Star(dc, logo.X + Math.Cos(a) * r, logo.Y + Math.Sin(a) * r, 5 + i % 3 * 3);
            }
            dc.Pop();
        }

        // 大大的祝福語
        var f = new FormattedText(Season.Wish(UiSettings.Current.Language == "en"), CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface(new FontFamily("Microsoft JhengHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            38, Gold, dpi);
        dc.PushOpacity(Out((t - 1.1) / .5));
        var at = new Point(logo.X - f.Width / 2, Math.Max(40, logo.Y - 175));
        dc.DrawGeometry(null, new Pen(Red, 5) { LineJoin = PenLineJoin.Round }, f.BuildGeometry(at));
        dc.DrawText(f, at);
        dc.Pop();
    }

    private void Refresh()
    {
        bool on = Themes.Current.Id == "xmas";
        Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) _timer.Start(); else _timer.Stop();
        InvalidateVisual();
    }

    private static Brush Grad(string a, string b, double angle)
    {
        var g = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a), (Color)ColorConverter.ConvertFromString(b), angle);
        g.Freeze();
        return g;
    }
    private static Brush Halo(Brush solid)
    {
        var c = ((SolidColorBrush)solid).Color;
        var g = new RadialGradientBrush(Color.FromArgb(130, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
        g.Freeze();
        return g;
    }
    private static readonly Brush Ball = Grad("#FFFFFFFF", "#FFC4DAEA", 60), Pine = Grad("#FF2FA862", "#FF0E5C30", 90),
        Blush = B("#66FF6B81"), Shadow = B("#55000000"), Plate = B("#E62A080D");
    private static readonly Brush[] Halos = Bulbs.Select(Halo).ToArray();

    internal static void Shape(DrawingContext dc, Brush fill, Pen? pen, params Point[] p)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(p[0], true, true);
            c.PolyLineTo(p.Skip(1).ToArray(), true, true);
        }
        dc.DrawGeometry(fill, pen, g);
    }

    internal static void Star(DrawingContext dc, double x, double y, double r) =>
        Shape(dc, Gold, null, Enumerable.Range(0, 10).Select(i =>
        {
            double a = -Math.PI / 2 + i * Math.PI / 5, k = i % 2 == 0 ? r : r * .45;
            return new Point(x + Math.Cos(a) * k, y + Math.Sin(a) * k);
        }).ToArray());

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, t = _clock.Elapsed.TotalSeconds;
        if (w < 2 || h < 2) return;

        // 雪:小的是圓點,大的是會旋轉的六角雪花
        var flake = new Pen(Snow, 1);
        foreach (var s in _snow)
        {
            double y = (s.Y + t * s.V) % 1 * h;
            double x = s.X * w + Math.Sin(t * .8 + s.Ph) * 14;
            if (s.R < 2.7) { dc.DrawEllipse(Snow, null, new Point(x, y), s.R * .8, s.R * .8); continue; }
            for (int k = 0; k < 3; k++)
            {
                double a = t * .5 + s.Ph + k * Math.PI / 3;
                var d = new Vector(Math.Cos(a), Math.Sin(a)) * (s.R * 1.8);
                dc.DrawLine(flake, new Point(x, y) - d, new Point(x, y) + d);
            }
        }

        // 彩燈:下垂的電線、燈座、光暈
        var wire = new Pen(Green, 1.5);
        for (int i = 0; i * 46 < w; i++)
        {
            double x = i * 46, mid = x + 23;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x, 0), false, false);
                c.QuadraticBezierTo(new Point(mid, 13), new Point(x + 46, 0), true, true);
            }
            dc.DrawGeometry(null, wire, g);
            dc.DrawRectangle(Gold, null, new Rect(mid - 2.5, 5, 5, 4));
            double glow = .5 + .5 * Math.Sin(t * 2 + i * 1.3);
            dc.PushOpacity(glow);
            dc.DrawEllipse(Halos[i % 4], null, new Point(mid, 13), 12, 12);
            dc.Pop();
            dc.DrawEllipse(Bulbs[i % 4], null, new Point(mid, 13), 3.2, 4.8);
            dc.DrawEllipse(Snow, null, new Point(mid - 1, 11.5), .9, 1.4);
        }

        // 雪人場景只畫在按鈕列左邊的空位:放不下就縮小,太窄就不畫
        const double Left = 340, SceneWidth = 132, SidebarRight = 328;
        double dockLeft = _dock?.TranslatePoint(new Point(), this).X ?? SidebarRight;
        double scale = Math.Min(.8, (dockLeft - 20 - Left) / SceneWidth);
        if (scale < .4) return;

        double ground = h - 36;
        dc.PushTransform(new ScaleTransform(scale, scale, Left, ground));
        dc.DrawEllipse(Shadow, null, new Point(402, ground + 1), 62, 5);
        Tree(dc, 374, ground, t);
        Snowman(dc, 426, ground, t);
        dc.DrawEllipse(Ball, null, new Point(392, ground), 34, 4);
        dc.DrawEllipse(Ball, null, new Point(432, ground + 1), 30, 4);
        Present(dc, 395, ground, 16, Red, Gold);
        Present(dc, 450, ground, 13, Green, Red);
        Greeting(dc, 410, ground - 108);
        dc.Pop();
    }

    internal static void Present(DrawingContext dc, double x, double ground, double size, Brush box, Brush ribbon)
    {
        dc.DrawRoundedRectangle(box, null, new Rect(x - size / 2, ground - size, size, size), 2, 2);
        dc.DrawRectangle(ribbon, null, new Rect(x - 1.5, ground - size, 3, size));
        dc.DrawEllipse(ribbon, null, new Point(x - 3.5, ground - size - 2), 3.5, 2.5);
        dc.DrawEllipse(ribbon, null, new Point(x + 3.5, ground - size - 2), 3.5, 2.5);
    }

    internal static void Tree(DrawingContext dc, double x, double ground, double t)
    {
        dc.DrawRectangle(Brown, null, new Rect(x - 4, ground - 10, 8, 10));
        var garland = new Pen(Gold, 1.2);
        for (int i = 0; i < 3; i++)
        {
            double bottom = ground - 9 - i * 17, half = 27 - i * 6;
            Shape(dc, Pine, null, new Point(x - half, bottom), new Point(x, bottom - 28), new Point(x + half, bottom));
            dc.DrawLine(garland, new Point(x - half * .7, bottom - 7), new Point(x + half * .45, bottom - 14));
            for (int k = -1; k <= 1; k++)
            {
                dc.PushOpacity(.65 + .35 * Math.Sin(t * 3 + i * 2 + k));
                dc.DrawEllipse(Bulbs[(i + k + 1) % 4], null, new Point(x + k * half * .55, bottom - 4), 2.8, 2.8);
                dc.Pop();
            }
        }
        dc.PushOpacity(.6 + .4 * Math.Sin(t * 2));
        dc.DrawEllipse(Halos[1], null, new Point(x, ground - 74), 16, 16);
        dc.Pop();
        Star(dc, x, ground - 74, 8);
    }

    internal static void Snowman(DrawingContext dc, double x, double ground, double t)
    {
        var edge = new Pen(Shade, 1);
        dc.DrawEllipse(Ball, edge, new Point(x, ground - 20), 22, 20);
        dc.DrawEllipse(Ball, edge, new Point(x, ground - 48), 15, 14);
        // 樹枝手臂(右手揮手,有手指)
        var arm = new Pen(Brown, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var left = new Point(x - 31, ground - 40);
        var right = new Point(x + 30, ground - 48 + Math.Sin(t * 3) * 5);
        dc.DrawLine(arm, new Point(x - 13, ground - 32), left);
        dc.DrawLine(arm, new Point(x + 13, ground - 32), right);
        dc.DrawLine(arm, left, left + new Vector(-4, -6));
        dc.DrawLine(arm, left, left + new Vector(-7, 1));
        dc.DrawLine(arm, right, right + new Vector(3, -7));
        dc.DrawLine(arm, right, right + new Vector(7, -1));
        // 條紋圍巾
        dc.DrawRoundedRectangle(Red, null, new Rect(x - 14, ground - 38, 28, 7), 3, 3);
        dc.DrawRoundedRectangle(Red, null, new Rect(x + 4, ground - 36, 8, 17), 2, 2);
        dc.DrawRectangle(Green, null, new Rect(x + 4, ground - 29, 8, 3));
        dc.DrawRectangle(Green, null, new Rect(x + 4, ground - 23, 8, 2));
        // 臉:會眨眼、腮紅、微笑
        double eye = t % 4 < .15 ? .4 : 2;
        dc.DrawEllipse(Black, null, new Point(x - 5, ground - 53), 2, eye);
        dc.DrawEllipse(Black, null, new Point(x + 5, ground - 53), 2, eye);
        dc.DrawEllipse(Blush, null, new Point(x - 9, ground - 47), 3, 2);
        dc.DrawEllipse(Blush, null, new Point(x + 10, ground - 47), 3, 2);
        Shape(dc, Orange, null, new Point(x, ground - 50), new Point(x + 11, ground - 47), new Point(x, ground - 45));
        for (int i = -2; i <= 2; i++)
            dc.DrawEllipse(Black, null, new Point(x + i * 2.6, ground - 41.5 - i * i * .6), .9, .9);
        dc.DrawEllipse(Black, null, new Point(x - 3, ground - 24), 2.2, 2.2);
        dc.DrawEllipse(Black, null, new Point(x - 3, ground - 15), 2.2, 2.2);
        // 聖誕帽
        Shape(dc, Red, null, new Point(x - 12, ground - 59), new Point(x + 1, ground - 79), new Point(x + 18, ground - 72), new Point(x + 12, ground - 59));
        dc.DrawRoundedRectangle(White, edge, new Rect(x - 14, ground - 63, 28, 7), 3.5, 3.5);
        dc.DrawEllipse(White, edge, new Point(x + 18, ground - 71), 4.5, 4.5);
    }

    /// <summary>依日期換祝福語:聖誕倒數 → 聖誕快樂 → 新年快樂。</summary>
    private void Greeting(DrawingContext dc, double x, double y)
    {
        bool en = UiSettings.Current.Language == "en";
        var today = DateTime.Today;
        int days = (new DateTime(2026, 12, 25) - today).Days;
        string text = days > 0 ? (en ? $"{days} days to Christmas" : $"聖誕倒數 {days} 天")
            : today.Year == 2026 ? (en ? "Merry Christmas" : "聖誕快樂")
            : (en ? "Happy New Year" : "新年快樂");
        var f = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Microsoft JhengHei UI"), 12, White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawRoundedRectangle(Plate, new Pen(Gold, 1), new Rect(x - f.Width / 2 - 10, y, f.Width + 20, f.Height + 6), 10, 10);
        dc.DrawText(f, new Point(x - f.Width / 2, y + 3));
    }
}
