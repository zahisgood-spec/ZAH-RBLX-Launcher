using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>整個軟體的宇宙背景:三層景深星點(滑鼠視差)、閃爍、星雲、流星、躍遷。視窗不在前景時暫停。</summary>
public sealed class Starfield : FrameworkElement
{
    private sealed class Star { public double X, Y, Vx, Vy, R, Depth, Phase, Speed; public int Layer; }

    private readonly Star[] _stars = new Star[150];   // 0~79 遠、80~129 中、130~149 近
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Random _rng = new();
    private readonly ThemeFx _fx = new();               // 每套主題專屬的背景動態
    private Vector _look;                              // 平滑後的滑鼠偏移 (-0.5 ~ 0.5)
    private double _warp, _meteorBorn = -1, _nextMeteor = 3;
    private Point _meteorFrom;
    private Vector _meteorDir;

    public static double Warp;                         // 1 = 躍遷中

    // ---- 共用筆刷(凍結後重複使用,不要每格重建) ----
    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static SolidColorBrush[] IvoryB = BuildIvory(Color.FromRgb(244, 236, 214));
    private static Pen[] GoldP = BuildGold(Color.FromRgb(201, 170, 113));

    private static SolidColorBrush[] BuildIvory(Color c) =>
        Enumerable.Range(0, 33).Select(i => Frozen(Color.FromArgb((byte)Math.Min(255, i * 8), c.R, c.G, c.B))).ToArray();
    private static Pen[] BuildGold(Color c) =>
        Enumerable.Range(0, 33).Select(i => { var p = new Pen(Frozen(Color.FromArgb((byte)Math.Min(255, i * 8), c.R, c.G, c.B)), 1); p.Freeze(); return p; }).ToArray();

    /// <summary>換主題:星點、星座連線與三團星雲換色(顏色順序見 K:10~14)。</summary>
    internal static void SetPalette(Color[] v)
    {
        IvoryB = BuildIvory(v[K.Star]);
        GoldP = BuildGold(v[K.Spark]);
        Clouds = new (Brush Fill, double X, double Y)[]
        {
            (Cloud(v[K.Neb0]), .18, .25),
            (Cloud(v[K.Neb1]), .84, .40),
            (Cloud(v[K.Neb2]), .50, .98),
        };
    }
    private static Brush Ivory(double a) => IvoryB[Math.Clamp((int)(a / 8), 0, 32)];
    private static Pen Gold(double a) => GoldP[Math.Clamp((int)(a / 8), 0, 32)];

