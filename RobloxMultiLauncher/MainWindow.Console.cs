using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>控制台:大時鐘 + 日期問候、三格儀表(運行中 / 帳號 / 冷卻)、終端機風格的啟動紀錄。畫面一律顯示中文。</summary>
public partial class MainWindow
{
    private const int TermMax = 6;
    private static readonly Regex HasCjk = new(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
    private static readonly Regex EnglishRun = new(@"[A-Za-z][A-Za-z0-9 _\-\.,:;/\\()']{2,}", RegexOptions.Compiled);

    private readonly List<LogEntry> _termEntries = new();

    private void InitConsole()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => UpdateConsole();
        timer.Start();
        UpdateConsole();
        ApplyConsoleLanguage();

        foreach (var e in LogStore.LoadRecent(TermMax - 1).AsEnumerable().Reverse()) AddTermLine(e, false);
        AddTermLine(new LogEntry { Level = "ok", Account = "console", Message = "控制台已上線" }, false);
        LogStore.Appended += e => Dispatcher.BeginInvoke(new Action(() => AddTermLine(e, true)));

        // 切換語言時:日期、問候語、快捷鍵、終端機都依新語言重新產生
        Loc.Changed += () => Dispatcher.BeginInvoke(new Action(() =>
        {
            UpdateConsole();
            ApplyConsoleLanguage();
            RebuildTerm();
        }));
    }

    /// <summary>快捷鍵鍵帽上的字:中文模式用中文,英文模式用鍵盤上的原字。</summary>
    private void ApplyConsoleLanguage()
    {
        bool en = Loc.IsEn;
        KeyCtrlA.Text = KeyCtrlB.Text = KeyCtrlC.Text = en ? "Ctrl" : "控制";
        KeyK.Text = en ? "K" : "Ｋ";
        KeyM.Text = en ? "M" : "Ｍ";
        KeyPages.Text = en ? "1–5" : "1～5";
        KeyRightClick.Text = en ? "Right-click" : "右鍵";
    }

    private void UpdateConsole()
    {
        var now = DateTime.Now;
        ConsoleClock.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        if (Loc.IsEn)
        {
            ConsoleDate.Text = now.ToString("ddd, MMM d", CultureInfo.InvariantCulture);
            ConsoleGreet.Text = now.Hour switch
            {
                < 5 => "Up late? Remember to rest",
                < 11 => "Good morning, ready to launch",
                < 13 => "Good noon, enjoy your meal",
                < 18 => "Good afternoon, how many today?",
                _ => "Good evening, how many tonight?",
            };
        }
        else
        {
            char weekday = "日一二三四五六"[(int)now.DayOfWeek];
            ConsoleDate.Text = $"{now.Month}月{now.Day}日  星期{weekday}";
            ConsoleGreet.Text = now.Hour switch
            {
                < 5 => "夜深了，記得休息一下",
                < 11 => "早安，今天也穩穩多開",
                < 13 => "午安，吃飽再繼續",
                < 18 => "午後愉快，準備開幾個？",
                _ => "晚上好，想開幾個？",
            };
        }

        int running = int.TryParse(ClientCount.Text, out var n) ? n : 0;
        ConsoleRun.Text = running.ToString("00");
        ConsoleAcc.Text = _accounts.Count.ToString("00");
        ConsoleCd.Text = _cooldownLeft.ToString("00");
        ConsoleCd.Foreground = (Brush)FindResource(_cooldownLeft > 0 ? "Warn" : "TextDim");
    }

    /// <summary>(中文模式)終端機只顯示中文:英文術語換成中文,整句或片段是英文的(例如系統例外訊息)改成中文提示,原文放在滑鼠提示裡。</summary>
    private static string ZhText(LogEntry e)
    {
        string m = e.Message.Replace("Roblox", "遊戲").Replace("Cookie", "登入憑證").Replace("PID ", "程序編號 ");
        if (!HasCjk.IsMatch(m))
            return (e.Level switch { "err" => "發生錯誤", "warn" => "出現警告", "ok" => "操作完成", _ => "系統訊息" }) + "（原文見提示）";
        return EnglishRun.Replace(m, "（原文見提示）");
    }

    /// <summary>終端機一行要顯示的文字:中文模式把英文換成中文,英文模式交給翻譯表。</summary>
    private static string TermText(LogEntry e) => Loc.IsEn ? Loc.T(e.Message) : ZhText(e);

    private static string TermWho(LogEntry e) =>
        Loc.IsEn && (e.Account is "系統" or "快速開啟") ? Loc.T(e.Account) : e.Account;

    private void AddTermLine(LogEntry e, bool animate)
    {
        _termEntries.Add(e);
        while (_termEntries.Count > TermMax) _termEntries.RemoveAt(0);

        var row = BuildTermRow(e);
        TermFeed.Children.Add(row);
        while (TermFeed.Children.Count > TermMax) TermFeed.Children.RemoveAt(0);
        if (!animate || !SystemParameters.ClientAreaAnimation) return;
        row.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
        ((TranslateTransform)row.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-14, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>語言切換後,用同一批紀錄重新畫終端機。</summary>
    private void RebuildTerm()
    {
        TermFeed.Children.Clear();
        foreach (var e in _termEntries) TermFeed.Children.Add(BuildTermRow(e));
    }

    private Grid BuildTermRow(LogEntry e)
    {
        string levelKey = e.Level switch { "ok" => "Good", "warn" => "Warn", "err" => "Danger", _ => "TextDim" };
        var levelBrush = (Brush)FindResource(levelKey);
        var dim = (Brush)FindResource("TextDim");

        var row = new Grid { Margin = new Thickness(0, 3, 0, 3), RenderTransform = new TranslateTransform() };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 6, Height = 6, Fill = levelBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
        };
        if (levelBrush is SolidColorBrush sb && e.Level != "info")
            dot.Effect = new DropShadowEffect { Color = sb.Color, BlurRadius = 7, ShadowDepth = 0, Opacity = 0.85 };

        var time = new TextBlock
        {
            Text = e.Time, FontFamily = new FontFamily("Consolas"), FontSize = 11, Foreground = dim,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0),
        };

        var msg = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft JhengHei UI, Segoe UI"), FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        if (e.Account.Length > 0 && e.Account != "console")
        {
            msg.Inlines.Add(new System.Windows.Documents.Run(TermWho(e)) { Foreground = (Brush)FindResource("TextMain"), FontWeight = FontWeights.SemiBold });
            msg.Inlines.Add(new System.Windows.Documents.Run("  ›  ") { Foreground = dim });
        }
        msg.Inlines.Add(new System.Windows.Documents.Run(TermText(e)) { Foreground = levelBrush });

        Grid.SetColumn(time, 1);
        Grid.SetColumn(msg, 2);
        row.Children.Add(dot);
        row.Children.Add(time);
        row.Children.Add(msg);
        row.ToolTip = $"{e.Time}  {e.Account}  {e.Message}";
        return row;
    }
}
