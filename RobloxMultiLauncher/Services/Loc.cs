using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 介面語言(繁體中文 / English)。
/// 程式裡的文字都以中文寫成;切到 English 時,這裡會把畫面上的中文字串即時翻成英文,
/// 切回中文時再還原。翻譯表在 LocData.cs。沒有翻譯的文字(例如品牌名、使用者輸入)保持原樣。
/// </summary>
public static class Loc
{
    private static readonly Regex Cjk = new(@"[\u4e00-\u9fff]", RegexOptions.Compiled);

    public static bool IsEn => string.Equals(UiSettings.Current.Language, "en", StringComparison.OrdinalIgnoreCase);

    /// <summary>語言改變後觸發(主視窗用來重畫需要重新產生的文字)。</summary>
    public static event Action? Changed;

    // ───────────────────────── 翻譯 ─────────────────────────
    private static Dictionary<string, string>? _exact;
    private static List<(Regex Re, string En, int Weight)>? _patterns;
    private static List<(string Zh, string En)>? _frags;
    private static readonly Dictionary<string, string> Cache = new();

    private static void Build()
    {
        if (_exact != null) return;
        var exact = new Dictionary<string, string>();
        var pats = new List<(Regex, string, int)>();
        var frags = new List<(string, string)>();
        foreach (var (zh, en) in LocData.Pairs)
        {
            if (Regex.IsMatch(zh, @"\{\d+\}"))
            {
                var esc = Regex.Escape(zh);
                esc = Regex.Replace(esc, @"\\\{(\d+)\}", m => $"(?<g{m.Groups[1].Value}>.+?)");
                try
                {
                    int weight = Regex.Replace(zh, @"\{\d+\}", "").Length;
                    pats.Add((new Regex("^" + esc + "$", RegexOptions.Singleline | RegexOptions.Compiled), en, weight));
                }
                catch { }
            }
            else
            {
                exact[zh] = en;
                if (Cjk.Matches(zh).Count >= 2) frags.Add((zh, en));
            }
        }
        pats.Sort((a, b) => b.Item3.CompareTo(a.Item3));
        frags.Sort((a, b) => b.Item1.Length.CompareTo(a.Item1.Length));
        _patterns = pats; _frags = frags; _exact = exact;
    }

    /// <summary>把一段文字翻成目前語言;中文模式或沒有中文字時原樣回傳。</summary>
    public static string T(string s)
    {
        if (!IsEn || string.IsNullOrEmpty(s) || !Cjk.IsMatch(s)) return s;
        return Translate(s);
    }

    private static string Translate(string s)
    {
        Build();
        if (Cache.TryGetValue(s, out var hit)) return hit;
        string r = TranslateCore(s);
        if (Cache.Count > 4000) Cache.Clear();
        Cache[s] = r;
        return r;
    }

    private static string TranslateCore(string s)
    {
        if (_exact!.TryGetValue(s, out var e)) return e;

        // 前後空白不影響翻譯
        string t = s.Trim();
        if (t.Length != s.Length && t.Length > 0)
        {
            int lead = s.Length - s.TrimStart().Length;
            int trail = s.Length - s.TrimEnd().Length;
            return s[..lead] + TranslateCore(t) + s[^trail..];
        }

        // 多行文字:逐行翻譯
        if (s.Contains('\n'))
        {
            var lines = s.Split('\n');
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(Cjk.IsMatch(lines[i]) ? TranslateCore(lines[i]) : lines[i]);
            }
            return sb.ToString();
        }

        // 含變數的句型,例如「已排列 {0} 個視窗」
        foreach (var (re, en, _) in _patterns!)
        {
            var m = re.Match(s);
            if (!m.Success) continue;
            string r = en;
            foreach (Group g in m.Groups)
            {
                if (!g.Success || !g.Name.StartsWith('g')) continue;
                r = r.Replace("{" + g.Name[1..] + "}", T(g.Value));
            }
            return r;
        }

