using System.Text.Json;
using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

public static class GameStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RobloxMultiLauncher", "games.json");

    public static List<GameEntry> Load()
    {
        if (!File.Exists(FilePath)) return new();
        try
        {
            var list = JsonSerializer.Deserialize<List<GameEntry>>(File.ReadAllText(FilePath)) ?? new();
            // 舊版把查不到名稱的收藏存成「遊戲 123」,這裡還原成空字串
            foreach (var g in list)
                if (g.Name == $"遊戲 {g.PlaceId}") g.Name = "";
            return list;
        }
        catch
        {
            AtomicFile.BackupCorrupt(FilePath);
            return new();
        }
    }

    public static void Save(IEnumerable<GameEntry> games)
    {
        try { AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(games, new JsonSerializerOptions { WriteIndented = true })); }
        catch { /* 寫檔失敗(磁碟滿、被防毒鎖住)不要讓程式崩潰 */ }
    }
}
