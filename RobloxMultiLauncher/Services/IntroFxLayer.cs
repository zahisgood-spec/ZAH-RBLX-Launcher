using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 開場動畫的程式繪製特效層(躍遷星線 / 故障條紋 / 數位雨 / 聚能粒子)。
/// 放在開場畫面最底下,不擋滑鼠;3.6 秒後自己移除。時間軸跟原本開場一致:0.85 秒衝擊。
/// </summary>
internal sealed class IntroFxLayer : FrameworkElement
{
    private const double Impact = 0.85, Total = 3.6;

    private readonly IntroLook _look;
    private readonly FrameworkElement _logo;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Dictionary<(Color, int), Brush> _brushes = new();
    private readonly (double Ang, double Speed, double Phase, double Bright)[] _stars;
    private readonly (double Ang, double Dist, double Size, double Delay, double Spin)[] _bits;
    private readonly double[] _colSpeed = new double[120], _colPhase = new double[120];
    private FormattedText[][]? _glyphs;
    private bool _hooked;

    private IntroFxLayer(IntroLook look, FrameworkElement logo)
    {
        _look = look; _logo = logo;
        IsHitTestVisible = false;
        var r = new Random(11);
        _stars = new (double, double, double, double)[110];
        for (int i = 0; i < _stars.Length; i++)
            _stars[i] = (r.NextDouble() * Math.PI * 2, 0.7 + r.NextDouble() * 1.6, r.NextDouble(), r.NextDouble());
        _bits = new (double, double, double, double, double)[140];
        for (int i = 0; i < _bits.Length; i++)
            _bits[i] = (r.NextDouble() * Math.PI * 2, 260 + r.NextDouble() * 520, 1.5 + r.NextDouble() * 3,
                        r.NextDouble() * 0.35, (0.6 + r.NextDouble()) * (r.Next(2) == 0 ? -1 : 1));
        for (int i = 0; i < _colSpeed.Length; i++) { _colSpeed[i] = 260 + r.NextDouble() * 380; _colPhase[i] = r.NextDouble(); }
    }

    /// <summary>把特效層插在背景光點之上、光暈之下。</summary>
    public static void Attach(Panel host, IntroLook look, FrameworkElement logo)
    {
        var layer = new IntroFxLayer(look, logo);
        host.Children.Insert(Math.Min(1, host.Children.Count), layer);
        CompositionTarget.Rendering += layer.OnFrame;
        layer._hooked = true;
    }

    private void OnFrame(object? s, EventArgs e)
    {
        if (_clock.Elapsed.TotalSeconds > Total || !IsVisible) { Stop(); return; }
        InvalidateVisual();
    }

    private void Stop()
    {
        if (_hooked) { CompositionTarget.Rendering -= OnFrame; _hooked = false; }
        (Parent as Panel)?.Children.Remove(this);
    }

    private Brush B(Color c, double a)
    {
        int q = (int)Math.Round(Math.Clamp(a, 0, 1) * 20);
        if (q == 0) return Brushes.Transparent;
        if (!_brushes.TryGetValue((c, q), out var b))
        {
            var sb = new SolidColorBrush(Color.FromArgb((byte)(q * 255 / 20), c.R, c.G, c.B));
            sb.Freeze();
            _brushes[(c, q)] = b = sb;
        }
        return b;
    }

