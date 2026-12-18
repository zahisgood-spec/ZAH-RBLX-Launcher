using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RobloxMultiLauncher.Services;

/// <summary>啟動演出:進行中邊框流光 + 星空躍遷,成功 / 失敗時的衝擊波與大字卡。不擋滑鼠。</summary>
public sealed class Cinema : FrameworkElement
{
    private static Cinema? _it;
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private bool _busy, _ok, _result, _hooked;
    private string _title = "";

    private Cinema() => IsHitTestVisible = false;

    public static void Attach(Grid root)
    {
        _it = new Cinema();
        Grid.SetRowSpan(_it, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(_it, Math.Max(1, root.ColumnDefinitions.Count));
        Panel.SetZIndex(_it, 900);
        root.Children.Add(_it);
        // 結果出來時視窗常被 Roblox 蓋住:等你切回來再播
        Window.GetWindow(root)!.Activated += (_, _) => { if (_it._result && !_it._clock.IsRunning) { _it._clock.Restart(); _it.Hook(true); } };
    }

    public static void Start(string title)
    {
        if (_it == null || !SystemParameters.ClientAreaAnimation) return;
        Starfield.Warp = 1;
        _it._title = title;
        if (!_it._busy) _it._clock.Restart();
        _it._busy = true; _it._result = false;
        _it.Hook(true);
    }

    /// <param name="ok">null = 使用者取消,直接收掉</param>
    public static void Finish(bool? ok)
    {
        if (_it is not { _busy: true }) return;
        Starfield.Warp = 0;
        _it._busy = false;
        _it._result = ok != null;
        _it._ok = ok == true;
        _it._clock.Reset();
        if (ok != null && Window.GetWindow(_it)?.IsActive == true) _it._clock.Start();
        if (!_it._clock.IsRunning) { _it.Hook(false); _it.InvalidateVisual(); }
    }

    private void Hook(bool on)
    {
        if (on == _hooked) { if (on) return; }
        else if (on) CompositionTarget.Rendering += Frame;
        else CompositionTarget.Rendering -= Frame;
        _hooked = on;
    }

    private void Frame(object? s, EventArgs e)
    {
        if (_result && _clock.Elapsed.TotalSeconds > 1.6) { _result = false; _clock.Reset(); Hook(false); }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        // 切回視窗時重新掛上畫面更新
        if (_result && _clock.IsRunning && !_hooked) Hook(true);
        double w = ActualWidth, h = ActualHeight, t = _clock.Elapsed.TotalSeconds;
        if (w < 10 || h < 10) return;
        if (_busy) Comets(dc, w, h, t);
        else if (_result && _clock.IsRunning) Result(dc, w, h, t / 1.6);
    }

    private static void Comets(DrawingContext dc, double w, double h, double t)
    {
        double len = 2 * (w + h);
        Point At(double d)
        {
            d = (d % len + len) % len;
            if (d < w) return new(d, 1.5);
            if ((d -= w) < h) return new(w - 1.5, d);
            if ((d -= h) < w) return new(w - d, h - 1.5);
            return new(1.5, h - (d - w));
        }
        foreach (var (offset, c) in new[] { (0.0, Color.FromRgb(214, 178, 110)), (0.5, Color.FromRgb(246, 236, 214)) })
            for (int i = 0; i < 40; i++)   // 尾巴越後面越淡越細
            {
                double head = t * 620 + offset * len - i * 7, k = 1 - i / 40.0;
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(255 * k * Math.Min(1, t * 3)), c.R, c.G, c.B)), 1 + 3 * k)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, At(head - 7), At(head));
            }
    }

    private void Result(DrawingContext dc, double w, double h, double p)
    {
        p = Math.Clamp(p, 0, 1);
        var c = _ok ? Color.FromRgb(70, 235, 160) : Color.FromRgb(255, 80, 110);
        SolidColorBrush Ink(Color col, double a) => new(Color.FromArgb((byte)(255 * Math.Clamp(a, 0, 1)), col.R, col.G, col.B));
        var mid = new Point(w / 2, h / 2);
        double Out(double x) => 1 - Math.Pow(1 - Math.Clamp(x, 0, 1), 4);
        double fade = Math.Clamp((1 - p) / 0.3, 0, 1);

        dc.DrawRectangle(Ink(Color.FromRgb(8, 8, 10), 0.55 * fade * Out(p * 6)), null, new Rect(0, 0, w, h));
        for (int i = 0; i < 3; i++)   // 三道錯開的衝擊波
        {
            double q = Out(p * 1.6 - i * 0.12);
            if (q > 0) dc.DrawEllipse(null, new Pen(Ink(c, (1 - q) * 0.9), 10 * (1 - q) + 1), mid, q * w * 0.7, q * w * 0.7);
        }

        double back = Math.Clamp(p * 4, 0, 1) - 1;
        double pop = 1 + 2.7 * back * back * back + 1.7 * back * back;   // ease-out-back
        dc.PushOpacity(fade);
        dc.PushTransform(new ScaleTransform(pop, pop, mid.X, mid.Y));
        Text(dc, Loc.T(_ok ? "啟動成功" : "啟動失敗"), 46, Ink(Colors.White, 1), mid.X, mid.Y - 52);   // 直接畫在畫布上,語言掃描碰不到,要自己翻
        Text(dc, _title, 18, Ink(c, 1), mid.X, mid.Y + 14);
        dc.Pop();
        dc.Pop();
    }

    private void Text(DrawingContext dc, string s, double size, Brush brush, double cx, double y)
    {
        var f = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Microsoft JhengHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(f, new Point(cx - f.Width / 2, y));
    }
}
