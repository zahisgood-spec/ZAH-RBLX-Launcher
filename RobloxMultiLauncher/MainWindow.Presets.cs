using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>啟動組合:一鍵用「指定帳號 + 指定遊戲 + 進入方式」啟動,並可選擇是否排列視窗。</summary>
public partial class MainWindow
{
    private static string PL(string zh, string en) => Loc.IsEn ? en : zh;

    /// <summary>開啟組合管理視窗;在裡面按「啟動」會直接開始啟動那個組合。</summary>
    private async void Presets_Click(object sender, RoutedEventArgs e) => await OpenPresetsAsync();

    private async Task OpenPresetsAsync()
    {
        var picked = PresetsWindow.Open(this, _accounts.ToList(), PlaceIdBox.Text.Trim());
        AudioService.Play("close");
        RefreshPresetBar();   // 在管理視窗裡可能新增、改名或刪除了組合
        if (picked != null) await LaunchPresetAsync(picked);
    }

    /// <summary>Ctrl+K 面板:管理組合,以及每個組合的「啟動」。</summary>
    private IEnumerable<(string Title, string Hint, Action Run)> PresetPaletteItems()
    {
        yield return (PL("管理啟動組合…", "Manage launch presets…"), "preset presets combo manage 啟動組合 組合", () => _ = OpenPresetsAsync());
        if (_watches.Count > 0)
            yield return (PL("停止自動重連與防閒置", "Stop auto-reconnect & anti-idle"), "guard stop reconnect idle afk 守護 重連 防閒置 停止", () => StopGuard_Palette());
        foreach (var p in PresetStore.Load())
        {
            var preset = p;
            yield return (PL($"啟動組合:{preset.Name}", $"Launch preset: {preset.Name}"), "preset launch combo 啟動組合 " + preset.Name, () => _ = LaunchPresetAsync(preset));
        }
    }

    private static readonly FontFamily PresetIconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>帳號頁上方的「啟動組合」列:每個組合一個標籤,點一下就啟動;沒有組合時顯示一個建立的入口。</summary>
    private void RefreshPresetBar()
    {
        if (PresetChips == null) return;   // 介面還沒建好
        PresetChips.Children.Clear();
        List<LaunchPreset> presets;
        try { presets = PresetStore.Load(); } catch { presets = new(); }

        if (presets.Count == 0)
        {
            PresetChips.Children.Add(MakePresetChip(PL("＋ 建立第一個啟動組合", "+ Create your first preset"), -1,
                PL("把帳號、遊戲、進入方式存成一組,之後一鍵啟動", "Save accounts, game and join mode as a set, then launch it in one click"),
                () => _ = OpenPresetsAsync()));
            return;
        }
        foreach (var p in presets)
        {
            var preset = p;
            int count = _accounts.Count(a => preset.AccountIds.Contains(a.Data.Id));
            string tip = PL("點一下啟動", "Click to launch") + "\n" + PL("帳號:", "Accounts: ")
                + (count == 0 ? PL("(都已不存在)", "(all gone)") : string.Join("、", _accounts.Where(a => preset.AccountIds.Contains(a.Data.Id)).Take(6).Select(a => a.Title)))
                + "\n" + PresetsWindow.TargetSummary(preset)
                + (preset.AutoReconnect ? "\n" + PL("掉線自動重連", "Auto-reconnect") : "")
                + (preset.AntiIdle ? "\n" + PL("防閒置", "Anti-idle") : "")
                + (preset.ScheduleEnabled ? "\n" + PL("定時啟動:", "Scheduled: ") + Scheduler.Summary(preset) : "");
            PresetChips.Children.Add(MakePresetChip(preset.Name, count, tip, () => _ = LaunchPresetAsync(preset)));
        }
    }

