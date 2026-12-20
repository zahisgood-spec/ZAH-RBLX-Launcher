using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>
/// 使用統計視窗:遊玩時數、客戶端次數、掉線與重連、各帳號與各遊戲的排行,以及最近 14 天的每日時數。
/// 資料來自 <see cref="StatsStore"/>(只存在這台電腦),加上目前還在運行的客戶端(算到現在為止)。
/// </summary>
public sealed class StatsWindow : Window
{
    private static string L(string zh, string en) => PresetUi.L(zh, en);

    private readonly IReadOnlyList<SessionRecord> _live;
    private readonly StackPanel _content = new();
    private readonly List<(int Days, PresetUi.Chip Chip)> _rangeChips = new();
    private int _days = 7;   // 1 = 今天 · 7 · 30 · 0 = 全部

    public static void Open(Window? owner, IReadOnlyList<SessionRecord> live) => new StatsWindow(owner, live).ShowDialog();

    private StatsWindow(Window? owner, IReadOnlyList<SessionRecord> live)
    {
        _live = live;
        Title = L("使用統計", "Usage statistics");
        PresetUi.StyleWindow(this, 660, 740, owner);

        var rangeBar = new WrapPanel { Margin = new Thickness(26, 4, 26, 0) };
        foreach (var (days, zh, en) in new[] { (1, "今天", "Today"), (7, "最近 7 天", "Last 7 days"), (30, "最近 30 天", "Last 30 days"), (0, "全部", "All") })
        {
            int dd = days;
            var chip = new PresetUi.Chip(L(zh, en), false, dd == _days);
            chip.Click += () => { _days = dd; UpdateChips(); Rebuild(); };
            _rangeChips.Add((dd, chip));
            rangeBar.Children.Add(chip);
        }
        _content.Margin = new Thickness(26, 4, 26, 14);
        var host = new StackPanel();
        host.Children.Add(rangeBar);
        host.Children.Add(_content);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = host };

        var clear = new Button
        {
            Style = PresetUi.Sty("BtnSoftDanger"), Padding = new Thickness(20, 11, 20, 11), FontSize = 14, Cursor = Cursors.Hand,
            Content = L("清除統計", "Clear statistics"),
        };
        clear.Click += (_, _) =>
        {
            if (MessageBox.Show(this,
                    L("要清除所有使用統計嗎?\n(目前還在運行的客戶端會繼續計算到結束。)", "Clear all usage statistics?\n(Clients running right now keep counting until they end.)"),
                    L("清除統計", "Clear statistics"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            StatsStore.Clear();
            Rebuild();
        };
        var close = new Button
        {
            Style = PresetUi.Sty("BtnGhost"), Padding = new Thickness(20, 11, 20, 11), FontSize = 14, Cursor = Cursors.Hand,
            Margin = new Thickness(10, 0, 0, 0), Content = L("關閉", "Close"), IsCancel = true,
        };
        close.Click += (_, _) => Close();
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 22) };
        footer.Children.Add(clear);
        footer.Children.Add(close);

        Content = PresetUi.Frame(this, L("使用統計", "Usage statistics"),
            L("遊玩時數、掉線與重連次數。資料只存在這台電腦,最多保留 120 天。", "Play time, drops and reconnects. Stored only on this PC for up to 120 days."),
            scroll, footer);
        Rebuild();
    }

    private void UpdateChips()
    {
        foreach (var (days, chip) in _rangeChips) chip.On = days == _days;
    }

    private static double HoursIn(SessionRecord s, DateTime cutUtc)
    {
        var from = s.StartUtc > cutUtc ? s.StartUtc : cutUtc;
        return Math.Max(0, (s.EndUtc - from).TotalHours);
    }

    private static string FormatHours(double h)
    {
        if (h < 1.0 / 60) return L("0 分鐘", "0 min");
        if (h < 1) { int m = (int)Math.Round(h * 60); return L($"{m} 分鐘", $"{m} min"); }
        return L($"{h:0.0} 小時", $"{h:0.0} h");
    }

