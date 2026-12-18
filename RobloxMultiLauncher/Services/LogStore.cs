using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

/// <summary>啟動紀錄。只記時間、帳號名稱與結果,不會寫入 Cookie 或票證。</summary>
public static class LogStore
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RobloxMultiLauncher", "launch.log");

    /// <summary>每寫入一筆紀錄就通知(控制台的即時終端機用)。可能在背景執行緒觸發。</summary>
    public static event Action<LogEntry>? Appended;

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    // 全域例外處理器可能在別的執行緒寫入,同時 LoadRecent 的截斷會重寫整個檔:讀寫都要排隊,不然會掉紀錄
    private static readonly object Gate = new();

    public static void Append(LogEntry e)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath,
                    $"{e.At.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}\t{e.Level}\t{Clean(e.Account)}\t{Clean(e.Message)}{Environment.NewLine}");
            }
        }
        catch { }
        try { Appended?.Invoke(e); } catch { }
    }

    /// <summary>清除所有紀錄(跟寫入共用同一把鎖,不會跟正在寫的紀錄打架)。</summary>
    public static void Clear()
    {
        try { lock (Gate) File.Delete(FilePath); } catch { }
    }

    /// <summary>讀最近 max 筆,新的在前。</summary>
    public static List<LogEntry> LoadRecent(int max)
    {
        var list = new List<LogEntry>();
        try
        {
            string[] lines;
            lock (Gate)
            {
                if (!File.Exists(FilePath)) return list;
                if (new FileInfo(FilePath).Length > 1_000_000) // 檔案太大就只留最後 500 行
                {
                    var keep = File.ReadLines(FilePath).TakeLast(500).ToList(); // 先讀完再寫,避免讀寫同一個檔案
                    File.WriteAllLines(FilePath, keep);
                }
                lines = File.ReadLines(FilePath).TakeLast(max).ToArray();
            }

            foreach (var line in lines)
            {
                var p = line.Split('\t', 4);
                if (p.Length < 4 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var at)) continue;
                list.Add(new LogEntry { At = at, Level = p[1], Account = p[2], Message = p[3] });
            }
        }
        catch { }
        list.Reverse();
        return list;
    }
}
