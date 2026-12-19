using System.Text.Json;
using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

public static class GameStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RobloxMultiLauncher", "games.json");

    // 讀檔因為被鎖住而失敗時,不可以存檔(否則會把還在的收藏蓋成空的)
    private static bool _readFailed;

    public static List<GameEntry> Load()
    {
        if (!File.Exists(FilePath)) return new();
        if (!AtomicFile.TryReadAllText(FilePath, out var text))
        {
            _readFailed = true;
            return new();
        }
        _readFailed = false;
        try
        {
            var list = JsonSerializer.Deserialize<List<GameEntry>>(text) ?? new();
            // 舊版把查不到名稱的收藏存成「遊戲 123」,這裡還原成空字串
            foreach (var g in list)
                if (g.Name == $"遊戲 {g.PlaceId}") g.Name = "";
            return list;
        }
        catch (JsonException)
        {
            AtomicFile.BackupCorrupt(FilePath);
            return new();
        }
    }

    /// <summary>存檔。寫檔失敗(磁碟滿、被防毒鎖住)不丟例外,回傳 false 讓呼叫端提示使用者。</summary>
    public static bool Save(IEnumerable<GameEntry> games)
    {
        if (_readFailed) return false;
        try
        {
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(games, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch { return false; }
    }
}
