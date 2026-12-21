using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 一套主題 = 20 個顏色,順序固定(見 K):
/// 0~9 介面底色 / 10~12 星雲 / 13~14 星點與連線 / 15~19 主色流光的五個寶石色。
/// 顏色都用 #RRGGBB 或 #AARRGGBB。
/// </summary>
public sealed record ThemeDef(string Id, string Zh, string En, string DescZh, string DescEn, string Intro, string[] Hex)
{
    private Color[]? _cols;
    public Color[] Cols => _cols ??= Hex.Select(h => (Color)ColorConverter.ConvertFromString(h)).ToArray();
}

/// <summary>主題顏色在陣列中的位置。</summary>
internal static class K
{
    public const int Bg = 0, Side = 1, Card = 2, Card2 = 3, InputBg = 4, TextMain = 5, TextDim = 6, Cream = 7,
        CardTop = 8, CardBot = 9, Neb0 = 10, Neb1 = 11, Neb2 = 12, Star = 13, Spark = 14, Stop0 = 15, Count = 20;
}

public static class Themes
{
    // 順序:Bg Side Card Card2 InputBg TextMain TextDim Cream CardTop CardBot Neb0 Neb1 Neb2 Star Spark Stop×5
    public static readonly ThemeDef[] All = new ThemeDef[]
    {
        // 經典金:就是原本的樣子
        new("gold", "經典金", "Classic Gold", "原本的黑金宇宙,沉穩耐看。", "The original black-and-gold cosmos.", "classic", new[]
        {
            "#050505", "#0E0E10", "#27272B", "#39393F", "#141416", "#F5F5F7", "#C6C1B8", "#F8E7D2", "#E634343A", "#D91F1F22",
            "#244654AA", "#1CAA783C", "#1A603C96", "#F4ECD6", "#C9AA71",
            "#94763F", "#A8875A", "#8A7456", "#9E7C4A", "#877048",
        }),
        new("xmas", "聖誕節", "Christmas", "聖誕紅配松樹綠,飄雪、彩燈和雪人。", "Holly red and pine green with snow, lights and a snowman.", "xmas", new[]
        {
            "#160306", "#22060A", "#4A0E16", "#14472C", "#2A080D", "#FFF8EF", "#E8C9C4", "#FFE3A3", "#E65C121C", "#D9300A10",
            "#50D7263D", "#381F8A4C", "#24F4C542", "#FFFFFF", "#F4C542",
            "#C8182F", "#A8102A", "#1F7A45", "#B8860B", "#D7263D",
        }),
        new("cyber", "賽博龐克", "Cyberpunk", "霓虹粉與電光藍,夜之城的味道。", "Neon pink and electric cyan.", "glitch", new[]
        {
            "#07040D", "#0D0716", "#231433", "#35204D", "#130A1F", "#F7EFFF", "#C5B3D9", "#FFD6F2", "#E6321B49", "#D91E1030",
            "#30FF2E97", "#2800E5FF", "#26A020FF", "#FFE3FF", "#FF2E97",
            "#B8217A", "#7A2BD6", "#0E8FB5", "#A81E86", "#5A2FC2",
        }),
        new("ocean", "深海", "Deep Ocean", "冰藍與海綠,像潛進很深的地方。", "Ice blue and sea green, far below the surface.", "warp", new[]
        {
            "#02070C", "#061019", "#12232F", "#1D3646", "#0A1620", "#EAF6FF", "#A9C3D4", "#CFEFFF", "#E61B3545", "#D90F2230",
            "#2A2E8FCF", "#2018B5A8", "#1C2C5FC0", "#D8F3FF", "#5FD0F0",
            "#1F6F9E", "#17857F", "#2A5F9E", "#1B7C9A", "#246C8F",
        }),
        new("sakura", "櫻花", "Sakura", "柔和的粉紅,夜裡的櫻花雨。", "Soft pinks, like cherry blossoms at night.", "classic", new[]
        {
            "#0C0609", "#140A0F", "#2E1A23", "#442A36", "#1A0D13", "#FFF1F5", "#D9B8C4", "#FFDDE6", "#E63E2230", "#D9261521",
            "#2AD65B8A", "#20FFA8C0", "#1CB05A9E", "#FFE6EE", "#FF9EB8",
            "#B04A6B", "#C2587A", "#A5506B", "#B8607F", "#9E4663",
        }),
        new("terminal", "復古終端機", "Retro Terminal", "綠色螢光,像老電腦的黑底螢幕。", "Phosphor green on a black screen.", "rain", new[]
        {
            "#010502", "#040A05", "#0E1D12", "#17301D", "#07110A", "#D6FFE0", "#8FC9A0", "#B6FFD9", "#E6112417", "#D90A150D",
            "#1E19A85A", "#1210C060", "#1006703A", "#B6FFD9", "#3DDC97",
            "#1F8F55", "#2AA362", "#1A7F4A", "#23995A", "#187A45",
        }),
        new("lava", "熔岩", "Lava", "炭黑底配上熔岩橘紅,很有力量。", "Charcoal black with molten orange.", "converge", new[]
        {
            "#0A0402", "#120805", "#2C1812", "#43261C", "#190D09", "#FFF2EA", "#D6B8A8", "#FFD9BD", "#E63B2018", "#D9241210",
            "#2AD0481C", "#22FF8A3D", "#18A02818", "#FFE2C8", "#FF8A3D",
            "#B5400F", "#C45A14", "#A8380E", "#BD4D12", "#9E3A12",
        }),
        new("aurora", "極光", "Aurora", "青綠流到藍紫,像極圈的夜空。", "Teal drifting into blue, like a polar sky.", "warp", new[]
        {
            "#030807", "#07100E", "#14262A", "#1F3A3F", "#0B1819", "#EBFFF8", "#A8CFC4", "#C9FFE8", "#E61A3438", "#D90F2024",
            "#2A22C48A", "#2A3A7BD9", "#1E8A4CD0", "#DFFFF4", "#5CF2C0",
            "#1D9A74", "#2477B5", "#2A8F8F", "#2F6FBF", "#1F8F62",
        }),
        new("twilight", "暮光紫", "Twilight", "深紫夜空,安靜又有點神祕。", "A deep violet sky, calm and mysterious.", "classic", new[]
        {
            "#060410", "#0B0818", "#231D3D", "#352C57", "#110C22", "#F3F0FF", "#BDB6DD", "#E2D9FF", "#E62A2250", "#D91A1436",
            "#2A5B4BD6", "#20B05AD0", "#1C3A56B8", "#E6E0FF", "#9D8CFF",
            "#6B4FC2", "#8A52C9", "#5A5FC9", "#7A4DB8", "#6558BF",
        }),

        // ───── 新增主題 ─────
        new("sunset", "夕陽", "Sunset", "橘紅沉入紫夜,一天最後的光。", "Orange fading into violet, the last light of day.", "converge", new[]
        {
            "#0A0509", "#12080D", "#2B1620", "#43232F", "#190C12", "#FFF1EA", "#D8B9B4", "#FFD6C2", "#E63A1D2B", "#D9241019",
            "#2AFF6A3D", "#26D6407A", "#1E6A3CC0", "#FFE2D0", "#FF7A59",
            "#B8431F", "#C23A5A", "#8E3A9E", "#D1602A", "#A8325F",
        }),
        new("midnight", "午夜藍", "Midnight Blue", "深藍到近乎黑,安靜、專注。", "Deep navy, nearly black. Quiet and focused.", "warp", new[]
        {
            "#02040A", "#060A14", "#101A2E", "#1A2A47", "#080F1D", "#EDF3FF", "#A6B4D0", "#CFDCFF", "#E6172540", "#D90C1528",
            "#2A2F5FD0", "#1E3A7BE0", "#1C4B3FB5", "#DCE6FF", "#6E9BFF",
            "#2A4FA8", "#3566C9", "#243E8A", "#2F5BB8", "#38489E",
        }),
        new("rosegold", "玫瑰金", "Rose Gold", "粉金色的柔光,優雅又溫暖。", "A soft pink-gold glow, elegant and warm.", "classic", new[]
        {
            "#0B0706", "#130C0B", "#2D1D1B", "#44302C", "#1A1110", "#FFF3EE", "#D9BFB6", "#F7D9CC", "#E63B2724", "#D9261815",
            "#2AE0A08A", "#22D98A9E", "#1CB07A5A", "#FBE3D8", "#EBA78F",
            "#B5705E", "#C47F78", "#A8695A", "#BD7A6B", "#9E6256",
        }),
        new("mono", "黑白極簡", "Monochrome", "純粹的黑白灰,沒有多餘的顏色。", "Pure black, white and gray. Nothing extra.", "glitch", new[]
        {
            "#050505", "#0C0C0C", "#232323", "#363636", "#121212", "#F4F4F4", "#B0B0B0", "#E8E8E8", "#E6303030", "#D91C1C1C",
            "#1EFFFFFF", "#14BBBBBB", "#10888888", "#F0F0F0", "#D8D8D8",
            "#6E6E6E", "#808080", "#5C5C5C", "#757575", "#696969",
        }),
        new("forest", "森林", "Forest", "深綠與青苔,像雨後的樹林。", "Deep green and moss, like woods after rain.", "warp", new[]
        {
            "#030804", "#07110A", "#13251A", "#1E3827", "#0A1810", "#EEF8EE", "#A9C4AE", "#D3EBC8", "#E61B3524", "#D90F2016",
            "#2A3F9A4A", "#2092B84A", "#1C1F7A5A", "#E4F5D8", "#8FD06A",
            "#2E7D3C", "#4C8A2E", "#1F6E50", "#3A7A38", "#5A7F2A",
        }),
        new("wine", "紅酒", "Burgundy", "濃郁的酒紅,深沉而有質感。", "Rich burgundy, deep and textured.", "classic", new[]
        {
            "#0A0305", "#12060A", "#2C121B", "#43202B", "#190A10", "#FFEFF2", "#D4B3BC", "#F5CAD3", "#E63A1522", "#D9250C16",
            "#2AB01E3C", "#20D0486A", "#1C7A1E50", "#FBDCE3", "#E8587A",
            "#9E1F3F", "#B02A4E", "#8A1B3B", "#A62447", "#7E1A38",
        }),
        new("mint", "薄荷", "Mint", "清爽的薄荷綠與冰藍,乾淨好心情。", "Fresh mint and ice blue, clean and bright.", "rain", new[]
        {
            "#020808", "#061110", "#0F2624", "#193A37", "#091817", "#EBFFFB", "#A4CFC8", "#C5FFF0", "#E6163432", "#D90C201F",
            "#2A3DE0C0", "#2060D0F0", "#1C2FA89A", "#DDFFF6", "#6EF0CF",
            "#168F7C", "#1F9A94", "#12806E", "#1B8C88", "#2A8A7A",
        }),
        new("mocha", "摩卡", "Mocha", "咖啡與奶泡的暖棕色,像深夜的咖啡館。", "Coffee and cream browns, like a late-night café.", "classic", new[]
        {
            "#0A0705", "#120D09", "#2A1E16", "#41302A", "#18100B", "#FBF1E6", "#CDB8A4", "#EDD5BA", "#E6372A20", "#D9231913",
            "#2AB07A44", "#20D9A066", "#1C7A4A2A", "#F3E2CC", "#D9A066",
            "#8F5A32", "#A06A3E", "#7E5030", "#966238", "#73482C",
        }),
    }.Where(t => t.Id != "xmas" || Season.Active).ToArray();   // 過季就下架

