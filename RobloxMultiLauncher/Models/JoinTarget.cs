namespace RobloxMultiLauncher.Models;

public enum JoinKind { App, Game, GameJob, Private, Follow }

/// <summary>要加入的目標:只開 Roblox、某遊戲、指定伺服器、私人伺服器、跟隨玩家。</summary>
public record JoinTarget(JoinKind Kind, string PlaceId = "", string JobId = "", string LinkCode = "", long UserId = 0)
{
    private const string Base = "https://assetgame.roblox.com/game/PlaceLauncher.ashx";

    public static JoinTarget App => new(JoinKind.App);

    /// <summary>PlaceLauncher 網址;App 模式回傳 null。所有欄位在建立前都已驗證為數字 / GUID / 安全字元。</summary>
    public string? BuildLauncherUrl(string tracker) => Kind switch
    {
        JoinKind.Game => $"{Base}?request=RequestGame&browserTrackerId={tracker}&placeId={PlaceId}&isPlayTogetherGame=false",
        JoinKind.GameJob => $"{Base}?request=RequestGameJob&browserTrackerId={tracker}&placeId={PlaceId}&gameId={JobId}&isPlayTogetherGame=false",
        JoinKind.Private => $"{Base}?request=RequestPrivateGame&browserTrackerId={tracker}&placeId={PlaceId}&linkCode={LinkCode}",
        JoinKind.Follow => $"{Base}?request=RequestFollowUser&browserTrackerId={tracker}&userId={UserId}",
        _ => null,
    };

    public string Describe() => Kind switch
    {
        JoinKind.Game => $"遊戲 {PlaceId}",
        JoinKind.GameJob => $"遊戲 {PlaceId} 的指定伺服器",
        JoinKind.Private => $"私人伺服器(遊戲 {PlaceId})",
        JoinKind.Follow => $"跟隨玩家 {UserId}",
        _ => "只開啟 Roblox",
    };
}