    private static RadialGradientBrush Cloud(Color c)
    {
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(c, 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        b.Freeze();
        return b;
    }
    private static (Brush Fill, double X, double Y)[] Clouds =
    {
        (Cloud(Color.FromArgb(36, 70, 84, 170)), .18, .25),    // 藍紫星雲
        (Cloud(Color.FromArgb(28, 170, 120, 60)), .84, .40),   // 金色星塵
        (Cloud(Color.FromArgb(26, 96, 60, 150)), .50, .98),    // 底部紫霧
    };

    public Starfield()
    {
        IsHitTestVisible = false;
        for (int i = 0; i < _stars.Length; i++)   // 座標用 0~1,視窗縮放也能鋪滿
        {
            int layer = i < 80 ? 0 : i < 130 ? 1 : 2;
            double depth = layer == 0 ? .25 : layer == 1 ? .55 : 1;
            _stars[i] = new Star
            {
                X = _rng.NextDouble(), Y = _rng.NextDouble(), Layer = layer, Depth = depth,
                Vx = (_rng.NextDouble() - .5) * .0008 * depth, Vy = (_rng.NextDouble() - .5) * .0008 * depth,
                R = layer == 0 ? .5 + _rng.NextDouble() * .4 : layer == 1 ? .8 + _rng.NextDouble() * .6 : 1.3 + _rng.NextDouble() * .9,
                Phase = _rng.NextDouble() * 6.28, Speed = .6 + _rng.NextDouble() * 2.2,
            };
        }
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => { if (SystemParameters.ClientAreaAnimation) _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    public static void Attach(Grid root)
    {
        var sky = new Starfield();
        Grid.SetRowSpan(sky, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(sky, Math.Max(1, root.ColumnDefinitions.Count));
        root.Children.Insert(0, sky);
    }

    private void Tick()
    {
        if (Window.GetWindow(this)?.IsActive != true || ActualWidth < 2) return;
        double t = _clock.Elapsed.TotalSeconds;
        foreach (var s in _stars)
        {
            double k = .06 * _warp * (.4 + s.Depth * .6);
            double x = s.X + s.Vx + (s.X - .5) * k, y = s.Y + s.Vy + (s.Y - .5) * k;
            if (_warp > .05 && (x is < 0 or > 1 || y is < 0 or > 1))   // 飛出畫面就從中心重生
                (x, y) = (.3 + _rng.NextDouble() * .4, .3 + _rng.NextDouble() * .4);
            s.X = (x + 1) % 1; s.Y = (y + 1) % 1;
        }
        _warp += (Warp - _warp) * .08;   // 平順加速與減速

        var m = Mouse.GetPosition(this);
        var target = new Vector(Math.Clamp(m.X / ActualWidth - .5, -.5, .5), Math.Clamp(m.Y / ActualHeight - .5, -.5, .5));
        _look += (target - _look) * .06;

        if (_meteorBorn < 0 && t >= _nextMeteor && _warp < .05)   // 偶爾劃過一顆流星
        {
            _meteorFrom = new Point(ActualWidth * (.3 + _rng.NextDouble() * .65), ActualHeight * _rng.NextDouble() * .3);
            _meteorDir = new Vector(-.82, .57) * (900 + _rng.NextDouble() * 400);
            _meteorBorn = t;
            _nextMeteor = t + 6 + _rng.NextDouble() * 9;
        }
        else if (_meteorBorn >= 0 && t - _meteorBorn > 1.1) _meteorBorn = -1;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, t = _clock.Elapsed.TotalSeconds;
        if (w < 2 || h < 2) return;
        var mouse = Mouse.GetPosition(this);
        var center = new Point(w / 2, h / 2);
        double big = Math.Max(w, h);

        for (int i = 0; i < Clouds.Length; i++)   // 星雲:很慢地飄
        {
            var c = new Point(w * Clouds[i].X + Math.Sin(t * .05 + i * 2) * 40 - _look.X * 30, h * Clouds[i].Y + Math.Cos(t * .04 + i) * 30 - _look.Y * 20);
            dc.DrawEllipse(Clouds[i].Fill, null, c, big * .55, big * .4);
        }

        _fx.Render(dc, w, h, t, _warp, VisualTreeHelper.GetDpi(this).PixelsPerDip, _look, mouse);   // 主題專屬動態(在星點後方)

        var pts = new Point[_stars.Length];
        for (int i = 0; i < _stars.Length; i++)
        {
            var s = _stars[i];
            pts[i] = new Point(s.X * w - _look.X * s.Depth * 42, s.Y * h - _look.Y * s.Depth * 28);
        }

        for (int i = 0; i < _stars.Length; i++)
        {
            var s = _stars[i]; var p = pts[i];
            double twinkle = .65 + .35 * Math.Sin(t * s.Speed + s.Phase);
            double alpha = (s.Layer == 0 ? 120 : s.Layer == 1 ? 190 : 255) * twinkle;
            bool near = s.Layer > 0 && (p - mouse).Length < 170;
            double r = s.R * (near ? 1.7 : 1);

            if (_warp > .05)
            {
                var tail = p - (p - center) * (.22 * _warp * (.4 + s.Depth * .6));
                dc.DrawLine(Gold(200 * _warp), tail, p);
            }
            if (s.Layer == 2)   // 近景亮星:光暈,偶爾閃出十字星芒
            {
                dc.DrawEllipse(Ivory(alpha / 7), null, p, r * 4.2, r * 4.2);
                if (twinkle > .93)
                {
                    double len = r * 6;
                    dc.DrawLine(Gold(alpha), new Point(p.X - len, p.Y), new Point(p.X + len, p.Y));
                    dc.DrawLine(Gold(alpha), new Point(p.X, p.Y - len), new Point(p.X, p.Y + len));
                }
            }
            dc.DrawEllipse(Ivory(alpha), null, p, r, r);

            if (s.Layer == 0) continue;
            if (near) dc.DrawLine(Gold(90), p, mouse);
            for (int j = i + 1; j < _stars.Length; j++)   // 星座連線(只連中景與近景)
            {
                if (_stars[j].Layer == 0) continue;
                double d = (p - pts[j]).Length;
                if (d < 115) dc.DrawLine(Gold(48 * (1 - d / 115)), p, pts[j]);
            }
        }

        if (_meteorBorn >= 0)
        {
            double age = t - _meteorBorn, fade = Math.Sin(Math.Clamp(age / 1.1, 0, 1) * Math.PI);
            var head = _meteorFrom + _meteorDir * age;
            var unit = _meteorDir; unit.Normalize();
            for (int k = 0; k < 16; k++)
            {
                double q = 1 - k / 16.0;
                var pen = new Pen(Ivory(235 * q * fade), .6 + 2.2 * q) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, head - unit * (k * 11), head - unit * ((k + 1) * 11));
            }
        }
    }
}
