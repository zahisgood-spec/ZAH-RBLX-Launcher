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
        new("3.0.0", "2026-12-26", "3.0 大更新", "Version 3.0", new[]
        {
            New("新增掛機省資源模式:非主帳號的客戶端會縮小、降低優先權、定期清理記憶體。右鍵帳號可設定主帳號。",
                "New eco mode: non-main clients are minimized, lowered in priority and trimmed periodically. Right-click to set a main account."),
            New("帳號可以拖曳排序,「全部啟動」會照這個順序。(排序需為預設)",
                "Drag accounts to reorder them; Launch All follows that order (default sorting only)."),
            New("新增「人少伺服器」開關:自動配對時改挑人少、塞得下所有帳號的公開伺服器。",
                "New Quiet server switch: auto-match launches pick a low-population server that fits all your accounts."),
            New("可以記住每個帳號的視窗位置與大小,排列時放回原位;右鍵按鈕可清除。",
                "Window position and size can be saved per account and restored when arranging; right-click the button to clear."),
        }),
        new("2.8.1", "2026-12-26", "啟動與搜尋修正", "Launch & search fixes", new[]
        {
            Fix("探索遊戲選帳號:不再預設全部勾選,點哪個帳號就用哪個。",
                "Explore: accounts are no longer all pre-selected, so the one you click is the one that joins."),
            Fix("修正選了帳號卻開成別的帳號的問題。",
                "Fixed launches opening a different account from the one selected."),
            Up("啟動前會先核對登入資料是否屬於所選帳號。",
               "Before launching, the app checks that the saved login belongs to the selected account."),
            Fix("探索遊戲搜尋遇到暫時性錯誤會自動重試,失敗時顯示原因。",
                "Game search retries temporary errors and shows why it failed."),
            Fix("下載更新停住時會自動重試,並從中斷處接著下載。",
                "A stalled update download now retries and resumes where it stopped."),
        }),
        new("2.8.0", "2026-12-21", "聖誕節大更新", "Christmas update", new[]
        {
            New("新增「聖誕節」主題:聖誕紅為主,搭配松樹綠與金色。更新後會自動套用一次,可以隨時在主題頁換回。",
                "New Christmas theme: holly red with pine green and gold. Applied once after updating; switch back any time on the Themes page."),
            New("聖誕主題下會飄雪、頂端有閃爍彩燈,左下角有聖誕樹、禮物、會眨眼揮手的雪人和倒數祝福牌。活動到 2027/1/15,之後自動換回原本的主題。",
                "The Christmas theme adds falling snow, twinkling lights, a tree, presents, a blinking, waving snowman and a countdown greeting. Runs until January 15, 2027, then your previous theme returns."),
            New("聖誕限定開場動畫:彩燈點亮、雪橇飛過、雪人和聖誕樹升起、金色星星與祝福語。使用聖誕主題時自動播放。",
                "A Christmas-only intro: lights, a flying sleigh, a rising snowman and tree, gold stars and a greeting. Plays with the Christmas theme."),
            New("聖誕專屬音效:按鈕、提示、啟動、開場和背景音樂都換成鈴鐺與雪橇鈴風格,換回其他主題就恢復原音效。",
                "Christmas sounds: buttons, alerts, launch, intro and background music get bells and sleigh bells. Other themes keep the original sounds."),
        }),
        new("2.7.0", "2026-12-20", "意見箱", "Feedback box", new[]
        {
            New("主畫面右下角(音效按鈕旁)新增「意見箱」按鈕:點一下就會打開意見頁面,告訴我你的想法或回報問題。",
                "New Feedback button at the bottom-right of the main window, next to Sound: one click opens the feedback page so you can share ideas or report a problem."),
        }),
        new("2.6.0", "2026-12-20", "掉線通知、定時啟動、使用統計", "Drop alerts, scheduled launch & usage stats", new[]
        {
            New("新增「掉線通知」:客戶端不是在本軟體關掉就消失了,會記一次掉線並通知你。多開器在背景或縮小時,螢幕右下角會跳出桌面通知(點一下回到多開器)並閃爍工作列;自動重連成功或放棄也會通知。設定頁可以關閉。",
                "New drop alerts: when a client disappears without being closed in the app, it's logged as a drop and you're notified. While the launcher is in the background or minimized, a popup appears at the bottom-right of the screen (click it to come back) and the taskbar icon flashes. Auto-reconnect success or failure is announced too. Can be turned off in Settings."),
            New("啟動組合新增「定時啟動」:選每天幾點、哪幾天,多開器開著、時間到了就自動啟動這個組合;剛好忙碌時 15 分鐘內仍會補啟動,錯過會通知你。多開器沒開就不會啟動。",
                "Launch presets can now start on a schedule: pick a time and the days, and while the launcher is open the preset starts by itself. If the launcher was busy it still catches up within 15 minutes, and tells you when one is missed. Nothing starts while the launcher is closed."),
            New("新增「使用統計」(紀錄頁、設定頁或 Ctrl+K 開啟):今天 / 7 天 / 30 天 / 全部的遊玩時數、客戶端次數、掉線與重連次數,每個帳號與遊戲的排行,以及最近 14 天的每日時數圖。資料只存在這台電腦,最多保留 120 天。",
                "New usage statistics (open from the Log page, Settings or Ctrl+K): play time, sessions, drops and reconnects for today / 7 days / 30 days / all time, per-account and per-game rankings, and a 14-day daily chart. Stored only on this PC for up to 120 days."),
        }),
        new("2.5.0", "2026-12-19", "自動重連與防閒置", "Auto-reconnect & anti-idle", new[]
        {
            New("啟動組合新增「掉線自動重連」:用組合開的客戶端掉線或消失後,自動用同樣的方式重新加入,最多 5 次,連續失敗會停止並通知你。",
                "Launch presets can now auto-reconnect: if a client started from a preset drops or disappears, it rejoins the same way (up to 5 tries) and stops with a notice if it keeps failing."),
            New("新增「防閒置」:約每 12 分鐘把視窗切到前景、按一下空白鍵再切回去,避免被 Roblox 的 20 分鐘閒置踢掉;你正在操作電腦時會先等一下。",
                "New anti-idle: about every 12 minutes the window is brought forward, Space is tapped and focus is restored, so the 20-minute idle kick doesn't happen. It waits while you're using the PC."),
            New("主畫面右下角(狀態列最右邊)新增「防閒置」總開關:打開後,所有運行中的客戶端約每 12 分鐘跳一下,不需要先建立組合;開關狀態會記住。工具箱和帳號右鍵選單也有「測試防閒置」可以立刻試一次。",
                "New anti-idle master switch at the bottom-right of the main window: when on, every running client jumps about every 12 minutes, no preset needed, and the state is remembered. Tools and the account right-click menu also have a Test anti-idle option."),
            New("被守護的帳號會顯示「守護中」;在本軟體按「關閉」、刪除帳號,或 Ctrl+K 選「停止自動重連與防閒置」就會解除。",
                "Guarded accounts show a \"guarded\" tag. Closing a client in the app, deleting the account, or choosing \"Stop auto-reconnect & anti-idle\" in Ctrl+K lifts the guard."),
        }),
        new("2.4.0", "2026-12-19", "啟動組合", "Launch presets", new[]
        {
            New("新增「啟動組合」:把帳號、遊戲、進入方式存成一組,之後一鍵啟動。主畫面上方的清單按鈕、或 Ctrl+K 都能開啟。",
                "New launch presets: save accounts, game and join mode as a set and launch it in one click. Open it from the list button on the main screen or with Ctrl+K."),
            New("每個組合可以自己決定啟動完成後要不要排列視窗,支援自動配對、指定伺服器、私人伺服器、跟隨好友。",
                "Each preset decides whether to tile the windows afterwards, and supports auto-match, specific server, private server and follow-a-friend."),
            Up("組合只記帳號的編號,不含登入憑證;帳號被刪掉時,組合會自動略過它。",
               "Presets only remember account IDs, never login credentials, and skip accounts you have deleted."),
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