        // 最後手段:把句子裡認得的片語換掉(由長到短)
        string res = s;
        foreach (var (zh, en2) in _frags!)
            if (res.Contains(zh)) res = res.Replace(zh, en2);
        return res;
    }

    // ───────────────────────── 掃描畫面 ─────────────────────────
    private sealed class Entry
    {
        public WeakReference<DependencyObject> Target = null!;
        public DependencyProperty Prop = null!;
        public string Orig = "", Tr = "";
    }

    private static ConditionalWeakTable<DependencyObject, Entry> _tbl = new();
    private static readonly List<Entry> All = new();
    private static DispatcherTimer? _timer;

    /// <summary>啟動時呼叫一次。</summary>
    public static void Start()
    {
        if (_timer == null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => SweepAll();
        }
        if (IsEn) _timer.Start();
    }

    public static void SetLanguage(string lang)
    {
        UiSettings.Current.Language = lang == "en" ? "en" : "zh";
        UiSettings.Save();
        Cache.Clear();
        if (IsEn) { _timer?.Start(); SweepAll(); }
        else { _timer?.Stop(); RestoreAll(); }
        Changed?.Invoke();
    }

    private static int _sweepTick;

    public static void SweepAll()
    {
        if (!IsEn || Application.Current == null) return;
        foreach (Window w in Application.Current.Windows) Sweep(w);
        // 已經關掉的視窗 / 被回收的控制項,定期從記錄裡清掉,避免英文模式下越用越肥
        if (++_sweepTick % 40 == 0) All.RemoveAll(e => !e.Target.TryGetTarget(out _));
    }

    /// <summary>翻譯某個元素底下所有看得到的文字(英文模式才有作用)。</summary>
    public static void Sweep(DependencyObject root)
    {
        if (!IsEn) return;
        try { Walk(root); } catch { /* 翻譯失敗不影響主程式 */ }
    }

    private static void Walk(DependencyObject d)
    {
        switch (d)
        {
            case TextBlock tb:
                {
                    string txt = tb.Text;
                    if (!string.IsNullOrEmpty(txt) && Cjk.IsMatch(txt))
                    {
                        var vs = DependencyPropertyHelper.GetValueSource(tb, TextBlock.TextProperty);
                        if (vs.BaseValueSource == BaseValueSource.Default && !vs.IsExpression)
                            WalkInlines(tb.Inlines);                       // 由 <Run> 組成的文字
                        else
                            Fix(tb, TextBlock.TextProperty, txt);          // 一般 Text(含繫結,用 SetCurrentValue 不會弄壞繫結)
                    }
                    break;
                }
            case ContentControl { Content: string cs } cc:
                Fix(cc, ContentControl.ContentProperty, cs);
                break;
            case Window w:
                Fix(w, Window.TitleProperty, w.Title);
                break;
        }
        if (d is FrameworkElement { ToolTip: string tip } fe)
            Fix(fe, FrameworkElement.ToolTipProperty, tip);

        if (d is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i));
        }
    }

    private static void WalkInlines(InlineCollection inlines)
    {
        foreach (var il in inlines)
        {
            if (il is Run r) { if (Cjk.IsMatch(r.Text)) Fix(r, Run.TextProperty, r.Text); }
            else if (il is Span sp) WalkInlines(sp.Inlines);
        }
    }

    private static void Fix(DependencyObject o, DependencyProperty p, string cur)
    {
        _tbl.TryGetValue(o, out var e);
        if (e != null && cur == e.Tr) return;      // 已經是翻好的
        if (e != null) { _tbl.Remove(o); All.Remove(e); }
        if (string.IsNullOrEmpty(cur) || !Cjk.IsMatch(cur)) return;
        string tr = Translate(cur);
        if (tr == cur) return;
        var ne = new Entry { Target = new WeakReference<DependencyObject>(o), Prop = p, Orig = cur, Tr = tr };
        _tbl.Add(o, ne); All.Add(ne);
        o.SetCurrentValue(p, tr);
    }

    private static void RestoreAll()
    {
        foreach (var e in All.ToArray())
        {
            if (!e.Target.TryGetTarget(out var o)) continue;
            try
            {
                if (o.GetValue(e.Prop) as string == e.Tr) o.SetCurrentValue(e.Prop, e.Orig);
            }
            catch { }
        }
        All.Clear();
        _tbl = new ConditionalWeakTable<DependencyObject, Entry>();
    }
}
