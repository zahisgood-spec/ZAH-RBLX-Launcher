using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 每套主題專屬的背景動態(畫在星空裡,星星與連線仍照常顯示)。
/// 金塵 / 霓虹雨 / 氣泡水光 / 櫻花雨 / 數字雨 / 餘燼 / 極光帷幕 / 星芒 / 夕陽飛鳥 / 月光 /
/// 玫瑰散景 / 底片顆粒 / 螢火蟲 / 紅酒煙霧 / 汽泡 / 咖啡蒸氣。
/// 新增主題:在 Render 的 switch 加一行,再寫一個方法即可。顏色一律取自主題調色盤。
/// </summary>
internal sealed class ThemeFx
{
    private sealed class Spk { public double X, Y, Vx, Vy, Age; }
    private sealed class P { public double X, Y, Vx, Vy, S, Ph, Life, Age, A; public int N; }

    private readonly Random _r = new();
    private readonly List<P> _ps = new();
    private readonly Dictionary<(int, int), SolidColorBrush> _bc = new();
    private readonly Dictionary<(int, int, int), Pen> _pc = new();
    private readonly Dictionary<(int, int), RadialGradientBrush> _gc = new();
    private readonly Dictionary<(char, int, int), FormattedText> _tc = new();
    private readonly Dictionary<int, RadialGradientBrush> _vg = new();
    private readonly List<Spk> _tr = new();
    private Point _lm;
    private double _rip = -9;
    private string _id = "";
    private double _fade, _last, _glitchAt = -9, _nextGlitch = 2, _dpi = 1;
    private DrawingContext _dc = null!;
    private double W, H, T, Dt;
    private Color[] V = null!;

    // ---- 取色(換主題時顏色會漸變,所以每格都重新讀) ----
    private Color Spark => V[K.Spark];
    private Color Star => V[K.Star];
    private Color N0 => V[K.Neb0];
    private Color N1 => V[K.Neb1];
    private Color N2 => V[K.Neb2];
    private Color Cream => V[K.Cream];
    private Color Bg => V[K.Bg];

    // ---- 小工具 ----
    private static double Dist(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);
    private double R() => _r.NextDouble();
    private double R(double a, double b) => a + (b - a) * _r.NextDouble();
    private static int Key(Color c) => c.R << 16 | c.G << 8 | c.B;
    private static int Q(double a) => Math.Clamp((int)(a / 8), 0, 32);

