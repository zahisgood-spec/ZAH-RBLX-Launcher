using System.Diagnostics;

namespace RobloxMultiLauncher.Services;

public record ClientRow(int Pid, string Started, string MemoryMb);

public static class ClientProcessService
{
    private const string ProcessName = "RobloxPlayerBeta";

    public static List<ClientRow> List()
    {
        var rows = new List<ClientRow>();
        foreach (var p in Process.GetProcessesByName(ProcessName))
        {
            string started = "-";
            try { started = p.StartTime.ToString("HH:mm:ss"); } catch { }
            rows.Add(new ClientRow(p.Id, started, $"{p.WorkingSet64 / 1024 / 1024} MB"));
            p.Dispose();
        }
        return rows;
    }

    /// <summary>等待出現一個「不在 before 裡」的新客戶端,回傳其 PID;逾時回傳 0。</summary>
    public static async Task<int> WaitNewAsync(HashSet<int> before, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < end)
        {
            foreach (var r in List())
                if (!before.Contains(r.Pid)) return r.Pid;
            await Task.Delay(500);
        }
        return 0;
    }

    /// <summary>
    /// 觀察客戶端一段時間:中途關閉,或視窗標題像錯誤視窗(例如「驗證失敗」),就視為失敗並關掉它。
    /// </summary>
    public static async Task<bool> StaysHealthyAsync(int pid, TimeSpan duration)
    {
        var end = DateTime.UtcNow + duration;
        string[] bad = { "失敗", "錯誤", "Error", "Failed" };
        while (DateTime.UtcNow < end)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.HasExited) return false;
                string title = p.MainWindowTitle ?? "";
                if (bad.Any(b => title.Contains(b, StringComparison.OrdinalIgnoreCase)))
                {
                    try { p.Kill(); } catch { }
                    return false;
                }
            }
            catch { return false; }
            await Task.Delay(500);
        }
        return true;
    }

    public static void Kill(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            // PID 在客戶端關閉後可能被別的程式重用:不是 Roblox 客戶端就不要動它
            if (!p.ProcessName.Equals(ProcessName, StringComparison.OrdinalIgnoreCase)) return;
            p.Kill();
        }
        catch { }
    }

    public static void KillAll()
    {
        foreach (var p in Process.GetProcessesByName(ProcessName))
        {
            try { p.Kill(); } catch { }
            p.Dispose();
        }
    }
}
