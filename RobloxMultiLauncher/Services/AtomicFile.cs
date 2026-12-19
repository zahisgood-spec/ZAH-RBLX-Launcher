using System.Text;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 安全寫檔:先寫到暫存檔再替換,斷電或當機時不會留下寫到一半的壞檔。
/// 讀檔失敗(檔案損毀)時,會把壞檔改名備份,避免下一次存檔把資料蓋成空的。
/// </summary>
internal static class AtomicFile
{
    private static readonly object Gate = new();

    public static void WriteAllText(string path, string content)
    {
        lock (Gate)
        {
            string dir = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }

    /// <summary>
    /// 讀檔。檔案被防毒 / 雲端備份暫時鎖住時會重試幾次;還是讀不到回傳 false(這不代表檔案壞了,呼叫端不可以把它當成損毀)。
    /// 檔案不存在時回傳 true、內容為空字串。
    /// </summary>
    public static bool TryReadAllText(string path, out string text)
    {
        text = "";
        for (int i = 0; i < 6; i++)
        {
            try { text = File.ReadAllText(path); return true; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Thread.Sleep(200);
        }
        return false;
    }

    /// <summary>檔案存在但讀不懂時呼叫:改名成 .corrupt-時間 備份起來,資料才救得回來。</summary>
    public static void BackupCorrupt(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            string bak = $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(path, bak, true);
        }
        catch { }
    }
}
