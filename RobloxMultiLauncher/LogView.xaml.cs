using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media.Animation;
using System.Windows.Media;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

public partial class LogView : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private (int Count, DateTime? Latest, string? Msg) _lastKey = (-1, null, null);
    private List<LogEntry> _all = new();
    private string _filter = "all";

    public LogView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Reload();
    }

    /// <summary>切到紀錄頁面時:立刻重載並開始定時更新,標題 / 工具列 / 列表依序浮上來。</summary>
    public void OnShown()
    {
        _lastKey = (-1, null, null);
        Reload();
        _timer.Start();
        Rise(Hdr, 0);
        Rise(Bar, 80);
        Rise(ListBox_, 160);
    }

    /// <summary>離開紀錄頁面時停止更新。</summary>
    public void OnHidden() => _timer.Stop();

    private static void Rise(UIElement el, int delayMs)
    {
        var shift = new TranslateTransform(0, 18);
        el.RenderTransform = shift;
        var begin = TimeSpan.FromMilliseconds(delayMs);
        el.Opacity = 0;
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { BeginTime = begin });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(460))
        {
            BeginTime = begin,
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private void Reload()
    {
        var items = LogStore.LoadRecent(300); // 新的在前
        // 紀錄的時間只精確到秒:同一秒內連續寫入多筆(重試時很常見)也要認得出來,所以把訊息也算進去
        var first = items.FirstOrDefault();
        var key = (items.Count, first?.At, first?.Message);
        if (key == _lastKey) return; // 沒有新紀錄就不重畫,避免捲動位置跳掉
        _lastKey = key;
        _all = items;
        OkCount.Text = items.Count(i => i.Level == "ok").ToString();
        WarnCount.Text = items.Count(i => i.Level == "warn").ToString();
        ErrCount.Text = items.Count(i => i.Level == "err").ToString();
        ApplyFilter();
    }

    /// <summary>依等級標籤和搜尋字重新排出列表,並依日期分組。</summary>
    private void ApplyFilter()
    {
        string q = LogSearch.Text.Trim();
        var list = _all.Where(l =>
            (_filter == "all" || l.Level == _filter) &&
            (q.Length == 0 ||
             l.Account.Contains(q, StringComparison.OrdinalIgnoreCase) ||
             l.Message.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();

        var view = new ListCollectionView(list);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LogEntry.DateLabel)));
        LogList.ItemsSource = view;

        CountText.Text = _all.Count == 0
            ? "紀錄只含時間、帳號名稱與結果,不含 Cookie"
            : $"最近 {_all.Count} 筆,新的在上面 · 紀錄只含時間、帳號名稱與結果,不含 Cookie";

        EmptyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_all.Count == 0)
        {
            EmptyTitle.Text = "還沒有任何紀錄";
            EmptySub.Text = "從帳號頁啟動遊戲後,結果會顯示在這裡";
        }
        else
        {
            EmptyTitle.Text = "沒有符合的紀錄";
            EmptySub.Text = "換個等級或搜尋字試試看";
        }
    }

    private void LogSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = LogSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void Filter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: string tag } clicked) return;
        _filter = tag;
        foreach (var child in FilterPanel.Children)
            if (child is ToggleButton tb) tb.IsChecked = ReferenceEquals(tb, clicked);
        ApplyFilter();
    }

    /// <summary>按「使用統計」時通知主視窗開啟統計視窗。</summary>
    public event Action? StatsRequested;
    private void Stats_Click(object sender, RoutedEventArgs e) => StatsRequested?.Invoke();

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(LogStore.FilePath))
        {
            try { Process.Start(new ProcessStartInfo(LogStore.FilePath) { UseShellExecute = true }); }
            catch
            {
                // .log 沒有設定預設開啟程式時,改用記事本,而不是讓程式崩潰
                try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{LogStore.FilePath}\"") { UseShellExecute = true }); }
                catch { MessageBox.Show("找不到可以開啟紀錄檔的程式,已改用記事本。", "啟動紀錄"); }
            }
        }
        else
            MessageBox.Show("目前還沒有紀錄檔。", "啟動紀錄");
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("確定要清除所有啟動紀錄嗎?", "清除紀錄", MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes) return;
        LogStore.Clear();
        _lastKey = (-1, null, null);
        Reload();
    }
}