    // ───── 分類與標籤 ─────
    /// <summary>展示櫃上方的分類(順序就是顯示順序)。「全部」與「新品」由介面另外處理。</summary>
    public static readonly string[] Categories = { "暖色", "冷色", "霓虹", "自然", "極簡" };

    private static readonly Dictionary<string, string[]> TagMap = new()
    {
        ["gold"] = new[] { "暖色", "極簡" },
        ["xmas"] = new[] { "暖色" },
        ["cyber"] = new[] { "霓虹" },
        ["ocean"] = new[] { "冷色", "自然" },
        ["sakura"] = new[] { "暖色", "自然" },
        ["terminal"] = new[] { "霓虹" },
        ["lava"] = new[] { "暖色" },
        ["aurora"] = new[] { "冷色", "自然" },
        ["twilight"] = new[] { "冷色", "霓虹" },
        ["sunset"] = new[] { "暖色" },
        ["midnight"] = new[] { "冷色", "極簡" },
        ["rosegold"] = new[] { "暖色" },
        ["mono"] = new[] { "極簡" },
        ["forest"] = new[] { "自然" },
        ["wine"] = new[] { "暖色" },
        ["mint"] = new[] { "冷色", "自然" },
        ["mocha"] = new[] { "暖色" },
    };

    /// <summary>標上「新品」的主題。以後再加新主題,把 id 放進來就會自動顯示。</summary>
    private static readonly HashSet<string> Fresh = new() { "xmas", "sunset", "midnight", "rosegold", "mono", "forest", "wine", "mint", "mocha" };

