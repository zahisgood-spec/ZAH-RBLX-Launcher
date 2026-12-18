using System.Text.Json;
using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

/// <summary>「繼續遊玩」的資料來源,存在 %AppData%\RobloxMultiLauncher\recent.json,最新的排最前面。</summary>
public static class RecentStore
{
    private const int Max = 20;
    private static readonly object Gate = new();
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RobloxMultiLauncher", "recent.json");

    public static List<RecentGame> Load()
    {
        lock (Gate) return LoadUnlocked();
    }

    /// <summary>成功啟動某個遊戲後呼叫;已存在就更新時間並移到最前面。</summary>
    public static void Record(string placeId, string name)
    {
        if (!IsDigits(placeId)) return;
        lock (Gate)
        {
            var list = LoadUnlocked();
            var old = list.FirstOrDefault(r => r.PlaceId == placeId);
            list.RemoveAll(r => r.PlaceId == placeId);
            list.Insert(0, new RecentGame
            {
                PlaceId = placeId,
                Name = !string.IsNullOrWhiteSpace(name) ? name : old?.Name ?? "",
                LastPlayedUtc = DateTime.UtcNow,
            });
            if (list.Count > Max) list.RemoveRange(Max, list.Count - Max);
            SaveUnlocked(list);
        }
    }

    /// <summary>名稱原本是空的時候,補上查到的名稱(不會蓋掉已有的名稱)。</summary>
    public static void SetName(string placeId, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        lock (Gate)
        {
            var list = LoadUnlocked();
            var r = list.FirstOrDefault(x => x.PlaceId == placeId);
            if (r == null || r.Name.Length > 0) return;
            r.Name = name;
            SaveUnlocked(list);
        }
    }

    private static bool IsDigits(string s) => s.Length > 0 && s.All(c => c is >= '0' and <= '9');

    private static List<RecentGame> LoadUnlocked()
    {
        try
        {
            if (!File.Exists(FilePath)) return new();
            var list = JsonSerializer.Deserialize<List<RecentGame>>(File.ReadAllText(FilePath)) ?? new();
            return list.Where(r => IsDigits(r.PlaceId)).OrderByDescending(r => r.LastPlayedUtc).ToList();
        }
        catch { return new(); }
    }

    private static void SaveUnlocked(List<RecentGame> list)
    {
        try
        {
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
