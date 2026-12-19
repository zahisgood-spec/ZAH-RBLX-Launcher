namespace RobloxMultiLauncher.Services;

public enum ChangeKind { New, Improve, Fix }

/// <summary>一條更新內容。中英文各寫一份,視窗會依目前語言顯示。</summary>
public sealed record Change(ChangeKind Kind, string Zh, string En);

/// <summary>一個版本的更新紀錄。</summary>
public sealed record Release(string Version, string Date, string TitleZh, string TitleEn, Change[] Items);

/// <summary>
/// 更新日誌。
/// 【每次發新版只要做一件事】:在下面 All 的「最前面」加一筆新的 Release。
/// 使用者更新後第一次開啟,就會自動跳出「這次更新了什麼」(只列出他還沒看過的版本);
/// 設定頁的「更新日誌」、以及點主畫面左上角的版本號,可以隨時重看全部。
/// </summary>
public static class Changelog
{
    private static Change New(string zh, string en) => new(ChangeKind.New, zh, en);
    private static Change Up(string zh, string en) => new(ChangeKind.Improve, zh, en);
    private static Change Fix(string zh, string en) => new(ChangeKind.Fix, zh, en);

    /// <summary>由新到舊。</summary>
    public static readonly Release[] All =
    {
        new("2.3.0", "2026-12-19", "更新日誌", "更新日誌", new[]
{
    New("更新日誌", "更新日誌"),
    Fix("修正卡頓的bug", "修正卡頓的bug"),
}),
        new("2.3.0", "2026-12-19", "主題大升級與更新日誌", "Theme overhaul & changelog", new[]
        {
            New("16 套主題各有專屬背景動態:金塵、霓虹雨、水母、櫻花雨、數字雨、餘燼、極光、螢火蟲、咖啡蒸氣⋯⋯",
                "Every one of the 16 themes now has its own animated backdrop: gold dust, neon rain, jellyfish, sakura petals, code rain, embers, aurora, fireflies, coffee steam…"),
            New("滑鼠互動:游標有光暈與火花,飄動的粒子會被輕輕推開。",
                "Mouse interaction: a glow and sparks follow the cursor, and drifting particles are gently pushed away."),
            New("切換主題時,從畫面中心擴散出光環,動態柔和淡入。",
                "Switching themes sends a ripple out from the center, and the new backdrop fades in."),
            Up("背景加入滑鼠視差、遠景光暈與四周暗角,畫面更有景深。",
               "The backdrop gains mouse parallax, distant glows and a soft vignette for more depth."),
            New("新增「更新日誌」:每次更新後第一次開啟會告訴你這次改了什麼;設定頁或點左上角版本號隨時可重看。",
                "New changelog: after each update you'll see what changed on first launch. Reopen it anytime from Settings or by clicking the version number."),
        }),
    };

    public static Release Latest => All[0];

    private static Version Ver(string s) => Version.TryParse(s, out var v) ? v : new Version(0, 0, 0);

    /// <summary>使用者還沒看過的版本(新的在前)。</summary>
    public static List<Release> Unseen()
    {
        var seen = Ver(UiSettings.Current.ChangelogSeen);
        return All.Where(r => Ver(r.Version) > seen).ToList();
    }

    /// <summary>記下「看到哪一版了」。</summary>
    public static void MarkSeen()
    {
        if (UiSettings.Current.ChangelogSeen == Latest.Version) return;
        UiSettings.Current.ChangelogSeen = Latest.Version;
        UiSettings.Save();
    }
}
