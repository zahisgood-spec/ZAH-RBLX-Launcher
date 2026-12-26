using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RobloxMultiLauncher.Models;

/// <summary>存檔用資料。Cookie 欄位是 DPAPI 加密後的 Base64,不是明文。</summary>
public class AccountData
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long UserId { get; set; }
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Note { get; set; } = "";
    public string Cookie { get; set; } = "";
    /// <summary>最近一次「啟動成功」的時間(UTC);從沒啟動過是 null。</summary>
    public DateTime? LastLaunchUtc { get; set; }
    /// <summary>分組名稱(空字串 = 未分組)。</summary>
    public string Group { get; set; } = "";
    /// <summary>主帳號:省資源模式不會動它。</summary>
    public bool IsMain { get; set; }
}

public class AccountVm : INotifyPropertyChanged
{
    private static readonly string[] Palette = { "#DBB876", "#DBBB80", "#FF7AB6", "#FFB84D", "#3DDC97", "#38C8E6" };

    public AccountData Data { get; }
    public AccountVm(AccountData d) => Data = d;

    public string Name => Data.Name;
    public string Note => Data.Note;
    public string GroupName => Data.Group ?? "";
    public string Title => string.IsNullOrWhiteSpace(Data.DisplayName) ? Data.Name : Data.DisplayName;
    public string Sub => (Data.IsMain ? "★ " : "") + "@" + Data.Name + (string.IsNullOrWhiteSpace(Data.Group) ? "" : "  ·  #" + Data.Group)
        + (string.IsNullOrWhiteSpace(Data.Note) ? "" : "  ·  " + Data.Note)
        + (Data.LastLaunchUtc is { } t ? "  ·  上次啟動 " + Ago(t) : "");

    public long LastLaunchTicks => Data.LastLaunchUtc?.Ticks ?? 0;

    private static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalSeconds < 0) span = TimeSpan.Zero;
        if (span.TotalMinutes < 1) return "剛剛";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} 分鐘前";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} 小時前";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays} 天前";
        return utc.ToLocalTime().ToString("yyyy/MM/dd");
    }
    // 用「文字元素」取第一個字,顯示名稱開頭是 emoji 時才不會被切成亂碼
    public string Initial => Title.Length > 0
        ? new System.Globalization.StringInfo(Title).SubstringByTextElements(0, 1).ToUpperInvariant()
        : "?";
    private Brush? _avatarBrush;
    public Brush AvatarBrush => _avatarBrush ??= MakeAvatarBrush();

    private Brush MakeAvatarBrush()
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Palette[Name.Sum(c => c) % Palette.Length]));
        b.Freeze();
        return b;
    }

    private ImageSource? _avatar;
    public ImageSource? Avatar => _avatar;

    public void SetAvatar(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(url);
            bi.DecodePixelWidth = 96;   // 頭像只顯示很小,縮小解碼省記憶體
            // 不要用 CacheOption.OnLoad:遠端圖片會在 EndInit 同步下載,啟動時多個頭像會卡住整個介面
            bi.EndInit();
            _avatar = bi;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Avatar)));
        }
        catch { }
    }

    /// <summary>名稱、顯示名稱更新後,通知畫面全部重讀。</summary>
    public void RefreshProfile()
    {
        _avatarBrush = null;   // 名稱可能變了,頭像底色要重算
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        // 即時排序依這幾個屬性排:明確通知一次,不要只靠「全部更新」
        foreach (var n in new[] { nameof(LastLaunchTicks), nameof(GroupName), nameof(Title) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    private int _pid;
    public int Pid { get => _pid; set { _pid = value; Refresh(); } }

    private bool _busy;
    public bool Busy { get => _busy; set { _busy = value; Refresh(); } }

    private string _progress = "";
    public string Progress { get => _progress; set { _progress = value; Refresh(); } }

    private int _cooldown;
    /// <summary>全域冷卻剩餘秒數(0 = 可以啟動)。</summary>
    public int Cooldown { get => _cooldown; set { _cooldown = value; Refresh(); } }

    private bool _guarded;
    /// <summary>正在被「自動重連 / 防閒置」守護。</summary>
    public bool Guarded { get => _guarded; set { if (_guarded == value) return; _guarded = value; Refresh(); } }

    public bool IsRunning => _pid != 0;
    public bool CanLaunch => !_busy && !IsRunning && _cooldown == 0;
    public string LaunchText => _cooldown > 0 ? $"{_cooldown} 秒" : "啟動";
    public string StatusText => _busy ? (_progress.Length > 0 ? _progress : "啟動中…") : IsRunning ? $"運行中 · PID {_pid}" + (_guarded ? " · 守護中" : "") : "待機";

    private void Refresh()
    {
        foreach (var n in new[] { nameof(Pid), nameof(Busy), nameof(IsRunning), nameof(CanLaunch), nameof(LaunchText), nameof(StatusText) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
