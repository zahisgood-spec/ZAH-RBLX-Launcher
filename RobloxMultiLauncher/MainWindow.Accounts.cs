using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>帳號管理:搜尋、排序、右鍵管理選單(編輯備註、複製、重新登入、關閉、刪除)。</summary>
public partial class MainWindow
{
    private int _sortMode;   // 0 預設 · 1 名稱 · 2 運行中優先 · 3 最近啟動

    private void InitAccountTools()
    {
        var view = CollectionViewSource.GetDefaultView(_accounts);
        view.Filter = o =>
        {
            string q = AccountSearch.Text.Trim();
            if (q.Length == 0 || o is not AccountVm a) return true;
            if (q[0] == '#')   // #分組名 = 只看這個分組
                return q.Length == 1 || a.GroupName.Contains(q[1..], StringComparison.OrdinalIgnoreCase);
            return a.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.GroupName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Note.Contains(q, StringComparison.OrdinalIgnoreCase);
        };
        AccountSearch.TextChanged += (_, _) =>
        {
            AccountSearchHint.Visibility = AccountSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            view.Refresh();
        };
        AccountSearch.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { AccountSearch.Clear(); e.Handled = true; }
        };
        var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };   // 「3 分鐘前」要跟著時間更新
        tick.Tick += (_, _) => { foreach (var a in _accounts) if (a.Data.LastLaunchUtc != null) a.RefreshProfile(); };
        tick.Start();
        AccountList.PreviewMouseRightButtonUp += (_, e) =>
        {
            var item = ItemsControl.ContainerFromElement(AccountList, (DependencyObject)e.OriginalSource) as ListBoxItem;
            if (item?.DataContext is not AccountVm acc) return;
            e.Handled = true;
            Palette.Toggle(RootGrid, AccountMenu(acc), acc.Title);
        };
    }

    private void SortBtn_Click(object sender, RoutedEventArgs e)
    {
        _sortMode = (_sortMode + 1) % 5;
        var view = CollectionViewSource.GetDefaultView(_accounts);
        view.SortDescriptions.Clear();
        if (_sortMode == 1) view.SortDescriptions.Add(new SortDescription(nameof(AccountVm.Title), ListSortDirection.Ascending));
        if (_sortMode == 2) view.SortDescriptions.Add(new SortDescription(nameof(AccountVm.IsRunning), ListSortDirection.Descending));
        if (_sortMode == 4)
        {
            view.SortDescriptions.Add(new SortDescription(nameof(AccountVm.GroupName), ListSortDirection.Ascending));
            view.SortDescriptions.Add(new SortDescription(nameof(AccountVm.Title), ListSortDirection.Ascending));
        }
        if (_sortMode == 3) view.SortDescriptions.Add(new SortDescription(nameof(AccountVm.LastLaunchTicks), ListSortDirection.Descending));

        // 開啟即時排序:帳號開始 / 結束運行、啟動成功、改名、改分組時,順序會自己跟著更新
        if (view is ICollectionViewLiveShaping live && live.CanChangeLiveSorting)
        {
            live.LiveSortingProperties.Clear();
            foreach (var sd in view.SortDescriptions) live.LiveSortingProperties.Add(sd.PropertyName);
            live.IsLiveSorting = view.SortDescriptions.Count > 0;
        }
        SortBtn.Content = Loc.T(_sortMode switch { 1 => "排序:名稱", 2 => "排序:運行中優先", 3 => "排序:最近啟動", 4 => "排序:分組", _ => "排序:預設" });
        AudioService.Play("select");
    }

    private (string Title, string Hint, Action Run)[] AccountMenu(AccountVm acc)
    {
        var list = new List<(string, string, Action)>
        {
            ("編輯備註", "note edit", () => EditNote(acc)),
            (acc.Data.IsMain ? PL("取消主帳號", "Unset main account") : PL("設為主帳號(省資源模式不動它)", "Set as main account (skipped by eco mode)"), "main 主帳號", () => ToggleMain(acc)),
            ("設定分組…", "group tag label", () => SetGroup(acc)),
            ("複製使用者名稱", "copy username", () => CopyText(acc.Name, "已複製使用者名稱")),
            ("複製 UserId", "copy id", () => CopyText(acc.Data.UserId.ToString(), "已複製 UserId")),
            ("重新登入(更新 Cookie)", "relogin cookie refresh", () => AddAccount(acc)),
        };
        if (acc.GroupName.Length > 0)
            list.Add(("清除分組", "ungroup remove group", () => ApplyGroup(acc, "")));
        if (acc.IsRunning)
            list.Add(("測試防閒置(讓這個帳號跳一下)", "anti idle test afk 防閒置 測試", () => _ = TestAntiIdleAsync(acc)));
        if (acc.IsRunning)
            list.Add(("關閉這個帳號的客戶端", "kill close", () => KillRow_Click(new Button { Tag = acc }, new RoutedEventArgs())));
        list.Add(("刪除帳號", "delete remove", () => DeleteRow_Click(new Button { Tag = acc }, new RoutedEventArgs())));
        return list.ToArray();
    }

    private void CopyText(string text, string toast)
    {
        try { Clipboard.SetText(text); ShowToast(toast, "ok"); }
        catch { ShowToast("無法存取剪貼簿,請稍後再試", "warn"); }
    }

    private string? PromptText(string title, string label, string initial)
    {
        var box = new TextBox { Text = initial, Padding = new Thickness(10, 8, 10, 8), FontSize = 14 };
        if (TryFindResource("InputStyle") is Style input) box.Style = input;
        var ok = new Button { Content = "儲存", Padding = new Thickness(18, 8, 18, 8), IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = "取消", Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        if (TryFindResource("BtnPrimary") is Style primary) ok.Style = primary;
        if (TryFindResource("BtnGhost") is Style ghost) cancel.Style = ghost;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = Loc.T(label), FontSize = 12, Margin = new Thickness(0, 0, 0, 8), Foreground = (Brush)FindResource("TextDim"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var win = new Window
        {
            Title = title, Owner = this, Width = 400, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Topmost = Topmost,
            Background = (Brush)FindResource("Card"), Content = panel,
        };
        ok.Click += (_, _) => win.DialogResult = true;
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return win.ShowDialog() == true ? box.Text.Trim() : null;
    }

    private void EditNote(AccountVm acc)
    {
        if (PromptText(acc.Title, "帳號備註", acc.Data.Note) is not { } note) return;
        acc.Data.Note = note;
        acc.RefreshProfile();
        CollectionViewSource.GetDefaultView(_accounts).Refresh();   // 搜尋框有字時,依備註的篩選結果要跟著更新
        SaveAccounts();
        ShowToast("備註已更新", "ok");
    }

    private void SetGroup(AccountVm acc)
    {
        var existing = _accounts.Select(a => a.GroupName).Where(g => g.Length > 0).Distinct().OrderBy(g => g).ToList();
        string label = existing.Count == 0 ? "分組名稱(例如:小號、掛機、朋友)" : "分組名稱。目前有:" + string.Join("、", existing);
        if (PromptText(acc.Title, label, acc.GroupName) is { } name) ApplyGroup(acc, name);
    }

    private void ApplyGroup(AccountVm acc, string name)
    {
        name = name.Trim().TrimStart('#');
        if (name.Length > 20) name = name[..20];
        acc.Data.Group = name;
        acc.RefreshProfile();
        CollectionViewSource.GetDefaultView(_accounts).Refresh();   // 「#分組」篩選與依分組排序要立刻更新
        SaveAccounts();
        ShowToast(name.Length == 0 ? "已清除分組" : $"已加入分組「{name}」", "ok");
    }

    /// <summary>Ctrl+K 面板裡每個分組的「篩選」與「啟動整組」。</summary>
    private IEnumerable<(string Title, string Hint, Action Run)> GroupPaletteItems()
    {
        var groups = _accounts.Select(a => a.GroupName).Where(g => g.Length > 0).Distinct().OrderBy(g => g).ToList();
        foreach (var g in groups)
        {
            string name = g;
            yield return ($"篩選分組:{name}", "group filter " + name, () => { ShowPage("accounts"); AccountSearch.Text = "#" + name; });
            yield return ($"啟動分組:{name}", "launch group " + name, () => _ = LaunchGroupAsync(name));
        }
        if (groups.Count > 0) yield return ("顯示全部帳號", "clear filter all", () => AccountSearch.Clear());
    }

    private async Task LaunchGroupAsync(string group)
    {
        ShowPage("accounts");
        if (_launchAllRunning || _cooldownLeft > 0) { ShowToast("目前正在啟動或冷卻中,請稍後再試", "warn"); return; }
        var queue = _accounts.Where(a => a.GroupName == group && a.CanLaunch).ToList();
        if (queue.Count == 0) { ShowToast("這個分組沒有可以啟動的帳號", "warn"); return; }
        _launchAllRunning = true; UpdateLaunchAllText();
        JoinTarget? target = null;
        try { target = await BuildTargetAsync(); } catch { }
        if (target == null) { _launchAllRunning = false; _cancelLaunch = false; UpdateLaunchAllText(); return; }
        AudioService.Play("launch");
        await LaunchQueueAsync(queue, target);
    }
}
