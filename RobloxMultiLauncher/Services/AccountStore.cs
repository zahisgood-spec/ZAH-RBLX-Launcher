using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

public static class AccountStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RobloxMultiLauncher", "accounts.json");

    /// <summary>
    /// 讀檔失敗(被防毒 / 雲端備份鎖住等,檔案本身沒壞)時為 true。
    /// 此時不會覆寫磁碟上的帳號檔,否則還在的帳號會被蓋成空的。
    /// </summary>
    public static bool LoadFailed { get; private set; }

    public static List<AccountData> Load()
    {
        if (!File.Exists(FilePath)) return new();
        if (!AtomicFile.TryReadAllText(FilePath, out var text))
        {
            LoadFailed = true;
            LogStore.Append(new LogEntry { Level = "err", Account = "系統", Message = "帳號資料暫時讀不到(檔案被其他程式鎖住),為了安全已停用存檔" });
            return new();
        }
        LoadFailed = false;
        try
        {
            return JsonSerializer.Deserialize<List<AccountData>>(text) ?? new();
        }
        catch (JsonException)
        {
            AtomicFile.BackupCorrupt(FilePath); // 內容真的讀不懂才備份,不要讓下一次存檔把帳號蓋掉
            return new();
        }
    }

    /// <summary>存檔。磁碟滿、被防毒鎖住等寫檔失敗時不丟例外(否則會跳出全域錯誤視窗),改回傳 false 並記進紀錄。</summary>
    public static bool Save(IEnumerable<AccountData> accounts)
    {
        if (LoadFailed) return false;   // 上次沒讀成功:寧可不存,也不要蓋掉磁碟上的資料
        try
        {
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(accounts, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception ex)
        {
            LogStore.Append(new LogEntry { Level = "err", Account = "系統", Message = $"帳號資料存檔失敗:{ex.Message}" });
            return false;
        }
    }

    // DPAPI:只有同一個 Windows 使用者在這台電腦上才能解密
    public static string Encrypt(string plain) => Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));

    public static string Decrypt(string b64) => Encoding.UTF8.GetString(
        ProtectedData.Unprotect(Convert.FromBase64String(b64), null, DataProtectionScope.CurrentUser));
}
