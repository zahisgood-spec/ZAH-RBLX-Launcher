namespace RobloxMultiLauncher.Models;

/// <summary>最近遊玩紀錄:成功啟動過的遊戲。</summary>
public class RecentGame
{
    public string PlaceId { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime LastPlayedUtc { get; set; } = DateTime.UtcNow;
}