    public static string[] TagsOf(string id) => TagMap.TryGetValue(id, out var t) ? t : Array.Empty<string>();
    public static bool IsNew(string id) => Fresh.Contains(id);

    public static ThemeDef Get(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];
    public static ThemeDef Current => Get(UiSettings.Current.Theme);

    /// <summary>換完主題後觸發(畫面上用程式碼畫的東西可以在這裡重畫)。</summary>
    public static event Action? Changed;

    private static DispatcherTimer? _anim;

    /// <summary>切換到下一套主題(指令面板用)。</summary>
    public static ThemeDef Next()
    {
        int i = Array.FindIndex(All, t => t.Id == UiSettings.Current.Theme);
        var next = All[(i + 1) % All.Length];
        Apply(next.Id);
        return next;
    }

    /// <summary>套用主題並存檔。animate = true 時所有顏色在 0.6 秒內平順過渡。</summary>
    public static void Apply(string id, bool animate = true)
    {
        var t = Get(id);
        UiSettings.Current.Theme = t.Id;
        UiSettings.Save();

        var target = t.Cols;
        var from = (Color[])Th.Now.Values.Clone();
        _anim?.Stop();

        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            Th.Now.Set((Color[])target.Clone());
            Changed?.Invoke();
            return;
        }

        var sw = Stopwatch.StartNew();
        const double Ms = 600;
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            double k = Math.Min(1, sw.Elapsed.TotalMilliseconds / Ms);
            double e = 1 - Math.Pow(1 - k, 3);   // 先快後慢
            var cur = new Color[target.Length];
            for (int i = 0; i < cur.Length; i++) cur[i] = Lerp(from[i], target[i], e);
            Th.Now.Set(cur);
            if (k >= 1) timer.Stop();
        };
        _anim = timer;
        timer.Start();
        Changed?.Invoke();
    }

    private static Color Lerp(Color a, Color b, double t)
    {
        static byte M(byte x, byte y, double t) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromArgb(M(a.A, b.A, t), M(a.R, b.R, t), M(a.G, b.G, t), M(a.B, b.B, t));
    }
}