    private static Pen RoundPen(Brush b, double th) => new(b, Math.Max(0.5, th)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    private static Point Polar(Point o, double r, double a) => new(o.X + Math.Cos(a) * r, o.Y + Math.Sin(a) * r);

    /// <summary>logo 中心(特效的放射 / 匯聚中心);抓不到就用視窗中心偏上。</summary>
    private Point Origin(double w, double h)
    {
        try
        {
            if (_logo.ActualWidth > 0)
            {
                var p = _logo.TranslatePoint(new Point(_logo.ActualWidth / 2, _logo.ActualHeight / 2), this);
                if (!double.IsNaN(p.X) && !double.IsNaN(p.Y)) return p;
            }
        }
        catch { }
        return new Point(w / 2, h / 2 - 70);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, t = _clock.Elapsed.TotalSeconds;
        if (w < 10 || h < 10) return;
        var o = Origin(w, h);
        switch (_look.Id)
        {
            case "warp": Warp(dc, w, h, o, t); break;
            case "glitch": Glitch(dc, w, h, t); break;
            case "rain": Rain(dc, w, h, o, t); break;
            case "converge": Converge(dc, o, t); break;
            case "xmas": Christmas.Intro(dc, w, h, o, t, VisualTreeHelper.GetDpi(this).PixelsPerDip); break;
        }
    }

    // ───── 躍遷:星線越飛越快,撞擊後淡出 ─────
    private void Warp(DrawingContext dc, double w, double h, Point o, double t)
    {
        double max = Math.Sqrt(w * w + h * h) / 2 + 40;
        double fade = t < Impact ? Math.Min(1, t / 0.35) : Math.Max(0, 1 - (t - Impact) / 0.7);
        if (fade <= 0) return;
        double accel = t < Impact ? t * t : Impact * Impact + (t - Impact) * 0.5;
        double boost = Math.Min(1, t * 1.5);
        foreach (var s in _stars)
        {
            double u = (accel * s.Speed + s.Phase) % 1.0;
            double r = u * u * max;
            double len = Math.Min(r, 6 + r * 0.35 * boost);
            double a = fade * Math.Min(1, u * 3) * (0.35 + 0.65 * s.Bright);
            var col = s.Bright > 0.7 ? Colors.White : _look.Accent2;
            dc.DrawLine(RoundPen(B(col, a), 0.6 + 1.8 * u * s.Bright), Polar(o, r - len, s.Ang), Polar(o, r, s.Ang));
        }
    }

    // ───── 故障:色塊 + 掃描線,衝擊瞬間最劇烈 ─────
    private void Glitch(DrawingContext dc, double w, double h, double t)
    {
        double I = t < 0.3 ? 0.12
                 : t < Impact ? 0.12 + (t - 0.3) / (Impact - 0.3) * 0.7
                 : t < Impact + 0.5 ? 0.05 + 0.85 * (1 - (t - Impact) / 0.5)
                 : (t > 2.3 && t < 2.6) ? 0.4 : 0.05;
        var r = new Random((int)(t * 30) * 7919 + 13);   // 每 1/30 秒換一組,看起來像跳格
        int n = 2 + (int)(I * 16);
        for (int i = 0; i < n; i++)
        {
            double bh = 2 + r.NextDouble() * (6 + 26 * I), y = r.NextDouble() * h;
            double bw = w * (0.12 + r.NextDouble() * 0.7), x = r.NextDouble() * (w - bw);
            var c = (i & 1) == 0 ? _look.Accent2 : _look.Accent;
            dc.DrawRectangle(B(c, 0.06 + 0.22 * I * r.NextDouble()), null, new Rect(x, y, bw, bh));
        }
        var pen = new Pen(B(Colors.White, 0.04), 1);
        for (double y = 0; y < h; y += 4) dc.DrawLine(pen, new Point(0, y), new Point(w, y));
        if (t > Impact && t < Impact + 0.18)   // 撞擊瞬間的橫向撕裂
            dc.DrawRectangle(B(Colors.White, 0.5 * (1 - (t - Impact) / 0.18)), null, new Rect(0, h / 2 - 1.5, w, 3));
    }

    // ───── 數位雨:字元雨繞開 logo ─────
    private void EnsureGlyphs()
    {
        if (_glyphs != null) return;
        const string chars = "01ZAHRBLX<>/{}=+";
        var tf = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Color[] lv = { Colors.White, _look.Accent2, _look.Accent, _look.Accent, _look.Accent, _look.Accent };
        double[] al = { 1, 0.9, 0.7, 0.5, 0.32, 0.18 };
        _glyphs = new FormattedText[lv.Length][];
        for (int l = 0; l < lv.Length; l++)
        {
            var br = new SolidColorBrush(Color.FromArgb((byte)(255 * al[l]), lv[l].R, lv[l].G, lv[l].B));
            br.Freeze();
            _glyphs[l] = chars.Select(ch => new FormattedText(ch.ToString(), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, tf, 16, br, dpi)).ToArray();
        }
    }

    private void Rain(DrawingContext dc, double w, double h, Point o, double t)
    {
        double fade = t < 1.0 ? Math.Min(1, t / 0.25) : Math.Max(0, 1 - (t - 1.0) / 0.55);
        if (fade <= 0.02) return;
        EnsureGlyphs();
        const double Step = 24, Line = 20;
        const int Trail = 11;
        int cols = Math.Min(_colSpeed.Length, (int)(w / Step) + 1), tick = (int)(t * 14), len = _glyphs![0].Length;
        double span = h + Trail * Line;
        dc.PushOpacity(fade);
        for (int c = 0; c < cols; c++)
        {
            double x = c * Step + 4, head = (t * _colSpeed[c] + _colPhase[c] * span) % span;
            for (int k = 0; k < Trail; k++)
            {
                double y = head - k * Line;
                if (y < -Line || y > h) continue;
                double dx = x - o.X, dy = y - o.Y;
                if (dx * dx + dy * dy < 150 * 150) continue;   // logo 周圍留白
                int lvl = k == 0 ? 0 : 1 + (k - 1) * 5 / Trail;
                dc.DrawText(_glyphs[lvl][(c * 7 + k * 5 + (k < 3 ? tick : 0)) % len], new Point(x, y));
            }
        }
        dc.Pop();
    }

    // ───── 聚能:粒子螺旋匯聚,剛好在 0.85 秒抵達 logo ─────
    private void Converge(DrawingContext dc, Point o, double t)
    {
        if (t > Impact + 0.02) return;
        foreach (var b in _bits)
        {
            double p = Math.Clamp((t - b.Delay) / (Impact - b.Delay), 0, 1);
            if (p <= 0) continue;
            double k = p * p * p, r = b.Dist * (1 - k), ang = b.Ang + b.Spin * (1 - p);
            var head = Polar(o, r, ang);
            var tail = Polar(o, r + 10 + 70 * k, ang - b.Spin * 0.06);
            double a = Math.Min(1, p * 5) * (1 - 0.3 * k);
            var col = b.Size > 3 ? _look.Accent2 : _look.Accent;
            dc.DrawLine(RoundPen(B(col, a * 0.7), b.Size * 0.7), tail, head);
            dc.DrawEllipse(B(Colors.White, a), null, head, b.Size * 0.55, b.Size * 0.55);
        }
        double g = Math.Clamp(t / Impact, 0, 1), rad = 26 + 34 * g;
        dc.DrawEllipse(B(_look.Accent, 0.28 * g * g), null, o, rad, rad);
    }
}
