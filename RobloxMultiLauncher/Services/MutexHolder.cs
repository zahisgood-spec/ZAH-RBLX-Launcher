namespace RobloxMultiLauncher.Services;

/// <summary>持有 Roblox 的單例鎖,讓後續客戶端都以為自己是第一個。</summary>
public sealed class MutexHolder : IDisposable
{
    private readonly List<Mutex> _held = new();

    public bool IsHeld => _held.Count > 0;

    /// <summary>占住指定名稱,全部成功才回傳 true(少占一個,新客戶端就可能把啟動交給舊客戶端,開成別的帳號)。</summary>
    public bool Acquire(params string[] names)
    {
        if (IsHeld) return true;
        foreach (var name in names)
        {
            try
            {
                var m = new Mutex(true, name, out bool createdNew);
                if (createdNew) _held.Add(m);
                else { m.Dispose(); Dispose(); return false; }
            }
            catch { Dispose(); return false; } // 名稱已被 Roblox 的 Event 等物件占用
        }
        return IsHeld;
    }

    public void Dispose()
    {
        foreach (var m in _held)
        {
            try { m.ReleaseMutex(); } catch { }
            m.Dispose();
        }
        _held.Clear();
    }
}
