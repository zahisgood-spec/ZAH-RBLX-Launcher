using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>掛機省資源模式 + 拖曳排序帳號。</summary>
public partial class MainWindow
{
    [DllImport("psapi.dll", EntryPoint = "EmptyWorkingSet")] private static extern bool EcoTrim(IntPtr hProcess);
    [DllImport("user32.dll", EntryPoint = "ShowWindow")] private static extern bool EcoShow(IntPtr h, int cmd);
    [DllImport("user32.dll", EntryPoint = "IsIconic")] private static extern bool EcoIsIconic(IntPtr h);

    private sealed class EcoState
    {
        public DateTime MinimizeAt, TrimAt;
        public bool Handled, MinimizedByUs;
    }

    private readonly Dictionary<int, EcoState> _eco = new();
    private DispatcherTimer? _ecoTimer;

    private void InitEco()
    {
        _ecoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _ecoTimer.Tick += (_, _) => EcoTick();
        _ecoTimer.Start();
        Closed += (_, _) => EcoRestoreAll(showWindows: false);   // 關掉多開器時把優先權還原
        UpdateEcoText();
        UpdateSmartText();
        InitDragSort();
    }

    private void EcoBtn_Click(object sender, RoutedEventArgs e)
    {
        bool on = !UiSettings.Current.EcoMode;
        UiSettings.Current.EcoMode = on;
        UiSettings.Save();
        if (on)
        {
            foreach (var a in _accounts.Where(a => a.Pid != 0))
                _eco[a.Pid] = new EcoState { MinimizeAt = DateTime.UtcNow };
            EcoTick();
            ShowToast(_accounts.Any(a => a.Data.IsMain)
                ? PL("省資源模式已開啟,主帳號不受影響", "Eco mode on. Main accounts are not affected")
                : PL("省資源模式已開啟。在帳號上按右鍵可設定主帳號", "Eco mode on. Right-click an account to set a main account"), "ok");
        }
        else
        {
            EcoRestoreAll(showWindows: true);
            ShowToast(PL("省資源模式已關閉", "Eco mode off"), "info");
        }
        UpdateEcoText();
        AudioService.Play("select");
    }

    private void UpdateEcoText() => EcoBtn.Content = UiSettings.Current.EcoMode
        ? PL("省資源:開", "Eco: on") : PL("省資源:關", "Eco: off");

    private void EcoTick()
    {
        UpdateEcoText();
        UpdateSmartText();
        if (!UiSettings.Current.EcoMode) return;
        var now = DateTime.UtcNow;
        var live = new HashSet<int>();
        foreach (var acc in _accounts)
        {
            if (!acc.IsRunning || acc.Pid == 0) continue;
            live.Add(acc.Pid);
            if (acc.Data.IsMain) continue;
            // 剛開的客戶端先等 45 秒讓它載入完,再縮小
            if (!_eco.TryGetValue(acc.Pid, out var s))
                _eco[acc.Pid] = s = new EcoState { MinimizeAt = now.AddSeconds(45) };
            if (now < s.MinimizeAt) continue;
            WithClient(acc.Pid, p =>
            {
                p.PriorityClass = ProcessPriorityClass.BelowNormal;
                var h = p.MainWindowHandle;
                if (h == IntPtr.Zero) return;
                if (!s.Handled)   // 每個客戶端只縮小一次,你自己叫出來就不會再被縮回去
                {
                    s.MinimizedByUs = !EcoIsIconic(h);
                    if (s.MinimizedByUs) EcoShow(h, 6);
                    s.Handled = true;
                }
                if (now >= s.TrimAt && EcoIsIconic(h))   // 只清縮小中的,避免正在看的畫面卡頓
                {
                    EcoTrim(p.Handle);
                    s.TrimAt = now.AddMinutes(5);
                }
            });
        }
        foreach (var pid in _eco.Keys.Where(k => !live.Contains(k)).ToList()) _eco.Remove(pid);
    }

    private void EcoRestore(int pid, bool showWindow)
    {
        if (!_eco.Remove(pid, out var s)) return;
        WithClient(pid, p =>
        {
            p.PriorityClass = ProcessPriorityClass.Normal;
            var h = p.MainWindowHandle;
            if (showWindow && s.MinimizedByUs && h != IntPtr.Zero && EcoIsIconic(h)) EcoShow(h, 9);
        });
    }

    private void EcoRestoreAll(bool showWindows)
    {
        foreach (var pid in _eco.Keys.ToList()) EcoRestore(pid, showWindows);
    }

    private static void WithClient(int pid, Action<Process> act)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            if (p.ProcessName.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase)) act(p);
        }
        catch { }   // 客戶端剛好結束或權限不足:略過
    }

    private void ToggleMain(AccountVm acc)
    {
        acc.Data.IsMain = !acc.Data.IsMain;
        if (acc.Data.IsMain && acc.Pid != 0) EcoRestore(acc.Pid, showWindow: true);
        acc.RefreshProfile();
        SaveAccounts();
    }

    // ---------- 拖曳排序 ----------
    private Point _dragStart;
    private AccountVm? _dragAccount;

    private void InitDragSort()
    {
        AccountList.AllowDrop = true;
        AccountList.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _dragAccount = null;
            // 按在按鈕或捲軸上不算拖曳
            for (var d = e.OriginalSource as DependencyObject; d != null && d != AccountList;
                 d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            {
                if (d is ButtonBase or ScrollBar) return;
                if (d is ListBoxItem item) { _dragAccount = item.DataContext as AccountVm; break; }
            }
            _dragStart = e.GetPosition(AccountList);
        };
        AccountList.PreviewMouseLeftButtonUp += (_, _) => _dragAccount = null;
        AccountList.PreviewMouseMove += (_, e) =>
        {
            if (_dragAccount == null || e.LeftButton != MouseButtonState.Pressed) return;
            var delta = e.GetPosition(AccountList) - _dragStart;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var acc = _dragAccount;
            _dragAccount = null;
            if (_sortMode != 0 || AccountSearch.Text.Trim().Length > 0)
            {
                ShowToast(PL("要拖曳排序,請先切回「排序:預設」並清空搜尋", "To reorder, switch to default sorting and clear the search"), "warn");
                return;
            }
            DragDrop.DoDragDrop(AccountList, new DataObject(typeof(AccountVm), acc), DragDropEffects.Move);
        };
        AccountList.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(typeof(AccountVm)) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
            var sv = FindScrollViewer(AccountList);
            double y = e.GetPosition(AccountList).Y;
            if (y < 30) sv?.LineUp();
            else if (y > AccountList.ActualHeight - 30) sv?.LineDown();
        };
        AccountList.Drop += (_, e) =>
        {
            if (e.Data.GetData(typeof(AccountVm)) is not AccountVm acc) return;
            e.Handled = true;
            int from = _accounts.IndexOf(acc);
            if (from < 0) return;
            int to = _accounts.Count;   // 放在空白處 = 移到最後
            if (ItemsControl.ContainerFromElement(AccountList, (DependencyObject)e.OriginalSource) is ListBoxItem item
                && item.DataContext is AccountVm target)
            {
                to = _accounts.IndexOf(target);
                if (e.GetPosition(item).Y > item.ActualHeight / 2) to++;
            }
            if (to > from) to--;
            if (to == from) return;
            _accounts.Move(from, to);
            SaveAccounts();
            AudioService.Play("select");
        };
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindScrollViewer(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }
}