    private Border MakePresetChip(string name, int count, string tip, Action onClick)
    {
        Brush Res(string key) => (Brush)FindResource(key);
        bool create = count < 0;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (!create)
            row.Children.Add(new TextBlock
            {
                Text = "", FontFamily = PresetIconFont, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0), Foreground = Res("Accent"),
            });
        row.Children.Add(new TextBlock
        {
            Text = name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170,
            Foreground = create ? Th.Brush("TextDim") : Th.Brush("TextMain"),
        });
        if (!create)
            row.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(9, 0, 0, 0), Background = Res("Line"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = count.ToString(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Th.Brush("TextDim") },
            });

        var chip = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 6, 13, 7), Margin = new Thickness(0, 0, 8, 8),
            BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Child = row, ToolTip = tip,
            Background = Th.Brush("Card2"), BorderBrush = Res("Line"),
        };
        chip.MouseEnter += (_, _) => { chip.Background = Res("AccentSoft"); chip.BorderBrush = Res("Accent"); };
        chip.MouseLeave += (_, _) => { chip.Background = Th.Brush("Card2"); chip.BorderBrush = Res("Line"); };
        chip.MouseLeftButtonUp += (_, _) => onClick();
        return chip;
    }

    /// <summary>
    /// 啟動一個組合。回傳 null = 已開始啟動(或帳號都已經在運行);回傳文字 = 沒辦法啟動的原因。
    /// scheduled = true 是定時啟動:不切換頁面、不跳「忙碌中」提示,由呼叫端負責通知結果。
    /// </summary>
    private async Task<string?> LaunchPresetAsync(LaunchPreset preset, bool scheduled = false)
    {
        if (!scheduled) ShowPage("accounts");
        if (_launchAllRunning || _cooldownLeft > 0)
        {
            if (!scheduled) ShowToast("目前正在啟動或冷卻中,請稍後再試", "warn");
            return PL("目前正在啟動或冷卻中", "Busy launching or cooling down");
        }

        // 只取還存在的帳號(帳號被刪掉就略過),順序依組合裡存的順序
        var wanted = preset.AccountIds.ToHashSet();
        var members = _accounts.Where(a => wanted.Contains(a.Data.Id)).ToList();
        if (members.Count == 0)
        {
            if (!scheduled) ShowToast("這個組合裡的帳號都不存在了,請編輯組合重新選擇", "warn");
            return PL("組合裡的帳號都不存在了", "None of the preset's accounts exist anymore");
        }
        var queue = members.Where(a => a.CanLaunch).ToList();
        if (queue.Count == 0)
        {
            if (!scheduled) ShowToast("這個組合的帳號都已經在運行中或忙碌中", "warn");
            return scheduled && members.All(a => a.IsRunning) ? null : PL("帳號都在運行中或忙碌中", "All accounts are running or busy");
        }

        // 先鎖住再等待:解析分享連結可能要好幾秒,期間不能讓第二條佇列溜進來(跟「全部啟動」的做法一致)
        _launchAllRunning = true; UpdateLaunchAllText();
        JoinTarget? target = null;
        try { target = await BuildTargetAsync(preset.JoinMode, preset.PlaceId, preset.JoinValue); } catch { }
        if (target == null)
        {
            _launchAllRunning = false; _cancelLaunch = false; UpdateLaunchAllText();
            return PL("進入方式有問題,請編輯組合確認", "The join mode has a problem; edit the preset to check it");
        }

        // 記下最近使用時間(不影響啟動;存檔失敗就算了)
        try
        {
            var all = PresetStore.Load();
            var saved = all.FirstOrDefault(x => x.Id == preset.Id);
            if (saved != null) { saved.LastUsedUtc = DateTime.UtcNow; PresetStore.Save(all); }
        }
        catch { }

        Log("info", "系統", $"啟動組合「{preset.Name}」:{queue.Count} 個帳號 · {target.Describe()}"
            + (preset.AutoReconnect ? " · 自動重連" : "") + (preset.AntiIdle ? " · 防閒置" : ""));
        RegisterWatches(preset, queue, target);
        AudioService.Play("launch");
        await LaunchQueueAsync(queue, target, preset.Arrange);
        return null;
    }
}
