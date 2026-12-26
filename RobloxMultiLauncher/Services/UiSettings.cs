using System.Text.Json;

namespace RobloxMultiLauncher.Services;

/// <summary>介面偏好(視窗置頂),存在 %AppData%\RobloxMultiLauncher\ui.json。</summary>
public sealed class UiSettings
{
    public bool MainTopmost { get; set; } = true;
    public bool ToolsTopmost { get; set; } = true;

    // ---- 一般設定 ----
    /// <summary>介面語言:"zh" = 繁體中文,"en" = English。</summary>
    public string Language { get; set; } = "zh";
    /// <summary>開啟軟體時是否播放開場動畫(含開場音)。</summary>
    public bool IntroEnabled { get; set; } = true;
    /// <summary>開場動畫風格:"random" = 每次隨機(不連續重複),"theme" = 跟隨目前主題,或固定 "classic" / "warp" / "glitch" / "rain" / "converge"。</summary>
    public string IntroStyle { get; set; } = "random";
    /// <summary>介面主題 id(見 Themes.All),預設 "gold" = 經典金。</summary>
    public string Theme { get; set; } = "gold";

    /// <summary>聖誕更新只自動換一次主題,之後尊重使用者自己的選擇。</summary>
    public bool XmasApplied { get; set; }

    /// <summary>套用聖誕主題前使用者選的主題,過季後換回來。</summary>
    public string XmasPrevTheme { get; set; } = "gold";
    /// <summary>上一次隨機出現的風格,避免連續兩次一樣。</summary>
    public string LastIntro { get; set; } = "";
    /// <summary>每啟動成功一個帳號,要等這麼多秒才開下一個。</summary>
    public int CooldownSeconds { get; set; } = 25;
    /// <summary>啟動失敗時,每個帳號最多嘗試幾次。</summary>
    public int MaxAttempts { get; set; } = 4;
    /// <summary>啟動後自動排列 Roblox 視窗。</summary>
    public bool AutoArrange { get; set; } = true;
    /// <summary>右下角「防閒置」總開關:開啟後,所有運行中的客戶端約每 12 分鐘跳一下,避免被 20 分鐘閒置踢掉。</summary>
    public bool AntiIdleAll { get; set; } = false;
    /// <summary>掛機省資源模式。</summary>
    public bool EcoMode { get; set; }
    /// <summary>自動配對時改挑人少的伺服器。</summary>
    public bool SmartServer { get; set; }
    /// <summary>帳號 Id → 視窗 [x, y, 寬, 高]。</summary>
    public Dictionary<string, int[]> WindowLayout { get; set; } = new();
    /// <summary>掉線與定時啟動通知的總開關(客戶端意外消失、重連結果、定時啟動開始 / 結果)。</summary>
    public bool NotifyEnabled { get; set; } = true;
    /// <summary>多開器在背景或縮小時,是否在螢幕右下角跳出桌面通知(關閉的話只會閃爍工作列)。</summary>
    public bool NotifyDesktop { get; set; } = true;
    /// <summary>自動檢查 GitHub 是否有新版本,有就跳通知。</summary>
    public bool AutoCheckUpdate { get; set; } = true;

    // ---- 音效與音樂 ----
    public bool BgmOn { get; set; } = true;
    public bool SfxOn { get; set; } = true;
    public double MasterVolume { get; set; } = 1.0;
    /// <summary>設定檔版本,用來做一次性的升級。</summary>
    public int SettingsVersion { get; set; }
    public double BgmVolume { get; set; } = 0.55;
    public double SfxVolume { get; set; } = 0.85;
    /// <summary>離開本軟體(切到遊戲或其他視窗)時,背景音樂自動淡出,回來再淡入。</summary>
    public bool QuietWhenInactive { get; set; } = true;
    /// <summary>是否已顯示過「音效設定在這裡」的首次提示。</summary>
    public bool AudioHintShown { get; set; } = false;

    /// <summary>是否已顯示過歡迎畫面與教學(只有第一次使用才會出現)。</summary>
    public bool WelcomeShown { get; set; } = false;

    /// <summary>更新日誌已經看到哪一版(用來判斷更新後要不要跳「這次更新了什麼」)。</summary>
    public string ChangelogSeen { get; set; } = "";

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RobloxMultiLauncher", "ui.json");

    public static UiSettings Current { get; } = Load();

    private static UiSettings Load()
    {
        UiSettings? s = null;
        try
        {
            if (File.Exists(FilePath) && AtomicFile.TryReadAllText(FilePath, out var text))
                s = JsonSerializer.Deserialize<UiSettings>(text);
        }
        catch (JsonException) { AtomicFile.BackupCorrupt(FilePath); }   // 只有內容真的壞掉才備份;被鎖住就先用預設值
        catch { }
        s ??= new();

        // v2:主音量預設改為最大。舊使用者升級後套用一次,之後自己調的值會保留
        if (s.SettingsVersion < 2)
        {
            s.MasterVolume = 1.0;
            s.SettingsVersion = 2;
        }
        // 全新安裝:沒有「上一版」可比,不要跳更新內容(歡迎畫面會先出現)
        if (!s.WelcomeShown && string.IsNullOrEmpty(s.ChangelogSeen)) s.ChangelogSeen = Changelog.Latest.Version;
        if (!s.XmasApplied && Season.Active) { s.XmasPrevTheme = s.Theme; s.Theme = "xmas"; s.XmasApplied = true; }
        if (!Season.Active && s.Theme == "xmas") s.Theme = s.XmasPrevTheme;
        s.Normalize();
        return s;
    }

    /// <summary>
    /// 載入時把值拉回合理範圍(手動改 ui.json 才會超出)。
    /// 冷卻秒數的範圍要跟主視窗實際使用的一致(5–120),否則「啟動選擇」視窗顯示的秒數會跟實際不同。
    /// </summary>
    private void Normalize()
    {
        CooldownSeconds = Math.Clamp(CooldownSeconds, MinCooldown, MaxCooldown);
        MaxAttempts = Math.Clamp(MaxAttempts, 1, 8);
        if (IntroStyle != "random" && IntroStyle != "theme" && !IntroStyles.Ids.Contains(IntroStyle)) IntroStyle = "random";
        if (!Themes.All.Any(t => t.Id == Theme)) Theme = "gold";
        LastIntro ??= "";
        MasterVolume = Clamp01(MasterVolume, 1.0);
        BgmVolume = Clamp01(BgmVolume, 0.55);
        SfxVolume = Clamp01(SfxVolume, 0.85);
        Language = string.Equals(Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
    }

    public const int MinCooldown = 5, MaxCooldown = 120;

    private static double Clamp01(double v, double fallback) =>
        double.IsNaN(v) || double.IsInfinity(v) ? fallback : Math.Clamp(v, 0, 1);

    public static void Save()
    {
        try
        {
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private static System.Windows.Threading.DispatcherTimer? _saveTimer;

    /// <summary>拖動滑桿這種會連續觸發的設定:停下來 0.4 秒後才存一次,不要每一格都寫硬碟。</summary>
    public static void SaveSoon()
    {
        _saveTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick -= OnSaveTimer;
        _saveTimer.Tick += OnSaveTimer;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private static void OnSaveTimer(object? s, EventArgs e) { _saveTimer?.Stop(); Save(); }

    /// <summary>關閉程式前呼叫:還沒存的設定馬上存掉。</summary>
    public static void Flush()
    {
        if (_saveTimer is { IsEnabled: true }) { _saveTimer.Stop(); Save(); }
    }
}
