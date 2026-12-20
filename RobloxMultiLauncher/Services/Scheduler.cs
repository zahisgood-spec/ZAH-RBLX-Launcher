using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 定時啟動的時間計算。時間一律用本機時區;只有多開器開著才會觸發。
/// 到點後 <see cref="Grace"/> 內(例如多開器剛好忙碌、或剛開啟軟體)仍會補啟動,超過就算錯過。
/// </summary>
public static class Scheduler
{
    public const int AllDays = 0x7F;
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(15);

    private static readonly string[] ZhDays = { "日", "一", "二", "三", "四", "五", "六" };
    private static readonly string[] EnDays = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };

    public static string DayLabel(int dayOfWeek) => Loc.IsEn ? EnDays[dayOfWeek % 7] : ZhDays[dayOfWeek % 7];

    public static bool TryParseTime(string? s, out TimeSpan t)
    {
        t = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var parts = s.Trim().Replace('：', ':').Split(':');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out int h) || !int.TryParse(parts[1], out int m)) return false;
        if (h < 0 || h > 23 || m < 0 || m > 59) return false;
        t = new TimeSpan(h, m, 0);
        return true;
    }

    public static string FormatTime(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";

    public static bool OnDay(int mask, DayOfWeek d) => (mask & (1 << (int)d)) != 0;

    /// <summary>讀檔後把欄位拉回合理值(手動改 presets.json 才會超出)。</summary>
    public static void Normalize(LaunchPreset p)
    {
        p.LastScheduledDate ??= "";
        p.ScheduleDays &= AllDays;
        if (p.ScheduleDays == 0) p.ScheduleDays = AllDays;
        if (TryParseTime(p.ScheduleTime, out var t)) p.ScheduleTime = FormatTime(t);
        else { p.ScheduleTime = "20:00"; p.ScheduleEnabled = false; }
    }

    /// <summary>這個組合今天的觸發時間;沒開定時、時間不對、或今天不在選的日子就回傳 null。</summary>
    public static DateTime? DueToday(LaunchPreset p, DateTime now)
    {
        if (!p.ScheduleEnabled || !TryParseTime(p.ScheduleTime, out var t)) return null;
        if (!OnDay(p.ScheduleDays, now.DayOfWeek)) return null;
        return now.Date + t;
    }

    /// <summary>下一次要啟動的時間(顯示用);今天已觸發過、或已經錯過就找下一個符合的日子。</summary>
    public static DateTime? NextRun(LaunchPreset p, DateTime now)
    {
        if (!p.ScheduleEnabled || !TryParseTime(p.ScheduleTime, out var t)) return null;
        string today = now.ToString("yyyy-MM-dd");
        for (int i = 0; i < 8; i++)
        {
            var day = now.Date.AddDays(i);
            if (!OnDay(p.ScheduleDays, day.DayOfWeek)) continue;
            var at = day + t;
            if (i == 0 && (p.LastScheduledDate == today || at + Grace < now)) continue;
            return at;
        }
        return null;
    }

    /// <summary>簡短描述,例如「每天 20:00」「週一、三、五 20:00」。沒開定時回傳空字串。</summary>
    public static string Summary(LaunchPreset p)
    {
        if (!p.ScheduleEnabled) return "";
        string time = TryParseTime(p.ScheduleTime, out var t) ? FormatTime(t) : p.ScheduleTime;
        int mask = p.ScheduleDays & AllDays;
        string days;
        if (mask == AllDays || mask == 0) days = Loc.IsEn ? "Daily" : "每天";
        else if (mask == 0b0111110) days = Loc.IsEn ? "Weekdays" : "週一至五";
        else if (mask == 0b1000001) days = Loc.IsEn ? "Weekends" : "週末";
        else
        {
            var picked = Enumerable.Range(0, 7).Where(i => (mask & (1 << i)) != 0).Select(DayLabel);
            days = Loc.IsEn ? string.Join("/", picked) : "週" + string.Join("、", picked);
        }
        return $"{days} {time}";
    }
}
