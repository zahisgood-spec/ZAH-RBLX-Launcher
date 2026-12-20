using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>啟動組合視窗共用的小工具(外框、標籤、可點選的標籤按鈕)。</summary>
internal static class PresetUi
{
    public static string L(string zh, string en) => Loc.IsEn ? en : zh;
    public static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
    public static Style Sty(string key) => (Style)Application.Current.FindResource(key);
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static readonly string[] ModeZh = { "自動配對", "指定伺服器", "私人伺服器", "跟隨好友" };
    public static readonly string[] ModeEn = { "Auto-match", "Specific server", "Private server", "Follow a friend" };
    public static string ModeName(int mode) => L(ModeZh[Math.Clamp(mode, 0, 3)], ModeEn[Math.Clamp(mode, 0, 3)]);

    public static void StyleWindow(Window w, double width, double height, Window? owner)
    {
        w.Width = width;
        w.Height = height;
        w.WindowStyle = WindowStyle.None;
        w.AllowsTransparency = true;
        w.Background = Brushes.Transparent;
        w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false;
        w.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft JhengHei UI");
        w.Owner = owner;
        w.Topmost = owner?.Topmost ?? true;
        w.WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; w.Close(); } };
    }

    /// <summary>圓角外框 + 標題列(標題、副標、關閉鈕)+ 內容 + 底部列。</summary>
    public static Border Frame(Window w, string title, string subtitle, UIElement body, UIElement footer)
    {
        var head = new Grid { Margin = new Thickness(26, 22, 20, 10), Background = Brushes.Transparent };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Th.Brush("TextMain") });
        titles.Children.Add(new TextBlock
        {
            Text = subtitle, FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap,
            Foreground = Th.Brush("TextDim"),
        });
        head.Children.Add(titles);
        var x = new Button
        {
            Content = "\uE711", FontFamily = IconFont, FontSize = 13, Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Top,
            Foreground = Th.Brush("TextDim"), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
        };
        x.Click += (_, _) => w.Close();
        Grid.SetColumn(x, 1);
        head.Children.Add(x);
        head.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not Button) { try { w.DragMove(); } catch { } } };

        var rows = new Grid();
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.RowDefinitions.Add(new RowDefinition());
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.Children.Add(head);
        Grid.SetRow(body, 1); rows.Children.Add(body);
        Grid.SetRow(footer, 2); rows.Children.Add(footer);

        return new Border
        {
            CornerRadius = new CornerRadius(24), Background = Th.Brush("Bg"), Child = rows,
            BorderThickness = new Thickness(1.5), BorderBrush = Flow.Brush("a66"), ClipToBounds = true,
        };
    }

    public static TextBlock Label(string text, double top = 16) => new()
    {
        Text = text, FontSize = 12, Foreground = Th.Brush("TextDim"), Margin = new Thickness(2, top, 0, 8),
    };

    /// <summary>可點選的標籤。toggle = true 時點一下切換選取;false 時只觸發 Click。</summary>
    public sealed class Chip : Border
    {
        private readonly bool _toggle;
        private readonly TextBlock _text;
        private bool _on;
        public event Action? Click;

        public bool On
        {
            get => _on;
            set { _on = value; Paint(); }
        }

        public Chip(string text, bool toggle, bool on = false)
        {
            _toggle = toggle;
            _on = on;
            _text = new TextBlock
            {
                Text = text, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170,
            };
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(12, 6, 12, 7);
            Margin = new Thickness(0, 0, 8, 8);
            Cursor = Cursors.Hand;
            BorderThickness = new Thickness(1);
            Child = _text;
            Paint();
            MouseLeftButtonUp += (_, _) =>
            {
                if (_toggle) { _on = !_on; Paint(); }
                Click?.Invoke();
            };
        }

        private void Paint()
        {
            Background = _on ? Res("AccentSoft") : Th.Brush("Card2");
            BorderBrush = _on ? Res("Accent") : Res("Line");
            _text.Foreground = _on ? Th.Brush("TextMain") : Th.Brush("TextDim");
        }
    }
}

/// <summary>
/// 啟動組合管理視窗:列出所有組合,可以啟動、編輯、刪除、新增。
/// 按下「啟動」會關閉視窗並把該組合放在 <see cref="ToLaunch"/>,由主視窗接手啟動。
/// </summary>
public sealed class PresetsWindow : Window
{
    private static string L(string zh, string en) => PresetUi.L(zh, en);

