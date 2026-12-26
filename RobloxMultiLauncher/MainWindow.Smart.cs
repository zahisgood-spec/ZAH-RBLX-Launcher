using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>自動選人少的伺服器 + 記住視窗版面。</summary>
public partial class MainWindow
{
    private void SmartBtn_Click(object sender, RoutedEventArgs e)
    {
        UiSettings.Current.SmartServer = !UiSettings.Current.SmartServer;
        UiSettings.Save();
        UpdateSmartText();
        ShowToast(UiSettings.Current.SmartServer
            ? PL("之後用「自動配對」啟動時,會挑人少的伺服器", "Auto-match launches will now pick a quiet server")
            : PL("已改回 Roblox 自動配對", "Back to Roblox matchmaking"), "info");
        AudioService.Play("select");
    }

    private void UpdateSmartText() => SmartBtn.Content = UiSettings.Current.SmartServer
        ? PL("人少伺服器:開", "Quiet server: on") : PL("人少伺服器:關", "Quiet server: off");

    /// <summary>只處理「自動配對」;指定伺服器、私人伺服器、跟隨好友照原樣。失敗就用原本的自動配對。</summary>
    private async Task<JoinTarget> PickServerAsync(JoinTarget target, int needed)
    {
        if (!UiSettings.Current.SmartServer || target.Kind != JoinKind.Game) return target;
        try
        {
            var pick = await ServerPicker.FindAsync(target.PlaceId, needed);
            if (pick != null)
            {
                Log("info", "系統", $"已選擇伺服器:{pick.Playing}/{pick.Max} 人");
                return new JoinTarget(JoinKind.GameJob, target.PlaceId, JobId: pick.JobId);
            }
            ShowToast(PL("找不到塞得下所有帳號的伺服器,改用自動配對", "No server fits all accounts; using matchmaking"), "warn");
        }
        catch (Exception ex)
        {
            Log("warn", "系統", $"讀取伺服器列表失敗:{ex.Message}");
            ShowToast(PL("伺服器列表讀取失敗,改用自動配對", "Couldn't load servers; using matchmaking"), "warn");
        }
        return target;
    }

    // ---------- 視窗版面 ----------
    private void SaveLayout_Click(object sender, RoutedEventArgs e)
    {
        int n = 0;
        foreach (var a in _accounts.Where(a => a.Pid != 0))
            if (WindowService.GetBounds(a.Pid) is { } r)
            {
                UiSettings.Current.WindowLayout[a.Data.Id.ToString()] = r;
                n++;
            }
        if (n > 0) UiSettings.Save();
        ShowToast(n > 0
            ? string.Format(PL("已記住 {0} 個視窗的位置", "Saved {0} window positions"), n)
            : PL("沒有可記住的視窗(需要是開著且沒有縮小)", "No open, non-minimized windows to save"), n > 0 ? "ok" : "warn");
    }

    private void ClearLayout_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        UiSettings.Current.WindowLayout.Clear();
        UiSettings.Save();
        ShowToast(PL("已清除視窗版面,改回格狀排列", "Window layout cleared; back to grid"), "info");
    }

    private Dictionary<int, int[]> SavedBoundsByPid()
    {
        var map = new Dictionary<int, int[]>();
        foreach (var a in _accounts.Where(a => a.Pid != 0))
            if (UiSettings.Current.WindowLayout.TryGetValue(a.Data.Id.ToString(), out var r)) map[a.Pid] = r;
        return map;
    }
}
