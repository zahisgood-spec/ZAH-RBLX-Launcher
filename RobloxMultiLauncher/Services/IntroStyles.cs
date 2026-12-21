using System.Windows.Media;

namespace RobloxMultiLauncher.Services;

/// <summary>一種開場風格的配色與標題演出方式。時間軸一律跟 intro.wav 對齊:0.85 秒衝擊。</summary>
internal sealed record IntroLook(
    string Id, Color Accent, Color Accent2, Color[] Sparks,
    Color TitleA, Color TitleB, Color DustA, Color DustB, string TitleMode)
{
    public bool IsClassic => Id == "classic";
}

internal static class IntroStyles
{
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly IntroLook[] All =
    {
        // 經典:維持原本的樣子(不套用任何配色)
        new("classic", C("#B45CFF"), C("#F8E7D2"),
            new[] { C("#B45CFF"), C("#F8E7D2"), C("#FB5C74"), Colors.White },
            C("#FFB3BE"), C("#FFD1D9"), C("#B45CFF"), C("#F8E7D2"), "drop"),
        // 躍遷:星線從中心往外射出,撞擊時白閃
        new("warp", C("#4FC3FF"), C("#BFE9FF"),
            new[] { C("#4FC3FF"), C("#BFE9FF"), C("#9FE3FF"), Colors.White },
            C("#9FE3FF"), C("#FFFFFF"), C("#4FC3FF"), C("#BFE9FF"), "zoom"),
        // 故障:RGB 色塊與掃描線閃爍,標題字元抖動
        new("glitch", C("#FF2E97"), C("#00E5FF"),
            new[] { C("#FF2E97"), C("#00E5FF"), Colors.White },
            C("#00E5FF"), C("#FF7AC0"), C("#FF2E97"), C("#00E5FF"), "glitch"),
        // 數位雨:綠色字元雨環繞 logo,標題像打字機逐字出現
        new("rain", C("#3DDC97"), C("#B6FFD9"),
            new[] { C("#3DDC97"), C("#B6FFD9"), Colors.White },
            C("#3DDC97"), C("#D6FFEA"), C("#3DDC97"), C("#B6FFD9"), "type"),
        // 聚能:金色粒子螺旋匯聚到 logo,標題從下方升起
        new("converge", C("#FFB84D"), C("#FFE2A8"),
            new[] { C("#FFB84D"), C("#FFE2A8"), Colors.White, C("#FF8A3D") },
            C("#FFD9A0"), C("#FFF2D6"), C("#FFB84D"), C("#FFE2A8"), "rise"),
        // 聖誕節限定:彩燈、雪橇、雪人(只在聖誕主題出現)
        new("xmas", C("#D7263D"), C("#FFE3A3"),
            new[] { C("#D7263D"), C("#2FA862"), C("#F4C542"), Colors.White },
            C("#FF6B6B"), C("#FFE3A3"), C("#FFFFFF"), C("#F4C542"), "rise"),
    };

    public static readonly string[] Ids = All.Select(x => x.Id).ToArray();

    /// <summary>依設定挑一種:固定風格就用它;「隨機」則不會連續兩次一樣。</summary>
    public static IntroLook Pick()
    {
        var s = UiSettings.Current;
        if (Themes.Current.Id == "xmas") return All.First(x => x.Id == "xmas");   // 聖誕期間固定用聖誕開場
        if (s.IntroStyle == "theme")   // 跟隨主題:用目前主題搭配的開場風格
        {
            var match = All.FirstOrDefault(x => x.Id == Themes.Current.Intro);
            if (match != null) return match;
        }
        var fixedOne = All.FirstOrDefault(x => x.Id == s.IntroStyle);
        if (fixedOne != null) return fixedOne;
        var pool = All.Where(x => x.Id != s.LastIntro && x.Id != "xmas").ToArray();
        var pick = pool[Random.Shared.Next(pool.Length)];
        s.LastIntro = pick.Id;
        UiSettings.Save();
        return pick;
    }
}
