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

    public static List<AccountData> Load()
    {
        if (!File.Exists(FilePath)) return new();
        try
        {
            return JsonSerializer.Deserialize<List<AccountData>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch
        {
            AtomicFile.BackupCorrupt(FilePath); // 讀不懂就備份,不要讓下一次存檔把帳號蓋掉
            return new();
        }
    }

    /// <summary>存檔。磁碟滿、被防毒鎖住等寫檔失敗時不丟例外(否則會跳出全域錯誤視窗),改回傳 false 並記進紀錄。</summary>
    public static bool Save(IEnumerable<AccountData> accounts)
    {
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
