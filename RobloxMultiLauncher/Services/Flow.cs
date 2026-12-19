using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>流動主色。key = 色系(a 主色 / b 副色 / d 深底 / t 淡色)+ 兩位透明度。</summary>
public sealed class Flow : INotifyPropertyChanged
{
    // 都選偏深的寶石色,上面的白字才看得清楚
    private static Color[] Stops = new[] { "#94763F", "#A8875A", "#8A7456", "#9E7C4A", "#877048" }
        .Select(h => (Color)ColorConverter.ConvertFromString(h)).ToArray();
    private const double Seconds = 45;   // 繞一圈的秒數,調小 = 流得更快

    public static Flow Now { get; } = new();
    private static readonly Dictionary<string, SolidColorBrush> Brushes = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    public event PropertyChangedEventHandler? PropertyChanged;

    private Flow()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            // 切去玩遊戲時不重畫,省效能
            if (Application.Current?.Windows.Cast<Window>().Any(w => w.IsActive) == true)
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        };
        timer.Start();
    }

    public Color this[string key]
    {
        get
        {
            double p = (_clock.Elapsed.TotalSeconds / Seconds + (key[0] == 'b' ? 0.1 : 0)) * Stops.Length;
            int i = (int)p % Stops.Length;
            Color x = Stops[i], y = Stops[(i + 1) % Stops.Length];
            double f = p - Math.Floor(p);
            byte Mix(byte m, byte n)
            {
                double v = m + (n - m) * f;
                if (key[0] == 'd') v *= 0.13;
                if (key[0] == 't') v = 255 - (255 - v) * 0.22;
                return (byte)v;
            }
            return Color.FromArgb(Convert.ToByte(key.Substring(1), 16), Mix(x.R, y.R), Mix(x.G, y.G), Mix(x.B, y.B));
        }
    }

    /// <summary>換主題時替換五個寶石色,並立刻通知所有綁定重畫(視窗不在前景時計時器不會跳)。</summary>
    public static void SetStops(Color[] stops)
    {
        if (stops.Length < 2) return;
        Stops = stops;
        Now.PropertyChanged?.Invoke(Now, new PropertyChangedEventArgs("Item[]"));
    }

    public static Binding Bind(string key) => new($"[{key}]") { Source = Now };

    /// <summary>共用筆刷。因為帶繫結,WPF 不會把它凍結,顏色才能一直變。</summary>
    public static SolidColorBrush Brush(string key)
    {
        if (!Brushes.TryGetValue(key, out var b))
        {
            b = new SolidColorBrush();
            BindingOperations.SetBinding(b, SolidColorBrush.ColorProperty, Bind(key));
            Brushes[key] = b;
        }
        return b;
    }
}

public sealed class FlowExtension : MarkupExtension
{
    private readonly string _key;
    public FlowExtension(string key) => _key = key;
    public override object ProvideValue(IServiceProvider sp) =>
        sp.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget { TargetObject: { } o } && o.GetType().Name == "SharedDp" ? this :
        sp.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget { TargetProperty: DependencyProperty p } && p.PropertyType == typeof(Color)
            ? Flow.Bind(_key).ProvideValue(sp)
            : Flow.Brush(_key);
}
