namespace RobloxMultiLauncher.Models;

/// <summary>
/// 啟動組合:把「哪些帳號 + 哪個遊戲 + 進入方式 + 是否排列視窗」存成一組,之後一鍵啟動。
/// 只存帳號的 Id(不含 Cookie),帳號被刪掉時組合會自動略過它。
/// </summary>
public class LaunchPreset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public List<Guid> AccountIds { get; set; } = new();

    /// <summary>進入方式:0 自動配對 · 1 指定伺服器 · 2 私人伺服器 · 3 跟隨好友(與主畫面的順序一致)。</summary>
    public int JoinMode { get; set; }
    public string PlaceId { get; set; } = "";
    /// <summary>JobId、私人伺服器連結、或好友名稱 / ID,依 JoinMode 而定。</summary>
    public string JoinValue { get; set; } = "";
    /// <summary>顯示用的遊戲名稱(查得到才有)。</summary>
    public string GameName { get; set; } = "";

    /// <summary>啟動完成後是否排列視窗。</summary>
    public bool Arrange { get; set; } = true;
    /// <summary>用這個組合啟動的客戶端掉線 / 關閉後,自動重新加入。</summary>
    public bool AutoReconnect { get; set; }
    /// <summary>約每 12 分鐘送一次防閒置動作,避免被 Roblox 的 20 分鐘閒置踢掉。</summary>
    public bool AntiIdle { get; set; }
    public DateTime? LastUsedUtc { get; set; }

    /// <summary>定時啟動:多開器開著、時間到了就自動啟動這個組合。時間用本機時區。</summary>
    public bool ScheduleEnabled { get; set; }
    /// <summary>每天幾點啟動,格式 HH:mm(24 小時制)。</summary>
    public string ScheduleTime { get; set; } = "20:00";
    /// <summary>哪幾天要啟動,bit 0 = 週日 … bit 6 = 週六;預設每天。</summary>
    public int ScheduleDays { get; set; } = 0x7F;
    /// <summary>最近一次定時啟動觸發的日期(yyyy-MM-dd),避免同一天重複啟動。</summary>
    public string LastScheduledDate { get; set; } = "";
}
