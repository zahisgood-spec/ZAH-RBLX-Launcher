namespace RobloxMultiLauncher.Services;

/// <summary>持有 Roblox 的單例鎖,讓後續客戶端都以為自己是第一個。</summary>
public sealed class MutexHolder : IDisposable
{
    private readonly List<Mutex> _held = new();

    public bool IsHeld => _held.Count > 0;

    /// <summary>占住指定名稱,至少成功一個就回傳 true。</summary>
    public bool Acquire(params string[] names)
    {
        if (IsHeld) return true;
        foreach (var name in names)
        {
            try
            {
                var m = new Mutex(true, name, out bool createdNew);
                if (createdNew) _held.Add(m);
                else m.Dispose();
            }
            catch { /* 名稱已被不同型別的物件占用等情況,略過 */ }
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