    private void Rebuild()
    {
        _content.Children.Clear();
        var (saved, events) = StatsStore.Snapshot();
        var sessions = saved.Concat(_live).ToList();

        DateTime cut = _days switch
        {
            1 => DateTime.Today.ToUniversalTime(),
            0 => DateTime.MinValue,
            _ => DateTime.UtcNow - TimeSpan.FromDays(_days),
        };
        var inRange = sessions.Where(s => s.EndUtc >= cut).ToList();
        var evs = events.Where(e => e.AtUtc >= cut).ToList();

        double totalHours = inRange.Sum(s => HoursIn(s, cut));
        int drops = evs.Count(e => e.Kind == "drop");
        int reconnectOk = evs.Count(e => e.Kind == "reconnect_ok");
        int reconnectFail = evs.Count(e => e.Kind == "reconnect_fail");
        int launchFail = evs.Count(e => e.Kind == "launch_fail");
        int scheduled = evs.Count(e => e.Kind == "scheduled");
        int scheduledBad = evs.Count(e => e.Kind is "scheduled_fail" or "scheduled_missed");

        // ── 總覽 ──
        var cards = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 8, -4, 0) };
        cards.Children.Add(StatCard(FormatHours(totalHours), L("遊玩時數", "Play time")));
        cards.Children.Add(StatCard(inRange.Count.ToString(), L("客戶端次數", "Sessions")));
        cards.Children.Add(StatCard(drops.ToString(), L("掉線次數", "Drops")));
        cards.Children.Add(StatCard(reconnectOk.ToString(), L("重連成功", "Reconnected")));
        _content.Children.Add(cards);
        _content.Children.Add(new TextBlock
        {
            FontSize = 11.5, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 10, 0, 0),
            Foreground = Th.Brush("TextDim"), Opacity = 0.9,
            Text = L($"自動重連放棄 {reconnectFail} 次 · 啟動失敗 {launchFail} 次 · 定時啟動 {scheduled} 次(失敗或錯過 {scheduledBad} 次)",
                     $"Reconnects given up: {reconnectFail} · Launch failures: {launchFail} · Scheduled runs: {scheduled} ({scheduledBad} failed or missed)"),
        });

        // ── 最近 14 天每日時數(不受上面的範圍影響) ──
        _content.Children.Add(SectionTitle(L("最近 14 天每日遊玩時數", "Play time per day, last 14 days")));
        var perDay = new double[14];
        var day0 = DateTime.Today.AddDays(-13);
        foreach (var s in sessions)
        {
            var a = s.StartUtc.ToLocalTime();
            var b = s.EndUtc.ToLocalTime();
            if (b <= day0) continue;
            for (int i = 0; i < 14; i++)
            {
                var ds = day0.AddDays(i);
                var de = ds.AddDays(1);
                var from = a > ds ? a : ds;
                var to = b < de ? b : de;
                if (to > from) perDay[i] += (to - from).TotalHours;
            }
        }
        double max = Math.Max(perDay.Max(), 0.01);
        var chart = new Grid { Height = 132 };
        for (int i = 0; i < 14; i++) chart.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 14; i++)
        {
            var date = day0.AddDays(i);
            var cell = new Grid { Margin = new Thickness(2, 0, 2, 0), Background = Brushes.Transparent, ToolTip = $"{date:MM/dd} · {FormatHours(perDay[i])}" };
            cell.RowDefinitions.Add(new RowDefinition());
            cell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            double h = perDay[i] <= 0 ? 2 : Math.Max(4, 96 * perDay[i] / max);
            cell.Children.Add(new Border
            {
                Height = h, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(4, 4, 0, 0),
                Background = perDay[i] > 0 ? PresetUi.Res("Accent") : PresetUi.Res("Line"),
            });
            var lbl = new TextBlock
            {
                Text = date.Day.ToString(), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0), Foreground = Th.Brush("TextDim"),
            };
            Grid.SetRow(lbl, 1);
            cell.Children.Add(lbl);
            Grid.SetColumn(cell, i);
            chart.Children.Add(cell);
        }
        _content.Children.Add(Card(chart));

        if (inRange.Count == 0 && evs.Count == 0)
        {
            _content.Children.Add(Card(new TextBlock
            {
                Text = L("這段期間還沒有資料。\n用多開器啟動客戶端後,遊玩時數會自動記錄在這裡。", "No data in this period yet.\nPlay time is recorded here automatically once you launch clients."),
                FontSize = 13, LineHeight = 21, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                Foreground = Th.Brush("TextDim"),
            }));
            return;
        }

        // ── 各帳號 ──
        var byAccount = inRange.GroupBy(s => s.Account)
            .Select(g => (Name: g.Key, Hours: g.Sum(s => HoursIn(s, cut)), Count: g.Count(), Drops: evs.Count(e => e.Kind == "drop" && e.Account == g.Key)))
            .OrderByDescending(x => x.Hours).Take(12).ToList();
        _content.Children.Add(SectionTitle(L("各帳號", "By account")));
        var accTable = new StackPanel();
        accTable.Children.Add(Row(L("帳號", "Account"), L("時數", "Time"), L("次數", "Sessions"), L("掉線", "Drops"), true));
        foreach (var x in byAccount)
            accTable.Children.Add(Row(x.Name, FormatHours(x.Hours), x.Count.ToString(), x.Drops.ToString()));
        _content.Children.Add(Card(accTable));

        // ── 各遊戲 ──
        string GameKey(SessionRecord s) =>
            s.Game.Length > 0 ? s.Game : s.PlaceId.Length > 0 ? "Place " + s.PlaceId : L("(只開 Roblox / 未指定)", "(Roblox only / unspecified)");
        var byGame = inRange.GroupBy(GameKey)
            .Select(g => (Name: g.Key, Hours: g.Sum(s => HoursIn(s, cut)), Count: g.Count()))
            .OrderByDescending(x => x.Hours).Take(10).ToList();
        _content.Children.Add(SectionTitle(L("各遊戲", "By game")));
        var gameTable = new StackPanel();
        gameTable.Children.Add(Row(L("遊戲", "Game"), L("時數", "Time"), L("次數", "Sessions"), L("平均", "Average"), true));
        foreach (var x in byGame)
            gameTable.Children.Add(Row(x.Name, FormatHours(x.Hours), x.Count.ToString(), FormatHours(x.Count == 0 ? 0 : x.Hours / x.Count)));
        _content.Children.Add(Card(gameTable));
    }

    private static Border Card(UIElement child) => new()
    {
        CornerRadius = new CornerRadius(16), Background = Th.Brush("Card"), Padding = new Thickness(18, 14, 18, 14),
        Margin = new Thickness(0, 0, 0, 4), Child = child,
    };

    private static TextBlock SectionTitle(string text) => new()
    {
        Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Th.Brush("TextMain"),
        Margin = new Thickness(2, 18, 0, 8),
    };

    private static Border StatCard(string value, string label)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = value, FontSize = 21, FontWeight = FontWeights.Bold, Foreground = Th.Brush("TextMain"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        sp.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Margin = new Thickness(0, 3, 0, 0), Foreground = Th.Brush("TextDim") });
        return new Border
        {
            CornerRadius = new CornerRadius(14), Background = Th.Brush("Card"), Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(4), Child = sp,
        };
    }

    private static Grid Row(string c0, string c1, string c2, string c3, bool head = false)
    {
        var g = new Grid { Margin = new Thickness(0, head ? 0 : 7, 0, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var w in new[] { 92.0, 66.0, 66.0 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
        string[] cells = { c0, c1, c2, c3 };
        for (int i = 0; i < 4; i++)
        {
            var t = new TextBlock
            {
                Text = cells[i], FontSize = head ? 11.5 : 13, TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = i == 0 && !head ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = head || i > 0 ? Th.Brush("TextDim") : Th.Brush("TextMain"),
                HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                ToolTip = i == 0 ? cells[0] : null,
            };
            Grid.SetColumn(t, i);
            g.Children.Add(t);
        }
        return g;
    }
}
