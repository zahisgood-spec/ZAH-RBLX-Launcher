namespace RobloxMultiLauncher.Models;

/// <summary>從 Roblox 公開 API 查到的遊戲資訊(只存在記憶體,不寫檔)。</summary>
public class GameInfo
{
    public string PlaceId { get; set; } = "";
    public long UniverseId { get; set; }
    public string Name { get; set; } = "";
    public long Playing { get; set; }
    public long Up { get; set; }
    public long Down { get; set; }
    public string? ThumbUrl { get; set; }
    public string? IconUrl { get; set; }
}