/// <summary>
/// 目前顯示中的主題顏色。XAML 用 {rb:Th Card} 綁定它,換主題時整個介面一起變。
/// (跟 Flow 一樣用綁定的筆刷,WPF 不會把它凍結,顏色才能在執行中改變。)
/// </summary>
public sealed class Th : INotifyPropertyChanged
{
    public static Th Now { get; } = new();

    private static readonly Dictionary<string, int> Map = new()
    {
        ["Bg"] = K.Bg, ["Side"] = K.Side, ["Card"] = K.Card, ["Card2"] = K.Card2, ["InputBg"] = K.InputBg,
        ["TextMain"] = K.TextMain, ["TextDim"] = K.TextDim, ["Cream"] = K.Cream, ["CardTop"] = K.CardTop, ["CardBot"] = K.CardBot,
    };
    private static readonly Dictionary<string, SolidColorBrush> Cache = new();

    private Color[] _cur;
    public event PropertyChangedEventHandler? PropertyChanged;

    internal Color[] Values => _cur;

    private Th()
    {
        _cur = (Color[])Themes.Current.Cols.Clone();
        Push();
    }

    public Color this[string key]
    {
        get
        {
            if (Map.TryGetValue(key, out int i)) return _cur[i];
            var c = _cur[K.Card];
            return key switch
            {
                "SetCard" => Color.FromArgb(0xB3, c.R, c.G, c.B),   // 設定頁卡片:半透明的卡片色
                "RowLine" => _cur[K.Card2],
                _ => Colors.Magenta,                                 // 打錯 key 一眼就看得出來
            };
        }
    }

    internal void Set(Color[] values)
    {
        _cur = values;
        Push();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    /// <summary>把顏色同步給主色流光與星空。</summary>
    private void Push()
    {
        Flow.SetStops(_cur.Skip(K.Stop0).Take(5).ToArray());
        Starfield.SetPalette(_cur);
    }

    public static Binding Bind(string key) => new($"[{key}]") { Source = Now };

    public static SolidColorBrush Brush(string key)
    {
        if (!Cache.TryGetValue(key, out var b))
        {
            b = new SolidColorBrush();
            BindingOperations.SetBinding(b, SolidColorBrush.ColorProperty, Bind(key));
            Cache[key] = b;
        }
        return b;
    }
}

public sealed class ThExtension : MarkupExtension
{
    private readonly string _key;
    public ThExtension(string key) => _key = key;
    public override object ProvideValue(IServiceProvider sp) =>
        sp.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget { TargetObject: { } o } && o.GetType().Name == "SharedDp" ? this :
        sp.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget { TargetProperty: DependencyProperty p } && p.PropertyType == typeof(Color)
            ? Th.Bind(_key).ProvideValue(sp)
            : Th.Brush(_key);
}