    private Brush B(Color c, double a)
    {
        int q = Q(a), k = Key(c);
        if (!_bc.TryGetValue((k, q), out var b)) { b = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, q * 8), c.R, c.G, c.B)); b.Freeze(); _bc[(k, q)] = b; }
        return b;
    }

    private Pen Pn(Color c, double a, double w)
    {
        int q = Q(a), k = Key(c), wi = (int)Math.Round(w * 4);
        if (!_pc.TryGetValue((k, q, wi), out var p)) { p = new Pen(B(c, q * 8), wi / 4.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); _pc[(k, q, wi)] = p; }
        return p;
    }

    /// <summary>中心實、邊緣透明的柔光。</summary>
    private Brush Glow(Color c, double a)
    {
        int q = Q(a), k = Key(c);
        if (!_gc.TryGetValue((k, q), out var g))
        {
            g = new RadialGradientBrush();
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Min(255, q * 8), c.R, c.G, c.B), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            g.Freeze(); _gc[(k, q)] = g;
        }
        return g;
    }

    private void Dot(double x, double y, double rad, Brush b) => _dc.DrawEllipse(b, null, new Point(x, y), rad, rad);

    /// <summary>四角星芒。</summary>
    private void Glint(double x, double y, double r, Color c, double a)
    {
        Dot(x, y, r * 2.2, Glow(c, a * .5));
        var p = Pn(c, a, 1);
        _dc.DrawLine(p, new Point(x - r, y), new Point(x + r, y));
        _dc.DrawLine(p, new Point(x, y - r), new Point(x, y + r));
    }

    /// <summary>不用存狀態的隨機閃爍星芒:每顆各自一明一滅,滅了就換地方。</summary>
    private void Twinkles(int n, double rate, Color c, double size, double alpha = 230)
    {
        for (int i = 0; i < n; i++)
        {
            double u = T * rate + i * .37; int cyc = (int)Math.Floor(u); double s = Math.Sin(Math.PI * (u - cyc));
            var g = new Random(cyc * 131 + i * 17);
            Glint(g.NextDouble() * W, g.NextDouble() * H, size * (.4 + .6 * s), c, alpha * s * s);
        }
    }

    private void Ensure(int n, Action<P, bool> spawn)
    {
        while (_ps.Count < n) { var p = new P(); spawn(p, true); _ps.Add(p); }
    }

    // ================= 入口 =================
    public void Render(DrawingContext dc, double w, double h, double t, double warp, double dpi, Vector look, Point mouse)
    {
        Dt = Math.Clamp(t - _last, 0, .1); _last = t;
        string id = Themes.Current.Id;
        if (id != _id) { _id = id; _ps.Clear(); _fade = 0; _rip = t; }
        _fade = Math.Min(1, _fade + Dt / .9);                      // 換主題時動態淡入
        double vis = _fade * (1 - Math.Clamp(warp, 0, 1));         // 躍遷時先收起來
        if (vis < .02) return;

        if (_bc.Count > 900) _bc.Clear();
        if (_pc.Count > 900) _pc.Clear();
        if (_gc.Count > 900) _gc.Clear();
        if (_tc.Count > 1200) _tc.Clear();
        if (Math.Abs(dpi - _dpi) > .01) { _dpi = dpi; _tc.Clear(); }

        _dc = dc; W = w; H = h; T = t; V = Th.Now.Values;
        dc.PushOpacity(vis);
        dc.PushTransform(new TranslateTransform(-look.X * 16, -look.Y * 10));   // 滑鼠視差
        Ambient();
        MouseForce(mouse);
        switch (id)
        {
            case "gold": Gold(); break;
            case "cyber": Cyber(); break;
            case "ocean": Ocean(); break;
            case "sakura": Sakura(); break;
            case "terminal": Terminal(); break;
            case "lava": Lava(); break;
            case "aurora": Aurora(); break;
            case "twilight": Twilight(); break;
            case "sunset": Sunset(); break;
            case "midnight": Midnight(); break;
            case "rosegold": RoseGold(); break;
            case "mono": Mono(); break;
            case "forest": Forest(); break;
            case "wine": Wine(); break;
            case "mint": Mint(); break;
            case "mocha": Mocha(); break;
        }
        Vignette();
        dc.Pop(); dc.Pop();
        Cursor(mouse);
        Ripple();
    }

    /// <summary>每套主題都有的遠景:幾團很淡的大光暈緩緩漂移,補上空間感。</summary>
    private void Ambient()
    {
        if (_id is "terminal" or "mono") return;
        Color[] cs = { N0, N1, N2 };
        for (int i = 0; i < 8; i++)
        {
            double x = W * ((i * .137 + .1) % 1) + Math.Sin(T * .05 + i) * 60, y = H * ((i * .291 + .2) % 1) + Math.Cos(T * .04 + i * 1.3) * 40, r = 40 + i * 13 % 50;
            _dc.DrawEllipse(Glow(cs[i % 3], 22 + 6 * Math.Sin(T * .3 + i)), null, new Point(x, y), r * 2, r * 2);
        }
    }

    /// <summary>滑鼠靠近時,飄動的粒子會被輕輕推開。</summary>
    private void MouseForce(Point m)
    {
        if (_id == "terminal") return;
        foreach (var p in _ps)
        {
            double dx = p.X - m.X, dy = p.Y - m.Y, d = Math.Sqrt(dx * dx + dy * dy);
            if (d is < 1 or > 130) continue;
            double f = (1 - d / 130) * 220 * Dt;
            p.X += dx / d * f; p.Y += dy / d * f;
        }
    }

    /// <summary>滑鼠光暈 + 移動時灑落的小火花。</summary>
    private void Cursor(Point m)
    {
        if (m.X >= 0 && m.Y >= 0 && m.X <= W && m.Y <= H)
        {
            Dot(m.X, m.Y, 80, Glow(Spark, 34));
            if (Dist(m.X - _lm.X, m.Y - _lm.Y) > 7 && _tr.Count < 60)
            {
                _lm = m; _tr.Add(new Spk { X = m.X, Y = m.Y, Vx = R(-30, 30), Vy = R(-30, 30) + 20 });
            }
        }
        for (int i = _tr.Count - 1; i >= 0; i--)
        {
            var t = _tr[i]; t.Age += Dt;
            double k = t.Age / .8;
            if (k >= 1) { _tr.RemoveAt(i); continue; }
            t.X += t.Vx * Dt; t.Y += t.Vy * Dt; t.Vy += 40 * Dt;
            double a = 230 * (1 - k) * (1 - k);
            Dot(t.X, t.Y, 7, Glow(Spark, a * .6));
            Dot(t.X, t.Y, 2.2 * (1 - k) + .4, B(i % 2 == 0 ? Star : Spark, a));
        }
    }

    /// <summary>切換主題時,從畫面中心擴散的兩圈光環。</summary>
    private void Ripple()
    {
        double k = (T - _rip) / 1.4;
        if (k is < 0 or >= 1) return;
        double big = Math.Max(W, H) * .8;
        for (int i = 0; i < 2; i++)
        {
            double kk = k - i * .12;
            if (kk <= 0) continue;
            double e = 1 - Math.Pow(1 - kk, 3), f = 1 - kk;
            _dc.DrawEllipse(null, Pn(Spark, 150 * f * f, 3 - i), new Point(W / 2, H / 2), e * big, e * big * .75);
        }
    }

    /// <summary>四角壓暗,畫面更有景深。</summary>
    private void Vignette()
    {
        var bg = V[K.Bg]; int k = Key(bg);
        if (_vg.Count > 60) _vg.Clear();
        if (!_vg.TryGetValue(k, out var g))
        {
            g = new RadialGradientBrush { RadiusX = .75, RadiusY = .75 };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, bg.R, bg.G, bg.B), .55));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(150, bg.R, bg.G, bg.B), 1));
            g.Freeze(); _vg[k] = g;
        }
        _dc.DrawRectangle(g, null, new Rect(-30, -30, W + 60, H + 60));
    }

    // ================= 經典金:緩緩上升的金塵,偶爾閃出星芒 =================
    private void Gold()
    {
        for (int i = 0; i < 3; i++)   // 斜斜的柔光束
        {
            double x0 = W * (.25 + i * .28) + Math.Sin(T * .12 + i * 2) * 60;
            _dc.DrawLine(Pn(Cream, 10 + 5 * Math.Sin(T * .35 + i), 90 + i * 20), new Point(x0, -20), new Point(x0 - 200, H));
        }
        void Sp(P p, bool first) { p.X = R() * W; p.Y = first ? R() * H : H + 10; p.Vy = -R(8, 24); p.S = R(.8, 2.2); p.Ph = R() * 6.28; p.A = R(.5, 1); }
        Ensure(46, Sp);
        foreach (var p in _ps)
        {
            p.Y += p.Vy * Dt;
            if (p.Y < -10) Sp(p, false);
            double x = p.X + Math.Sin(T * .6 + p.Ph) * 14, tw = .5 + .5 * Math.Sin(T * 2 + p.Ph), a = 200 * p.A * tw;
            Dot(x, p.Y, p.S * 5, Glow(Spark, a * .6));
            Dot(x, p.Y, p.S, B(Cream, a + 40));
            if (tw > .96) Glint(x, p.Y, p.S * 5, Spark, 200);
        }
        Twinkles(6, .5, Cream, 14);
    }

    // ================= 賽博龐克:斜落霓虹雨、掃描線、不定時故障條 =================
    private void Cyber()
    {
        void Sp(P p, bool first) { p.X = R() * (W + 200); p.Y = first ? R() * H : -R(0, 200); p.Vy = R(500, 950); p.S = R(30, 90); p.N = _r.Next(2); p.A = R(.4, 1); }
        Ensure(36, Sp);
        foreach (var p in _ps)
        {
            p.Y += p.Vy * Dt;
            if (p.Y - p.S > H) Sp(p, false);
            double x = p.X - p.Y * .16;
            _dc.DrawLine(Pn(p.N == 0 ? Spark : N1, 120 * p.A, 1.4), new Point(x - p.S * .16, p.Y - p.S), new Point(x, p.Y));
        }
        double hz = H * .7;                                          // 霓虹網格地平線
        Dot(W / 2, hz, W * .6, Glow(Spark, 26));
        _dc.DrawEllipse(Glow(N0, 80), null, new Point(W / 2, hz - 10), 140, 140);                       // 霓虹落日
        _dc.DrawEllipse(null, Pn(Spark, 110, 1.5), new Point(W / 2, hz - 10), 70, 70);
        for (int i = 0; i < 10; i++)
        {
            double f = ((i + T * .5) % 10) / 10, gy = hz + (H - hz) * f * f;
            _dc.DrawLine(Pn(Spark, 70 * f, 1), new Point(0, gy), new Point(W, gy));
        }
        for (int j = -10; j <= 10; j++)
            _dc.DrawLine(Pn(N1, 50, 1), new Point(W / 2 + j * W * .012, hz), new Point(W / 2 + j * W * .12, H));
        double y = (T * 90) % (H + 200) - 100;                      // 掃描線
        _dc.DrawLine(Pn(N1, 22, 60), new Point(0, y), new Point(W, y));
        _dc.DrawLine(Pn(N1, 70, 1.2), new Point(0, y), new Point(W, y));

        if (T >= _nextGlitch) { _glitchAt = T; _nextGlitch = T + R(2.5, 6.5); }
        if (T - _glitchAt < .2)                                      // 故障條
        {
            var g = new Random((int)(T * 40));
            for (int i = 0; i < 5; i++)
            {
                double gy = g.NextDouble() * H, gh = 2 + g.NextDouble() * 18, off = (g.NextDouble() - .5) * 60;
                _dc.DrawRectangle(B(i % 2 == 0 ? Spark : N1, 38), null, new Rect(Math.Max(0, off), gy, W * (.3 + g.NextDouble() * .7), gh));
            }
        }
    }

    // ================= 深海:上升氣泡 + 水面搖曳的光束 =================
    private void Ocean()
    {
        for (int i = 0; i < 5; i++)
        {
            double x0 = W * (.1 + i * .2) + Math.Sin(T * .15 + i * 1.7) * 70;
            _dc.DrawLine(Pn(Star, 16 + 8 * Math.Sin(T * .4 + i * 2), 70 + i * 14), new Point(x0, -20), new Point(x0 - 220, H));
        }
        void Sp(P p, bool first)
        {
            if (first) p.N = _ps.Count < 30 ? 0 : 1;
            p.X = R() * W; p.Ph = R() * 6.28; p.A = R(.5, 1);
            if (p.N == 0) { p.Y = first ? R() * H : H + 12; p.Vy = -R(18, 55); p.S = R(2, 8); }
            else { p.Y = first ? R() * H : H + 120; p.Vy = -R(8, 18); p.S = R(22, 40); }
        }
        Ensure(34, Sp);
        foreach (var p in _ps)
        {
            p.Y += p.Vy * Dt;
            if (p.N == 0)
            {
                if (p.Y < -12) Sp(p, false);
                double x = p.X + Math.Sin(T * 1.1 + p.Ph) * 10 * (p.S / 8 + .3);
                _dc.DrawEllipse(B(Star, 14 * p.A), Pn(Star, 120 * p.A, 1), new Point(x, p.Y), p.S, p.S);
                Dot(x - p.S * .35, p.Y - p.S * .35, p.S * .22, B(Star, 160 * p.A));
            }
            else   // 水母:鐘罩收縮推進,觸手搖擺
            {
                if (p.Y < -p.S * 6) Sp(p, false);
                double pu = Math.Sin(T * 1.6 + p.Ph), x = p.X + Math.Sin(T * .3 + p.Ph) * 30, rx = p.S * (1 + .1 * pu), ry = p.S * .75 * (1 - .12 * pu);
                Dot(x, p.Y, p.S * 3.2, Glow(N1, 70));
                _dc.DrawEllipse(B(Star, 34), Pn(Star, 120, 1.2), new Point(x, p.Y), rx, ry);
                _dc.DrawEllipse(B(Spark, 40), null, new Point(x, p.Y - ry * .15), rx * .6, ry * .55);
                for (int i = 0; i < 5; i++)
                {
                    var prev = new Point(x + (i - 2) * rx * .42, p.Y + ry * .8);
                    for (int k = 1; k <= 6; k++)
                    {
                        var cur = new Point(x + (i - 2) * rx * .42 + Math.Sin(T * 1.5 + p.Ph - k * .7 + i) * p.S * .12 * k, p.Y + ry * .8 + k * p.S * .3);
                        _dc.DrawLine(Pn(Star, 80 * (1 - k / 7.0), 1.3), prev, cur);
                        prev = cur;
                    }
                }
            }
        }
    }

    // ================= 櫻花:隨風飄落、翻轉的花瓣 =================
    private void Sakura()
    {
        Dot(W * .1, 0, W * .35, Glow(Spark, 30 + 8 * Math.Sin(T * .5)));   // 角落的粉色柔光
        Dot(W * .95, H * .2, W * .25, Glow(N0, 26));
        void Sp(P p, bool first)
        {
            if (first) p.N = _ps.Count < 36 ? 0 : 1;   // 36 片近景 + 20 片遠景(小、慢、淡)
            p.X = R() * (W + 200) - 100; p.Y = first ? R() * H : -R(10, 80); p.Vy = R(28, 60); p.Vx = R(-10, 18); p.S = R(4, 8.5); p.Ph = R() * 6.28; p.A = R(.55, 1); p.Life = R(-1.5, 1.5);
            if (p.N == 1) { p.S *= .5; p.Vy *= .6; p.A *= .5; }
        }
        Ensure(56, Sp);
        double wind = 22 + 26 * Math.Sin(T * .25);
        foreach (var p in _ps)
        {
            p.Y += (p.Vy + Math.Sin(T * 1.3 + p.Ph) * 10) * Dt;
            p.X += (wind + p.Vx + Math.Sin(T * .9 + p.Ph) * 18) * Dt;
            if (p.Y > H + 20 || p.X > W + 60) Sp(p, false);
            double rot = (T * 40 * p.Life + p.Ph * 57) % 360;
            double flip = .55 + .45 * Math.Abs(Math.Cos(T * 1.2 * (.5 + Math.Abs(p.Life)) + p.Ph));
            _dc.PushTransform(new RotateTransform(rot, p.X, p.Y));
            _dc.DrawEllipse(B(Spark, 215 * p.A), null, new Point(p.X, p.Y), p.S, p.S * .55 * flip);
            _dc.DrawEllipse(B(Star, 120 * p.A), null, new Point(p.X - p.S * .2, p.Y), p.S * .45, p.S * .22 * flip);
            _dc.Pop();
        }
    }

    // ================= 復古終端機:綠色數字雨 + 掃描光帶 =================
    private const string Glyphs = "0123456789ABCDEF<>/\\|=+*#%$&";

    private FormattedText Tx(char ch, int lvl)
    {
        var c = lvl >= 6 ? Star : Spark;
        if (!_tc.TryGetValue((ch, lvl, Key(c)), out var f))
        {
            f = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Consolas"), 14, B(c, lvl >= 6 ? 255 : 30 + lvl * 40), _dpi);
            _tc[(ch, lvl, Key(c))] = f;
        }
        return f;
    }

    private void Terminal()
    {
        const double step = 26, row = 16;
        int cols = Math.Min(80, (int)(W / step) + 1);
        void Sp(P p, bool first) { p.Y = first ? R(-H, H) : -R(0, H * .6); p.Vy = R(70, 220); p.N = _r.Next(5, 13); p.Ph = R() * 100; }
        Ensure(cols, Sp);
        for (int i = 0; i < _ps.Count; i++)
        {
            var p = _ps[i]; double x = i * step + 6;
            if (x > W) break;
            p.Y += p.Vy * Dt;
            if (p.Y - p.N * row > H) Sp(p, false);
            for (int k = 0; k < p.N; k++)
            {
                double y = p.Y - k * row;
                if (y < -row || y > H) continue;
                int lvl = k == 0 ? 6 : Math.Clamp(5 - k * 5 / p.N, 0, 5);
                if (lvl == 0) continue;
                int idx = ((int)p.Ph + i * 7 + (int)Math.Floor(p.Y / row - k) * 13 + (k % 3 == 0 ? (int)(T * 8) : 0)) % Glyphs.Length;
                if (idx < 0) idx += Glyphs.Length;
                _dc.DrawText(Tx(Glyphs[idx], lvl), new Point(x, y));
            }
        }
        const string cmd = "> launch --multi";                          // 打字機游標
        int n = (int)(T * 6 % (cmd.Length + 14));
        string typed = cmd[..Math.Min(n, cmd.Length)] + ((int)(T * 2) % 2 == 0 ? "█" : " ");
        _dc.DrawText(new FormattedText(typed, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 16, B(Spark, 210), _dpi), new Point(28, H - 48));
        double sy = (T * 70) % (H + 160) - 80;                       // CRT 掃描光帶
        _dc.DrawLine(Pn(Spark, 14, 70), new Point(0, sy), new Point(W, sy));
    }

    // ================= 熔岩:底部熱浪呼吸 + 往上飄的餘燼 =================
    private void Lava()
    {
        double pulse = .75 + .25 * Math.Sin(T * 1.7) + .08 * Math.Sin(T * 5.3);
        for (int i = 0; i < 5; i++)   // 熔岩燈般慢慢升起的岩漿團
        {
            double ph = (T * .03 + i * .2) % 1, bx = W * (.12 + .19 * i) + Math.Sin(T * .25 + i * 2) * 40, by = H * (1.05 - .6 * ph), bs = Math.Sin(Math.PI * ph), br = 40 + 30 * Math.Sin(T * .7 + i);
            _dc.DrawEllipse(Glow(Spark, 38 * bs), null, new Point(bx, by), br * 1.2, br * (1.2 + .3 * Math.Sin(T * 1.1 + i)));
        }
        _dc.DrawEllipse(Glow(N1, 90 * pulse), null, new Point(W * .5, H * 1.02), W * .75, H * .38);
        _dc.DrawEllipse(Glow(Spark, 50 * pulse), null, new Point(W * (.25 + .1 * Math.Sin(T * .4)), H * 1.05), W * .35, H * .25);
        void Sp(P p, bool first) { p.X = R() * W; p.Y = first ? R() * H : H + 8; p.Vy = -R(40, 130); p.Vx = R(-14, 14); p.S = R(1, 3.2); p.Ph = R() * 6.28; }
        Ensure(55, Sp);
        foreach (var p in _ps)
        {
            p.Y += p.Vy * Dt; p.X += (p.Vx + Math.Sin(T * 2 + p.Ph) * 20) * Dt;
            if (p.Y < -10) Sp(p, false);
            double a = 255 * Math.Clamp(p.Y / H * 1.3, 0, 1) * (.65 + .35 * Math.Sin(T * 9 + p.Ph));
            _dc.DrawLine(Pn(Spark, a * .45, p.S * .8), new Point(p.X, p.Y - p.Vy * .07), new Point(p.X, p.Y));   // 拖尾
            Dot(p.X, p.Y, p.S * 5, Glow(Spark, a * .7));
            Dot(p.X, p.Y, p.S * .8, B(Cream, a));
        }
    }

    // ================= 極光:三條起伏飄動的光幕 =================
    private void Aurora()
    {
        Color[] cs = { N0, N1, N2 };
        for (int r = 0; r < 3; r++)
            for (double x = -20; x < W + 20; x += 22)
            {
                double u = x / W;
                double top = H * (.12 + r * .09) + Math.Sin(u * 5 + T * .35 * (r + 1) + r * 2) * H * .05 + Math.Sin(u * 11 - T * .5 + r) * H * .015;
                double len = H * (.22 + .1 * Math.Sin(u * 3 + T * .25 + r * 1.3));
                double a = 100 * (.55 + .45 * Math.Sin(u * 7 - T * .6 + r * 2.1));
                _dc.DrawLine(Pn(cs[r], a * .35, 26), new Point(x, top), new Point(x, top + len));
                _dc.DrawLine(Pn(cs[r], a * .5, 22), new Point(x, top), new Point(x, top + len * .6));
                _dc.DrawLine(Pn(cs[r], a * .75, 16), new Point(x, top), new Point(x, top + len * .25));
            }
        Dot(W * .5, 0, W * .7, Glow(N0, 22 + 8 * Math.Sin(T * .3)));        // 天頂的綠光
        for (int i = 0; i < 14; i++)                                            // 閃動的細光絲
        {
            double u = (i * .0711 + T * .01) % 1, x = u * W, fl = Math.Max(0, Math.Sin(T * 1.7 + i * 2.3));
            double top = H * .21 + Math.Sin(u * 5 + T * .7) * H * .05;
            _dc.DrawLine(Pn(Star, 70 * fl, 1), new Point(x, top), new Point(x, top + H * (.12 + .1 * fl)));
        }
    }

    // ================= 暮光紫:飄動的紫霧 + 一明一滅的星芒 =================
    private void Twilight()
    {
        Color[] cs = { N0, N1, N2 };
        for (int i = 0; i < 3; i++)
            _dc.DrawEllipse(Glow(cs[i], 46 + 14 * Math.Sin(T * .3 + i)), null,
                new Point(W * (.2 + .3 * i) + Math.Sin(T * .1 + i * 2) * 80, H * (.3 + .2 * i) + Math.Cos(T * .08 + i) * 40), W * .3, H * .2);
        void Sp(P p, bool first) { p.X = R() * W; p.Y = R() * H; p.Life = R(3, 6); p.Age = first ? R() * p.Life : 0; p.S = R(5, 13); p.N = _r.Next(2); }
        Ensure(22, Sp);
        foreach (var p in _ps)
        {
            p.Age += Dt;
            if (p.Age > p.Life) { Sp(p, false); continue; }
            double s = Math.Sin(Math.PI * p.Age / p.Life);
            Glint(p.X, p.Y, p.S * (.4 + .6 * s), p.N == 0 ? Star : Spark, 230 * s * s);
        }
        for (int i = 0; i < _ps.Count; i++)   // 亮起來的星之間浮現星座連線
            for (int j = i + 1; j < _ps.Count; j++)
            {
                P a = _ps[i], b = _ps[j]; double d = Dist(a.X - b.X, a.Y - b.Y);
                if (d > 230) continue;
                double ia = Math.Sin(Math.PI * Math.Clamp(a.Age / a.Life, 0, 1)), ib = Math.Sin(Math.PI * Math.Clamp(b.Age / b.Life, 0, 1));
                _dc.DrawLine(Pn(Star, 70 * (1 - d / 230) * ia * ib, 1), new Point(a.X, a.Y), new Point(b.X, b.Y));
            }
    }

    // ================= 夕陽:呼吸的落日、飄過的雲帶、飛鳥 =================
    private void Sunset()
    {
        double pulse = .8 + .2 * Math.Sin(T * .6);
        _dc.DrawEllipse(Glow(N0, 95 * pulse), null, new Point(W * .5, H), W * .55, H * .45);
        _dc.DrawEllipse(Glow(Cream, 120 * pulse), null, new Point(W * .5, H * 1.02), 140, 140);
        for (int i = 0; i < 7; i++)   // 從落日扇形散開的光芒
        {
            double ang = -Math.PI / 2 + (i - 3) * .27 + Math.Sin(T * .15 + i) * .05, len = H * 1.3;
            _dc.DrawLine(Pn(Cream, 9 + 5 * Math.Sin(T * .5 + i), 46), new Point(W * .5, H * 1.02), new Point(W * .5 + Math.Cos(ang) * len, H * 1.02 + Math.Sin(ang) * len));
        }
        for (int i = 0; i < 6; i++)
        {
            double x = ((T * (10 + i * 4) + i * W * .22) % (W + 500)) - 250;
            _dc.DrawEllipse(B(i % 2 == 0 ? N1 : Spark, 20), null, new Point(x, H * (.35 + .09 * i)), 220 + i * 30, 10 + i * 2.5);
        }
        void Sp(P p, bool first) { p.X = first ? R() * W : -20; p.Y = H * R(.1, .45); p.Vx = R(35, 70); p.S = R(.7, 1.3); p.Ph = R() * 6.28; }
        Ensure(4, Sp);
        foreach (var p in _ps)
        {
            p.X += p.Vx * Dt;
            if (p.X > W + 20) Sp(p, false);
            double y = p.Y + Math.Sin(T * .8 + p.Ph) * 6, f = Math.Sin(T * 7 + p.Ph) * 4 * p.S, s = p.S;
            var pen = Pn(Cream, 150, 1.5);
            _dc.DrawLine(pen, new Point(p.X - 9 * s, y - 4 * s - f), new Point(p.X, y));
            _dc.DrawLine(pen, new Point(p.X, y), new Point(p.X + 9 * s, y - 4 * s - f));
        }
    }

    // ================= 午夜藍:呼吸的月亮 + 飄動夜霧 + 月塵 =================
    private void Midnight()
    {
        var m = new Point(W - Math.Max(130, W * .1), Math.Max(110, H * .14));
        double b = .85 + .15 * Math.Sin(T * .5);
        Dot(m.X, m.Y, 230, Glow(N1, 80 * b));
        Dot(m.X, m.Y, 110, Glow(Star, 60 * b));
        _dc.DrawGeometry(B(Star, 235), null, new CombinedGeometry(GeometryCombineMode.Exclude,
            new EllipseGeometry(m, 24, 24), new EllipseGeometry(new Point(m.X + 11, m.Y - 6), 21, 21)));
        double cx = ((T * 14) % (W + 700)) - 350;                               // 偶爾飄過月亮的雲
        _dc.DrawEllipse(Glow(Bg, 160), null, new Point(cx, m.Y + 14), 280, 40);
        Twinkles(8, .35, Star, 10);
        for (int i = 0; i < 3; i++)
            _dc.DrawEllipse(Glow(N0, 30), null, new Point(W * (.5 + .4 * Math.Sin(T * .05 + i * 2)), H * (.75 + .1 * i)), W * .5, 60);
        void Sp(P p, bool first) { p.X = R() * W; p.Y = first ? R() * H : -6; p.Vx = -R(4, 10); p.Vy = R(6, 14); p.S = R(.8, 1.8); p.Ph = R() * 6.28; }
        Ensure(22, Sp);
        foreach (var p in _ps)
        {
            p.X += p.Vx * Dt; p.Y += p.Vy * Dt;
            if (p.Y > H + 6 || p.X < -6) Sp(p, false);
            double a = 190 * (.4 + .6 * Math.Abs(Math.Sin(T * 1.2 + p.Ph)));
            Dot(p.X, p.Y, p.S * 4, Glow(Star, a * .5));
            Dot(p.X, p.Y, p.S, B(Star, a));
        }
    }

    // ================= 玫瑰金:柔焦散景光圈 + 閃爍亮點 =================
    private void RoseGold()
    {
        double sw = (T % 9) / 9;                                                // 每隔幾秒掃過的絲綢光澤
        _dc.DrawLine(Pn(Cream, 20 * Math.Sin(Math.PI * sw), 120), new Point(-200 + (W + 400) * sw, -10), new Point(-320 + (W + 400) * sw, H + 10));
        void Sp(P p, bool first)
        {
            if (first) p.N = _ps.Count < 20 ? 0 : 1;
            if (p.N == 0) { p.X = R() * W; p.Y = first ? R() * H : H + 60; p.Vy = -R(10, 30); p.S = R(12, 44); p.Ph = R() * 6.28; p.A = R(.4, 1); p.Life = _r.Next(3); }
            else { p.X = R() * W; p.Y = R() * H; p.Life = R(.5, 1.3); p.Age = first ? R() * p.Life : 0; p.S = R(5, 11); }
        }
        Ensure(36, Sp);
        Color[] cs = { Spark, Cream, N0 };
        foreach (var p in _ps)
        {
            if (p.N == 0)
            {
                p.Y += p.Vy * Dt;
                if (p.Y < -60) Sp(p, false);
                var c = cs[(int)p.Life];
                double pulse = .6 + .4 * Math.Sin(T * .8 + p.Ph);
                _dc.DrawEllipse(B(c, 14 * p.A * pulse + 6), Pn(c, 40 * p.A * pulse, 1), new Point(p.X + Math.Sin(T * .3 + p.Ph) * 12, p.Y), p.S, p.S);
            }
            else
            {
                p.Age += Dt;
                if (p.Age > p.Life) { Sp(p, false); continue; }
                double s = Math.Sin(Math.PI * p.Age / p.Life);
                Glint(p.X, p.Y, p.S * s, Cream, 230 * s);
            }
        }
    }

    // ================= 黑白極簡:老底片顆粒、閃爍、光柱與刮痕 =================
    private void Mono()
    {
        double x = ((T * 55) % (W + 600)) - 300;
        _dc.DrawLine(Pn(Star, 9, 160), new Point(x, -10), new Point(x - 120, H + 10));
        var g = new Random((int)(T * 24));
        for (int i = 0; i < 90; i++)
            _dc.DrawRectangle(B(Star, g.Next(10, 46)), null, new Rect(g.NextDouble() * W, g.NextDouble() * H, 1.4, 1.4));
        if (Math.Sin(T * 17.3) * Math.Sin(T * 3.1) > .93) _dc.DrawRectangle(B(Star, 10), null, new Rect(0, 0, W, H));
        if (T % 7 < .12)
        {
            double sx = new Random((int)(T / 7)).NextDouble() * W;
            _dc.DrawLine(Pn(Star, 60, 1), new Point(sx, 0), new Point(sx + 3, H));
        }
        double m = 26, L = 30; var vp = Pn(Star, 130, 1.5);                     // 攝影機觀景框 + 計時碼
        foreach (var (cx, cy, dx, dy) in new[] { (m, m, 1, 1), (W - m, m, -1, 1), (m, H - m, 1, -1), (W - m, H - m, -1, -1) })
        {
            _dc.DrawLine(vp, new Point(cx, cy), new Point(cx + dx * L, cy));
            _dc.DrawLine(vp, new Point(cx, cy), new Point(cx, cy + dy * L));
        }
        if ((int)T % 2 == 0) Dot(W - 190, 46, 4, B(Star, 200));
        string tc = $"{(int)(T / 3600):00}:{(int)(T / 60) % 60:00}:{(int)T % 60:00}:{(int)(T * 24) % 24:00}";
        _dc.DrawText(new FormattedText("REC " + tc, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 13, B(Star, 170), _dpi), new Point(W - 178, 37));
    }

    // ================= 森林:漫遊閃爍的螢火蟲、落葉、地面薄霧 =================
    private void Forest()
    {
        for (int i = 0; i < 4; i++)   // 樹冠縫隙灑下的光
        {
            double x0 = W * (.15 + i * .24) + Math.Sin(T * .1 + i * 1.6) * 50;
            _dc.DrawLine(Pn(Spark, 14 + 7 * Math.Sin(T * .3 + i * 2), 60 + i * 18), new Point(x0, -20), new Point(x0 - 170, H));
        }
        _dc.DrawEllipse(Glow(N0, 40), null, new Point(W * (.3 + .4 * Math.Sin(T * .07)), H), W * .6, H * .22);
        _dc.DrawEllipse(Glow(N1, 28), null, new Point(W * (.7 - .3 * Math.Sin(T * .05)), H * 1.02), W * .5, H * .18);
        void Sp(P p, bool first)
        {
            if (first) p.N = _ps.Count < 24 ? 0 : 1;
            p.Ph = R() * 6.28;
            if (p.N == 0) { p.X = R() * W; p.Y = R() * H; p.Vx = R(-6, 6); p.Vy = R(-6, 6); p.S = R(1.4, 2.6); }
            else { p.X = R() * W; p.Y = first ? R() * H : -12; p.Vy = R(18, 40); p.Vx = R(-8, 8); p.S = R(6, 11); p.Life = R(-1, 1); }
        }
        Ensure(31, Sp);
        foreach (var p in _ps)
        {
            if (p.N == 0)
            {
                p.X += (Math.Sin(T * .5 + p.Ph * 3) * 18 + p.Vx) * Dt;
                p.Y += (Math.Cos(T * .4 + p.Ph * 2) * 14 + p.Vy) * Dt;
                p.X = (p.X + W) % W; p.Y = (p.Y + H) % H;
                double a = 255 * Math.Pow(Math.Max(0, Math.Sin(T * 1.1 + p.Ph * 4)), 3);
                if (a < 8) continue;
                Dot(p.X, p.Y, p.S * 9, Glow(Spark, a * .8));
                Dot(p.X, p.Y, p.S, B(Star, a));
            }
            else
            {
                p.Y += p.Vy * Dt; p.X += (p.Vx + Math.Sin(T + p.Ph) * 16) * Dt;
                if (p.Y > H + 14) Sp(p, false);
                _dc.PushTransform(new RotateTransform((T * 45 * p.Life + p.Ph * 57) % 360, p.X, p.Y));
                _dc.DrawEllipse(B(Spark, 150), null, new Point(p.X, p.Y), p.S, p.S * .4);
                _dc.Pop();
            }
        }
    }

    // ================= 紅酒:緩緩升騰擴散的煙霧 + 滑落的酒滴 =================
    private void Wine()
    {
        _dc.DrawEllipse(Glow(N0, 45 + 12 * Math.Sin(T * .5)), null, new Point(W * .5, H * 1.05), W * .7, H * .3);
        for (int i = 0; i < 3; i++)   // 酒面的漣漪
        {
            double u = T * .25 + i / 3.0; int cyc = (int)Math.Floor(u); double ph = u - cyc;
            double rx = W * (.15 + .7 * new Random(cyc * 7 + i).NextDouble());
            _dc.DrawEllipse(null, Pn(Spark, 110 * (1 - ph), 1.4), new Point(rx, H * .88), ph * 200, ph * 50);
        }
        void Sp(P p, bool first)
        {
            if (first) p.N = _ps.Count < 8 ? 0 : 1;
            p.X = R() * W; p.Ph = R() * 6.28;
            if (p.N == 0) { p.Y = first ? R() * H : H + 80; p.Vy = -R(14, 30); p.S = R(90, 200); p.A = R(.6, 1); }
            else { p.Y = first ? R() * H : -20; p.Vy = R(60, 140); p.S = R(8, 16); p.A = R(.5, 1); }
        }
        Ensure(18, Sp);
        foreach (var p in _ps)
        {
            p.Y += p.Vy * Dt;
            if (p.N == 0)
            {
                p.S += 5 * Dt; p.X += Math.Sin(T * .2 + p.Ph) * 12 * Dt;
                if (p.Y < -100 || p.S > 260) { Sp(p, false); continue; }
                double a = 50 * p.A * Math.Sin(Math.PI * Math.Clamp((H + 80 - p.Y) / (H + 160), 0, 1));
                _dc.DrawEllipse(Glow(N1, a), null, new Point(p.X, p.Y), p.S, p.S * .6);
            }
            else
            {
                if (p.Y > H + 20) { Sp(p, false); continue; }
                _dc.DrawLine(Pn(Spark, 90 * p.A, 1.6), new Point(p.X, p.Y - p.S), new Point(p.X, p.Y));
                Dot(p.X, p.Y, 2, B(Star, 200 * p.A));
            }
        }
    }

    // ================= 薄荷:快速冒泡的氣泡水,到頂「啵」地破掉 =================
    private void Mint()
    {
        _dc.DrawEllipse(Glow(N0, 36 + 8 * Math.Sin(T * .6)), null, new Point(W * .5, H * 1.05), W * .7, H * .3);
        Twinkles(10, .4, Star, 9);   // 冰晶般的閃光
        void Sp(P p, bool first) { p.X = R() * W; p.Y = first ? R() * H : H + 6; p.Vy = -R(50, 150); p.S = R(1.2, 3.6); p.Ph = R() * 6.28; p.Life = R(H * .05, H * .55); p.N = 0; }
        Ensure(56, Sp);
        foreach (var p in _ps)
        {
            if (p.N == 0)
            {
                p.Y += p.Vy * Dt;
                double x = p.X + Math.Sin(T * 3 + p.Ph) * 3;
                _dc.DrawEllipse(B(Star, 38), Pn(Spark, 150, 1), new Point(x, p.Y), p.S, p.S);
                if (p.Y < p.Life) { p.N = 1; p.Age = 0; p.X = x; }
            }
            else
            {
                p.Age += Dt;
                double k = p.Age / .3;
                if (k >= 1) { Sp(p, false); continue; }
                double rr = p.S * (1 + 3 * k);
                _dc.DrawEllipse(null, Pn(Star, 180 * (1 - k), 1), new Point(p.X, p.Y), rr, rr);
            }
        }
    }

    // ================= 摩卡:往上飄的咖啡蒸氣 + 溫暖的碎光 =================
    private void Mocha()
    {
        _dc.DrawEllipse(Glow(N1, 36), null, new Point(W * .5, H * 1.05), W * .7, H * .3);
        for (int i = 0; i < 9; i++)
        {
            double bx = W * (.08 + .84 * i / 8.0) + Math.Sin(T * .1 + i) * 30, ph = i * 1.9, fade = .6 + .4 * Math.Sin(T * .4 + ph);
            var prev = new Point(bx, H + 10);
            for (int k = 1; k <= 16; k++)
            {
                var cur = new Point(bx + Math.Sin(T * .9 + ph - k * .55) * (5 + k * 2.6), H + 10 - k * H * .045);
                _dc.DrawLine(Pn(Cream, 34 * (1 - k / 16.0) * fade, 7 + k * .9), prev, cur);
                prev = cur;
            }
        }
        void Sp(P p, bool first)
        {
            if (first) p.N = _ps.Count < 26 ? 0 : 1;   // 26 顆碎光 + 6 顆慢慢轉的咖啡豆
            p.X = R() * W; p.Y = first ? R() * H : -14; p.Ph = R() * 6.28;
            if (p.N == 0) { p.Vy = R(5, 16); p.Vx = R(-4, 4); p.S = R(.8, 2); }
            else { p.Vy = R(14, 30); p.Vx = R(-6, 6); p.S = R(6, 11); p.Life = R(-1, 1); }
        }
        Ensure(32, Sp);
        foreach (var p in _ps)
        {
            p.Y += p.Vy * Dt; p.X += p.Vx * Dt;
            if (p.Y > H + 14) { Sp(p, false); continue; }
            if (p.N == 1)
            {
                _dc.PushTransform(new RotateTransform((T * 30 * p.Life + p.Ph * 57) % 360, p.X, p.Y));
                _dc.DrawEllipse(B(Spark, 120), null, new Point(p.X, p.Y), p.S, p.S * .62);
                _dc.DrawLine(Pn(Bg, 200, 1.2), new Point(p.X - p.S * .8, p.Y), new Point(p.X + p.S * .8, p.Y));
                _dc.Pop(); continue;
            }
            double a = 200 * (.3 + .7 * Math.Abs(Math.Sin(T + p.Ph)));
            Dot(p.X, p.Y, p.S * 4, Glow(Spark, a * .5));
            Dot(p.X, p.Y, p.S, B(Cream, a));
        }
    }
}
