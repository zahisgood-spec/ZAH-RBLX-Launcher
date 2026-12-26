using System.Diagnostics;
using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

public static class LaunchService
{
    /// <summary>快速開啟:使用目前電腦上已登入的帳號。</summary>
    public static void Launch(string? placeId)
    {
        string pid = (placeId ?? "").Trim();
        if (pid.Length > 0 && !pid.All(c => c is >= '0' and <= '9'))
            throw new Exception("Place ID 只能是數字。");
        string uri = pid.Length == 0
            ? "roblox://"
            : $"roblox://experiences/start?placeId={pid}";
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch { throw new Exception("系統找不到 Roblox 的啟動設定,請確認已安裝官網版 Roblox。"); }
    }

    /// <summary>找出最新版本的 RobloxPlayerBeta.exe(官網版安裝位置)。</summary>
    public static string? FindPlayerExe()
    {
        string[] roots =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Roblox", "Versions"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Roblox", "Versions"),
        };
        return roots.Where(Directory.Exists)
            .SelectMany(r => Directory.GetDirectories(r))
            .Select(d => Path.Combine(d, "RobloxPlayerBeta.exe"))
            .Where(File.Exists)
            .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
            .FirstOrDefault();
    }

    /// <summary>
    /// 用 auth ticket 啟動指定帳號,加入 target 指定的目標(App = 只開 Roblox)。
    /// 優先直接執行 RobloxPlayerBeta.exe(不依賴系統的 roblox-player 協定);找不到才退回協定啟動。
    /// </summary>
    public static void LaunchWithTicket(string ticket, JoinTarget target)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string tracker = Random.Shared.NextInt64(100000000000, 130000000000).ToString();
        string? launcherUrl = target.BuildLauncherUrl(tracker);

        try
        {
            string uri = launcherUrl != null
                ? $"roblox-player:1+launchmode:play+gameinfo:{ticket}+launchtime:{now}"
                  + $"+placelauncherurl:{Uri.EscapeDataString(launcherUrl)}+browsertrackerid:{tracker}"
                  + "+robloxLocale:en_us+gameLocale:en_us+channel:+LaunchExp:InApp"
                : $"roblox-player:1+launchmode:app+gameinfo:{ticket}+launchtime:{now}"
                  + $"+browsertrackerid:{tracker}+robloxLocale:en_us+gameLocale:en_us+channel:+LaunchExp:InApp";
            // 直接把 roblox-player: 網址當成唯一參數交給客戶端(舊式 -t / -j 參數可能讓客戶端沿用電腦上已登入的帳號)
            string? exe = FindPlayerExe();
            var psi = exe != null
                ? new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! }
                : new ProcessStartInfo(uri) { UseShellExecute = true };
            if (exe != null) psi.ArgumentList.Add(uri);
            Process.Start(psi);
        }
        catch
        {
            // 不回傳原始錯誤:訊息裡會夾帶一次性登入票證
            throw new InvalidOperationException("無法啟動 Roblox 客戶端。請確認已安裝官網版 Roblox(不是 Microsoft Store 版)。");
        }
    }
}
