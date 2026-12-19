using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RobloxMultiLauncher.Services;

/// <summary>對運行中的 Roblox 客戶端做的輔助操作。只呼叫標準 Windows API(跟工作管理員同等級),不碰遊戲記憶體。</summary>
public static class ClientToolsService
{
    [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(IntPtr hProcess);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);

    private const string ProcessName = "RobloxPlayerBeta";
    private const int SW_MINIMIZE = 6, SW_RESTORE = 9;

    public readonly record struct CleanResult(bool Blocked, int Files, long Bytes);

    public static int Count()
    {
        var ps = Process.GetProcessesByName(ProcessName);
        int n = ps.Length;
        foreach (var p in ps) p.Dispose();
        return n;
    }

    public static (int Ok, int Total) SetPriority(ProcessPriorityClass priority)
    {
        int ok = 0, total = 0;
        foreach (var p in Process.GetProcessesByName(ProcessName))
        {
            total++;
            try { p.PriorityClass = priority; ok++; } catch { }
            finally { p.Dispose(); }
        }
        return (ok, total);
    }

    public static (int Ok, int Total, long FreedMb) TrimMemory()
    {
        int ok = 0, total = 0;
        long freed = 0;
        foreach (var p in Process.GetProcessesByName(ProcessName))
        {
            total++;
            try
            {
                long before = p.WorkingSet64;
                if (EmptyWorkingSet(p.Handle))
                {
                    p.Refresh();
                    freed += Math.Max(0, before - p.WorkingSet64);
                    ok++;
                }
            }
            catch { }
            finally { p.Dispose(); }
        }
        return (ok, total, freed / 1024 / 1024);
    }

    public static (int Ok, int Total) ShowAll(bool minimize)
    {
        int ok = 0, total = 0;
        foreach (var p in Process.GetProcessesByName(ProcessName))
        {
            total++;
            try
            {
                p.Refresh();
                if (p.MainWindowHandle != IntPtr.Zero && ShowWindow(p.MainWindowHandle, minimize ? SW_MINIMIZE : SW_RESTORE)) ok++;
            }
            catch { }
            finally { p.Dispose(); }
        }
        return (ok, total);
    }

    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>清除 Roblox 的紀錄檔(%LocalAppData%\Roblox\logs)。客戶端運行中不會執行。</summary>
    public static CleanResult CleanLogs() => Clean(Path.Combine(LocalAppData, "Roblox", "logs"));

    /// <summary>清除下載暫存(%LocalAppData%\Temp\Roblox),Roblox 之後會自動重新下載需要的資源。</summary>
    public static CleanResult CleanDownloadCache() => Clean(Path.Combine(LocalAppData, "Temp", "Roblox"));

    private static CleanResult Clean(string root)
    {
        if (Count() > 0) return new(true, 0, 0);
        if (!Directory.Exists(root)) return new(false, 0, 0);
        // 根目錄本身如果是連結(junction / symlink),不要跟進去刪別處的檔案
        if (new DirectoryInfo(root).Attributes.HasFlag(FileAttributes.ReparsePoint)) return new(false, 0, 0);

        int files = 0;
        long bytes = 0;
        var opt = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint, // 不跟著捷徑 / 連結跑出這個資料夾
            IgnoreInaccessible = true,
        };
        foreach (var f in Directory.EnumerateFiles(root, "*", opt).ToList())
        {
            try
            {
                long len = new FileInfo(f).Length;
                File.Delete(f);
                files++;
                bytes += len;
            }
            catch { }
        }
        foreach (var d in Directory.EnumerateDirectories(root, "*", opt).OrderByDescending(x => x.Length).ToList())
        {
            try { Directory.Delete(d); } catch { } // 非遞迴:只會刪掉空資料夾
        }
        return new(false, files, bytes);
    }
}
