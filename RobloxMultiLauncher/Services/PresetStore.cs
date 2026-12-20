using System.Text.Json;
using RobloxMultiLauncher.Models;

namespace RobloxMultiLauncher.Services;

/// <summary>啟動組合的存檔(%AppData%\RobloxMultiLauncher\presets.json)。不含任何登入憑證。</summary>
public static class PresetStore
{
    public const int MaxPresets = 30;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RobloxMultiLauncher", "presets.json");

    // 讀檔因為被鎖住而失敗時,不可以存檔(否則會把還在的組合蓋成空的)
    private static bool _readFailed;

    public static List<LaunchPreset> Load()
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
            var list = JsonSerializer.Deserialize<List<LaunchPreset>>(text) ?? new();
            foreach (var p in list)
            {
                p.Name ??= "";
                p.PlaceId ??= "";
                p.JoinValue ??= "";
                p.GameName ??= "";
                p.AccountIds ??= new();
                if (p.JoinMode is < 0 or > 3) p.JoinMode = 0;
                Scheduler.Normalize(p);
            }
            return list;
        }
        catch (JsonException)
        {
            AtomicFile.BackupCorrupt(FilePath);
            return new();
        }
    }

    /// <summary>存檔。寫檔失敗不丟例外,回傳 false 讓呼叫端提示使用者。</summary>
    public static bool Save(IEnumerable<LaunchPreset> presets)
    {
        if (_readFailed) return false;
        try
        {
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(presets, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch { return false; }
    }
}
