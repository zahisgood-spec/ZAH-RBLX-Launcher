using System.Text.Json;
using System.Text.Json.Serialization;

namespace RobloxMultiLauncher.Services;

/// <summary>一次客戶端從啟動到結束的紀錄。只存帳號顯示名稱與遊戲,不含任何登入憑證。</summary>
public sealed class SessionRecord
{
    public Guid AccountId { get; set; }
    public string Account { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public string Game { get; set; } = "";
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    /// <summary>closed = 在本軟體關閉 · dropped = 自己消失(掉線 / 被踢 / 手動關視窗) · app = 多開器關閉時還在跑 · live = 目前還在跑(只用在畫面,不會存檔)</summary>
    public string End { get; set; } = "";

    [JsonIgnore] public double Hours => Math.Max(0, (EndUtc - StartUtc).TotalHours);
}

/// <summary>統計用的事件:掉線、重連結果、啟動失敗、定時啟動。</summary>
public sealed class StatEvent
{
    public DateTime AtUtc { get; set; }
    /// <summary>drop · reconnect_ok · reconnect_fail · launch_fail · scheduled · scheduled_fail · scheduled_missed</summary>
    public string Kind { get; set; } = "";
    public string Account { get; set; } = "";
    public string Detail { get; set; } = "";
}

public sealed class StatsData
{
    public List<SessionRecord> Sessions { get; set; } = new();
    public List<StatEvent> Events { get; set; } = new();
}

/// <summary>使用統計的存檔(%AppData%\RobloxMultiLauncher\stats.json),只留最近 120 天。</summary>
public static class StatsStore
{
    private const int MaxSessions = 5000, MaxEvents = 5000;
    private static readonly TimeSpan Keep = TimeSpan.FromDays(120);
    private static readonly object Gate = new();
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RobloxMultiLauncher", "stats.json");

    private static StatsData? _data;
    private static bool _readFailed;   // 讀檔被鎖住時不存檔,免得把舊資料蓋成空的

    private static StatsData Data()
    {
        if (_data != null) return _data;
        _data = new();
        try
        {
            if (File.Exists(FilePath))
            {
                if (!AtomicFile.TryReadAllText(FilePath, out var text)) { _readFailed = true; return _data; }
                _data = JsonSerializer.Deserialize<StatsData>(text) ?? new();
                _data.Sessions ??= new();
                _data.Events ??= new();
            }
        }
        catch (JsonException) { AtomicFile.BackupCorrupt(FilePath); _data = new(); }
        catch { _readFailed = true; _data = new(); }
        return _data;
    }

    public static void AddSession(SessionRecord s)
    {
        if (s.EndUtc - s.StartUtc < TimeSpan.FromSeconds(5)) return;   // 太短的不算
        lock (Gate)
        {
            var d = Data();
            d.Sessions.Add(s);
            Trim(d);
            SaveUnlocked(d);
        }
    }

    public static void AddEvent(string kind, string account, string detail = "")
    {
        lock (Gate)
        {
            var d = Data();
            d.Events.Add(new StatEvent { AtUtc = DateTime.UtcNow, Kind = kind, Account = account ?? "", Detail = detail ?? "" });
            Trim(d);
            SaveUnlocked(d);
        }
    }

    /// <summary>目前所有資料的複本(給統計視窗用)。</summary>
    public static (List<SessionRecord> Sessions, List<StatEvent> Events) Snapshot()
    {
        lock (Gate)
        {
            var d = Data();
            return (new List<SessionRecord>(d.Sessions), new List<StatEvent>(d.Events));
        }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            _data = new();
            _readFailed = false;
            try { File.Delete(FilePath); } catch { }
        }
    }

    private static void Trim(StatsData d)
    {
        var cut = DateTime.UtcNow - Keep;
        d.Sessions.RemoveAll(x => x.EndUtc < cut);
        d.Events.RemoveAll(x => x.AtUtc < cut);
        if (d.Sessions.Count > MaxSessions) d.Sessions.RemoveRange(0, d.Sessions.Count - MaxSessions);
        if (d.Events.Count > MaxEvents) d.Events.RemoveRange(0, d.Events.Count - MaxEvents);
    }

    private static void SaveUnlocked(StatsData d)
    {
        if (_readFailed) return;
        try { AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(d)); } catch { }
    }
}