    /// <summary>使用者按下「啟動」的組合;沒有就是 null。</summary>
    public LaunchPreset? ToLaunch { get; private set; }

    private readonly List<LaunchPreset> _presets = PresetStore.Load();
    private readonly IReadOnlyList<AccountVm> _accounts;
    private readonly string _prefillPlaceId;
    private readonly StackPanel _list = new();

    public static LaunchPreset? Open(Window? owner, IReadOnlyList<AccountVm> accounts, string prefillPlaceId)
    {
        var w = new PresetsWindow(owner, accounts, prefillPlaceId);
        w.ShowDialog();
        return w.ToLaunch;
    }

    private PresetsWindow(Window? owner, IReadOnlyList<AccountVm> accounts, string prefillPlaceId)
    {
        _accounts = accounts;
        _prefillPlaceId = prefillPlaceId;
        Title = L("啟動組合", "Launch presets");
        PresetUi.StyleWindow(this, 600, 680, owner);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list };
        _list.Margin = new Thickness(26, 6, 26, 12);

        var add = new Button
        {
            Style = PresetUi.Sty("BtnPrimary"), Padding = new Thickness(22, 11, 22, 11), FontSize = 14, Cursor = Cursors.Hand,
            Content = L("＋ 新增組合", "+ New preset"),
        };
        add.Click += (_, _) => EditPreset(null);
        var close = new Button
        {
            Style = PresetUi.Sty("BtnGhost"), Padding = new Thickness(20, 11, 20, 11), FontSize = 14, Cursor = Cursors.Hand, Margin = new Thickness(10, 0, 0, 0),
            Content = L("關閉", "Close"), IsCancel = true,
        };
        close.Click += (_, _) => Close();
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 22) };
        footer.Children.Add(add);
        footer.Children.Add(close);

        Content = PresetUi.Frame(this,
            L("啟動組合", "Launch presets"),
            L("把帳號、遊戲、進入方式存成一組,之後一鍵啟動。", "Save accounts, game and join mode as a set, then launch it in one click."),
            scroll, footer);
        Rebuild();
    }

    private void Rebuild()
    {
        _list.Children.Clear();
        if (_presets.Count == 0)
        {
            _list.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(16), Background = Th.Brush("Card"), Padding = new Thickness(22, 30, 22, 30),
                Child = new TextBlock
                {
                    Text = L("還沒有任何組合。\n按下方「新增組合」,選好帳號和遊戲,就能一鍵啟動。",
                             "No presets yet.\nTap \"New preset\" below, pick accounts and a game, and launch them in one click."),
                    FontSize = 13.5, LineHeight = 22, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                    Foreground = Th.Brush("TextDim"),
                },
            });
            return;
        }
        int i = 0;
        foreach (var p in _presets) _list.Children.Add(Card(p, i++));
    }

    private string AccountSummary(LaunchPreset p)
    {
        var names = _accounts.Where(a => p.AccountIds.Contains(a.Data.Id)).Select(a => a.Title).ToList();
        int missing = p.AccountIds.Count - names.Count;
        string text = names.Count == 0
            ? L("(帳號都已不存在)", "(all accounts are gone)")
            : string.Join("、", names.Take(3)) + (names.Count > 3 ? L($" 等 {names.Count} 個帳號", $" and {names.Count - 3} more") : "");
        if (missing > 0 && names.Count > 0) text += L($"(另有 {missing} 個已刪除)", $" ({missing} deleted)");
        return text;
    }

    internal static string TargetSummary(LaunchPreset p)
    {
        string game = p.GameName.Length > 0 ? p.GameName : p.PlaceId.Length > 0 ? "Place " + p.PlaceId : "";
        string mode = PresetUi.ModeName(p.JoinMode);
        if (p.JoinMode == 3 && p.JoinValue.Length > 0) return mode + " · " + p.JoinValue;
        if (p.JoinMode == 0 && p.PlaceId.Length == 0) return L("只開啟 Roblox", "Open Roblox only");
        return game.Length > 0 ? mode + " · " + game : mode;
    }

    private Border Card(LaunchPreset p, int index)
    {
        var tr = new TranslateTransform(0, 14);
        var card = new Border
        {
            CornerRadius = new CornerRadius(16), Background = Th.Brush("Card"), Padding = new Thickness(18, 16, 16, 14),
            Margin = new Thickness(0, 0, 0, 12), Opacity = 0, RenderTransform = tr,
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        info.Children.Add(new TextBlock
        {
            Text = p.Name, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Th.Brush("TextMain"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        info.Children.Add(new TextBlock
        {
            Text = AccountSummary(p), FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap,
            Foreground = Th.Brush("TextDim"),
        });
        string tail = TargetSummary(p) + (p.Arrange ? "" : L(" · 不排列視窗", " · no window tiling"))
            + (p.AutoReconnect ? L(" · 自動重連", " · auto-reconnect") : "")
            + (p.AntiIdle ? L(" · 防閒置", " · anti-idle") : "")
            + (p.ScheduleEnabled ? L(" · 定時 ", " · scheduled ") + Scheduler.Summary(p) : "");
        if (p.LastUsedUtc is { } t) tail += L(" · 上次使用 ", " · last used ") + t.ToLocalTime().ToString("MM/dd HH:mm");
        info.Children.Add(new TextBlock
        {
            Text = tail, FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap,
            Foreground = Th.Brush("TextDim"), Opacity = 0.8,
        });
        grid.Children.Add(info);

        var run = new Button
        {
            Style = PresetUi.Sty("BtnPrimary"), Padding = new Thickness(18, 9, 18, 9), FontSize = 13.5, Cursor = Cursors.Hand,
            Content = L("▶ 啟動", "▶ Launch"), MinWidth = 92,
        };
        run.Click += (_, _) => { ToLaunch = p; Close(); };
        var edit = new Button
        {
            Style = PresetUi.Sty("BtnGhost"), Padding = new Thickness(11, 8, 11, 8), Cursor = Cursors.Hand, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = L("編輯", "Edit"),
            Content = new TextBlock { Text = "\uE70F", FontFamily = PresetUi.IconFont, FontSize = 15 },
        };
        edit.Click += (_, _) => EditPreset(p);
        var del = new Button
        {
            Style = PresetUi.Sty("BtnGhost"), Padding = new Thickness(11, 8, 11, 8), Cursor = Cursors.Hand, Margin = new Thickness(4, 0, 0, 0),
            Foreground = PresetUi.Res("Danger"), ToolTip = L("刪除", "Delete"),
            Content = new TextBlock { Text = "\uE74D", FontFamily = PresetUi.IconFont, FontSize = 15 },
        };
        del.Click += (_, _) => DeletePreset(p);
        var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        btns.Children.Add(run);
        btns.Children.Add(edit);
        btns.Children.Add(del);
        Grid.SetColumn(btns, 1);
        grid.Children.Add(btns);
        card.Child = grid;

        var begin = TimeSpan.FromMilliseconds(60 + index * 70);
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(320)) { BeginTime = begin });
        tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(420))
        {
            BeginTime = begin, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        return card;
    }

    private void EditPreset(LaunchPreset? existing)
    {
        if (existing == null && _presets.Count >= PresetStore.MaxPresets)
        {
            MessageBox.Show(L($"最多只能存 {PresetStore.MaxPresets} 個組合,請先刪除不用的。", $"You can keep up to {PresetStore.MaxPresets} presets. Please delete some first."),
                L("啟動組合", "Launch presets"));
            return;
        }
        var result = PresetEditorWindow.Open(this, _accounts, existing, _prefillPlaceId, _presets.Select(p => p.Name).ToList());
        if (result == null) return;
        int i = existing == null ? -1 : _presets.FindIndex(p => p.Id == existing.Id);
        if (i >= 0) _presets[i] = result; else _presets.Add(result);
        Persist();
        Rebuild();
    }

    private void DeletePreset(LaunchPreset p)
    {
        if (MessageBox.Show(L($"確定要刪除組合「{p.Name}」嗎?(不會刪除任何帳號)", $"Delete preset \"{p.Name}\"? (No accounts will be removed.)"),
                L("刪除組合", "Delete preset"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _presets.RemoveAll(x => x.Id == p.Id);
        Persist();
        Rebuild();
    }

    private void Persist()
    {
        if (!PresetStore.Save(_presets))
            MessageBox.Show(L("組合沒有存成功(檔案可能被占用),下次開啟可能會不見。", "The presets could not be saved (the file may be locked). They may be lost next time."),
                L("啟動組合", "Launch presets"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}

/// <summary>新增 / 編輯一個啟動組合。按「儲存」才會回傳結果,取消回傳 null。</summary>
public sealed class PresetEditorWindow : Window
{
    private static string L(string zh, string en) => PresetUi.L(zh, en);

    private LaunchPreset? _result;
    private readonly LaunchPreset? _existing;
    private readonly IReadOnlyList<AccountVm> _accounts;
    private readonly List<(AccountVm Acc, PresetUi.Chip Chip)> _accChips = new();
    private readonly HashSet<string> _otherNames;

    private readonly TextBox _name = new();
    private readonly TextBox _place = new();
    private readonly TextBox _value = new();
    private readonly TextBlock _hint = new();
    private readonly TextBlock _error = new();
    private readonly ToggleButton _arrange = new();
    private readonly ToggleButton _reconnect = new();
    private readonly ToggleButton _antiIdle = new();
    private readonly ToggleButton _schedule = new();
    private readonly TextBox _schedTime = new();
    private readonly StackPanel _schedPanel = new();
    private readonly List<(int Day, PresetUi.Chip Chip)> _dayChips = new();
    private int _mode;

    private static readonly string[] HintZh =
    {
        "自動配對:每個帳號各自由 Roblox 配對伺服器。Place ID 留空就只開啟 Roblox。",
        "指定伺服器:填 Place ID,以及 GUID 格式的 JobId,所有帳號會進同一個伺服器。",
        "私人伺服器:貼上含 privateServerLinkCode 的連結,或 roblox.com/share 分享連結。",
        "跟隨好友:填好友的使用者名稱或 UserId,帳號會跟著他進入遊戲。",
    };
    private static readonly string[] HintEn =
    {
        "Auto-match: Roblox matches each account itself. Leave Place ID empty to just open Roblox.",
        "Specific server: enter a Place ID and a JobId (GUID); every account joins that server.",
        "Private server: paste a link with privateServerLinkCode, or a roblox.com/share link.",
        "Follow a friend: enter their username or UserId; the accounts follow them into the game.",
    };

    public static LaunchPreset? Open(Window owner, IReadOnlyList<AccountVm> accounts, LaunchPreset? existing, string prefillPlaceId, List<string> allNames)
    {
        var w = new PresetEditorWindow(owner, accounts, existing, prefillPlaceId, allNames);
        w.ShowDialog();
        return w._result;
    }

    private PresetEditorWindow(Window owner, IReadOnlyList<AccountVm> accounts, LaunchPreset? existing, string prefillPlaceId, List<string> allNames)
    {
        _accounts = accounts;
        _existing = existing;
        // 同名檢查要排除自己
        _otherNames = new HashSet<string>(allNames.Where(n => existing == null || n != existing.Name), StringComparer.OrdinalIgnoreCase);
        Title = existing == null ? L("新增組合", "New preset") : L("編輯組合", "Edit preset");
        PresetUi.StyleWindow(this, 580, 720, owner);

        var body = new StackPanel { Margin = new Thickness(26, 0, 26, 8) };

        // ── 名稱 ──
        body.Children.Add(PresetUi.Label(L("組合名稱", "Preset name"), 6));
        _name.Style = PresetUi.Sty("InputStyle");
        _name.MaxLength = 30;
        _name.Text = existing?.Name ?? "";
        body.Children.Add(_name);

        // ── 帳號 ──
        var accHead = new Grid();
        accHead.ColumnDefinitions.Add(new ColumnDefinition());
        accHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        accHead.Children.Add(PresetUi.Label(L("要啟動的帳號", "Accounts to launch")));
        var bulk = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        var all = new PresetUi.Chip(L("全選", "All"), false) { Margin = new Thickness(0, 0, 6, 4) };
        var none = new PresetUi.Chip(L("清除", "None"), false) { Margin = new Thickness(0, 0, 0, 4) };
        all.Click += () => { foreach (var (_, c) in _accChips) c.On = true; };
        none.Click += () => { foreach (var (_, c) in _accChips) c.On = false; };
        bulk.Children.Add(all);
        bulk.Children.Add(none);
        Grid.SetColumn(bulk, 1);
        accHead.Children.Add(bulk);
        body.Children.Add(accHead);

        var accWrap = new WrapPanel();
        foreach (var a in accounts)
        {
            var chip = new PresetUi.Chip(a.Title, true, existing?.AccountIds.Contains(a.Data.Id) == true);
            _accChips.Add((a, chip));
            accWrap.Children.Add(chip);
        }
        if (accounts.Count == 0)
            accWrap.Children.Add(new TextBlock { Text = L("還沒有帳號,請先回主畫面新增。", "No accounts yet. Add one on the main screen first."), Foreground = Th.Brush("TextDim"), FontSize = 12.5 });
        body.Children.Add(accWrap);

        // ── 遊戲 ──
        body.Children.Add(PresetUi.Label(L("遊戲 Place ID(自動配對可留空 = 只開 Roblox)", "Game Place ID (empty = just open Roblox)")));
        _place.Style = PresetUi.Sty("InputStyle");
        _place.Text = existing?.PlaceId ?? prefillPlaceId;
        body.Children.Add(_place);

        var favs = GameStore.Load().Where(g => g.PlaceId.Length > 0).Take(8).ToList();
        if (favs.Count > 0)
        {
            body.Children.Add(PresetUi.Label(L("從我的收藏選", "Pick from favorites"), 10));
            var favWrap = new WrapPanel();
            foreach (var g in favs)
            {
                string pid = g.PlaceId;
                var chip = new PresetUi.Chip(g.Name.Length > 0 ? g.Name : "Place " + pid, false);
                chip.Click += () => _place.Text = pid;
                favWrap.Children.Add(chip);
            }
            body.Children.Add(favWrap);
        }

        // ── 進入方式 ──
        body.Children.Add(PresetUi.Label(L("進入方式", "Join mode")));
        var seg = new UniformGrid { Columns = 2 };
        string group = "presetjoin" + Guid.NewGuid().ToString("N");
        _mode = existing?.JoinMode ?? 0;
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var rb = new RadioButton
            {
                Content = PresetUi.ModeName(i), GroupName = group, Style = PresetUi.Sty("SegBtn"),
                IsChecked = i == _mode,
            };
            rb.Checked += (_, _) => { _mode = idx; ApplyMode(); };
            seg.Children.Add(rb);
        }
        body.Children.Add(new Border
        {
            Padding = new Thickness(3), CornerRadius = new CornerRadius(12), Background = PresetUi.Res("InputBg"),
            BorderBrush = PresetUi.Res("Line"), BorderThickness = new Thickness(1), Child = seg,
        });
        _value.Style = PresetUi.Sty("InputStyle");
        _value.Margin = new Thickness(0, 10, 0, 0);
        _value.Text = existing?.JoinValue ?? "";
        body.Children.Add(_value);
        _hint.FontSize = 11.5; _hint.TextWrapping = TextWrapping.Wrap; _hint.LineHeight = 17;
        _hint.Margin = new Thickness(2, 10, 0, 0); _hint.Foreground = Th.Brush("TextDim"); _hint.Opacity = 0.85;
        body.Children.Add(_hint);

        // ── 排列視窗 ──
        var arr = new Grid { Margin = new Thickness(2, 18, 0, 0) };
        arr.ColumnDefinitions.Add(new ColumnDefinition());
        arr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        arr.Children.Add(new TextBlock
        {
            Text = L("啟動完成後自動排列視窗", "Tile the windows after launching"), FontSize = 13, Foreground = Th.Brush("TextMain"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        _arrange.Style = PresetUi.Sty("SwitchStyle");
        _arrange.IsChecked = existing?.Arrange ?? true;
        _arrange.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_arrange, 1);
        arr.Children.Add(_arrange);
        body.Children.Add(arr);

        body.Children.Add(SwitchRow(_reconnect, L("掉線自動重連", "Auto-reconnect when dropped"),
            L("客戶端掉線或消失後,自動用同樣的方式重新加入(最多 5 次)。", "If a client drops or disappears, rejoin the same way (up to 5 tries)."),
            existing?.AutoReconnect ?? false));
        body.Children.Add(SwitchRow(_antiIdle, L("防閒置", "Anti-idle"),
            L("約每 12 分鐘把視窗切到前景、按一下空白鍵再切回去,避免被 20 分鐘閒置踢掉。你正在操作電腦時會先等一下。", "About every 12 minutes, bring the window forward, tap Space and switch back, so the 20-minute idle kick doesn't happen. It waits while you're using the PC."),
            existing?.AntiIdle ?? false));

        // ── 定時啟動 ──
        body.Children.Add(SwitchRow(_schedule, L("定時啟動", "Scheduled launch"),
            L("多開器開著、時間到了就自動啟動這個組合(剛好忙碌時,15 分鐘內仍會補啟動)。多開器沒開的話不會啟動。",
              "While the launcher is open, start this preset automatically at the set time (up to 15 minutes late if it was busy). Nothing starts while the launcher is closed."),
            existing?.ScheduleEnabled ?? false));
        _schedPanel.Margin = new Thickness(2, 12, 0, 0);
        var timeRow = new StackPanel { Orientation = Orientation.Horizontal };
        timeRow.Children.Add(new TextBlock
        {
            Text = L("幾點啟動(24 小時制)", "Time (24-hour)"), FontSize = 12.5, Foreground = Th.Brush("TextDim"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
        });
        _schedTime.Style = PresetUi.Sty("InputStyle");
        _schedTime.Width = 90;
        _schedTime.MaxLength = 5;
        _schedTime.Text = existing?.ScheduleTime ?? "20:00";
        _schedTime.ToolTip = "HH:mm";
        timeRow.Children.Add(_schedTime);
        _schedPanel.Children.Add(timeRow);
        var dayWrap = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        int dayMask = existing?.ScheduleDays ?? Scheduler.AllDays;
        foreach (int d in new[] { 1, 2, 3, 4, 5, 6, 0 })   // 週一排最前面
        {
            var chip = new PresetUi.Chip(L("週" + Scheduler.DayLabel(d), Scheduler.DayLabel(d)), true, Scheduler.OnDay(dayMask, (DayOfWeek)d));
            _dayChips.Add((d, chip));
            dayWrap.Children.Add(chip);
        }
        _schedPanel.Children.Add(dayWrap);
        body.Children.Add(_schedPanel);
        _schedule.Checked += (_, _) => ApplySchedule();
        _schedule.Unchecked += (_, _) => ApplySchedule();
        ApplySchedule();

        _error.Foreground = PresetUi.Res("Danger");
        _error.FontSize = 12.5; _error.TextWrapping = TextWrapping.Wrap; _error.Margin = new Thickness(2, 14, 0, 0);
        _error.Visibility = Visibility.Collapsed;
        body.Children.Add(_error);
        ApplyMode();

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };

        var save = new Button
        {
            Style = PresetUi.Sty("BtnPrimary"), Padding = new Thickness(26, 11, 26, 11), FontSize = 14, Cursor = Cursors.Hand,
            Content = L("儲存", "Save"), IsDefault = true,
        };
        save.Click += (_, _) => Save();
        var cancel = new Button
        {
            Style = PresetUi.Sty("BtnGhost"), Padding = new Thickness(22, 11, 22, 11), FontSize = 14, Cursor = Cursors.Hand,
            Margin = new Thickness(10, 0, 0, 0), Content = L("取消", "Cancel"),
        };
        cancel.Click += (_, _) => Close();
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 22) };
        footer.Children.Add(save);
        footer.Children.Add(cancel);

        Content = PresetUi.Frame(this, Title, L("選好帳號與遊戲,存起來就能一鍵啟動。", "Pick accounts and a game, then save it for one-click launching."), scroll, footer);
        Loaded += (_, _) => { if (existing == null) { _name.Focus(); } };
    }

    private static UIElement SwitchRow(ToggleButton toggle, string title, string desc, bool on)
    {
        var grid = new Grid { Margin = new Thickness(2, 16, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var texts = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 13, Foreground = Th.Brush("TextMain") });
        texts.Children.Add(new TextBlock
        {
            Text = desc, FontSize = 11.5, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
            Foreground = Th.Brush("TextDim"), Opacity = 0.85,
        });
        grid.Children.Add(texts);
        toggle.Style = PresetUi.Sty("SwitchStyle");
        toggle.IsChecked = on;
        toggle.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        return grid;
    }

    private void ApplyMode()
    {
        _hint.Text = L(HintZh[_mode], HintEn[_mode]);
        _value.Visibility = _mode == 0 ? Visibility.Collapsed : Visibility.Visible;
        _value.ToolTip = _mode switch
        {
            1 => L("JobId(GUID 格式)", "JobId (GUID)"),
            2 => L("私人伺服器連結或分享連結", "Private server link or share link"),
            3 => L("好友的使用者名稱或 UserId", "Friend's username or UserId"),
            _ => null,
        };
    }

    private void ApplySchedule() =>
        _schedPanel.Visibility = _schedule.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void Fail(string zh, string en)
    {
        _error.Text = L(zh, en);
        _error.Visibility = Visibility.Visible;
    }

    private static bool IsDigits(string s) => s.All(c => c is >= '0' and <= '9');

    private void Save()
    {
        string name = _name.Text.Trim();
        string pid = _place.Text.Trim();
        string val = _mode == 0 ? "" : _value.Text.Trim();

        if (name.Length == 0) { Fail("請幫這個組合取個名字。", "Please give this preset a name."); return; }
        if (_otherNames.Contains(name)) { Fail("已經有同名的組合了,換一個名字吧。", "A preset with that name already exists."); return; }
        var chosen = _accChips.Where(c => c.Chip.On).Select(c => c.Acc.Data.Id).ToList();
        if (chosen.Count == 0) { Fail("請至少選一個帳號。", "Select at least one account."); return; }
        if (!IsDigits(pid)) { Fail("Place ID 只能是數字。", "Place ID must be digits only."); return; }

        bool sched = _schedule.IsChecked == true;
        int schedDays = _dayChips.Where(c => c.Chip.On).Aggregate(0, (m, c) => m | (1 << c.Day));
        string schedTime = "20:00";
        if (Scheduler.TryParseTime(_schedTime.Text, out var st)) schedTime = Scheduler.FormatTime(st);
        else if (sched) { Fail("定時啟動的時間格式要像 20:30(24 小時制)。", "The scheduled time must look like 20:30 (24-hour)."); return; }
        else if (_existing != null) schedTime = _existing.ScheduleTime;
        if (schedDays == 0)
        {
            if (sched) { Fail("請至少選一天來定時啟動。", "Pick at least one day for the scheduled launch."); return; }
            schedDays = _existing?.ScheduleDays ?? Scheduler.AllDays;
        }
        bool sameSchedule = _existing != null && _existing.ScheduleEnabled == sched
            && _existing.ScheduleTime == schedTime && _existing.ScheduleDays == schedDays;

        switch (_mode)
        {
            case 1:
                if (pid.Length == 0 || !Guid.TryParse(val, out _)) { Fail("指定伺服器需要 Place ID 和 GUID 格式的 JobId。", "A specific server needs a Place ID and a JobId in GUID format."); return; }
                break;
            case 2:
                if (!LinkParser.TryParse(val, out var link) || link == null) { Fail("看不懂這個連結,請貼私人伺服器連結或 roblox.com/share 分享連結。", "That link isn't recognized. Paste a private-server link or a roblox.com/share link."); return; }
                if (!string.IsNullOrEmpty(link.PlaceId)) pid = link.PlaceId;
                break;
            case 3:
                if (val.Length == 0) { Fail("請輸入好友的使用者名稱或 ID。", "Enter your friend's username or ID."); return; }
                break;
        }

        string gameName = "";
        if (pid.Length > 0)
        {
            gameName = GameCatalog.Cached(pid)?.Name ?? "";
            if (gameName.Length == 0) gameName = GameStore.Load().FirstOrDefault(g => g.PlaceId == pid)?.Name ?? "";
            if (gameName.Length == 0 && _existing != null && _existing.PlaceId == pid) gameName = _existing.GameName;
        }

        _result = new LaunchPreset
        {
            Id = _existing?.Id ?? Guid.NewGuid(),
            Name = name,
            AccountIds = chosen,
            JoinMode = _mode,
            PlaceId = pid,
            JoinValue = val,
            GameName = gameName,
            Arrange = _arrange.IsChecked == true,
            AutoReconnect = _reconnect.IsChecked == true,
            AntiIdle = _antiIdle.IsChecked == true,
            LastUsedUtc = _existing?.LastUsedUtc,
            ScheduleEnabled = sched,
            ScheduleTime = schedTime,
            ScheduleDays = schedDays,
            LastScheduledDate = sameSchedule ? _existing!.LastScheduledDate : "",
        };
        Close();
    }
}
