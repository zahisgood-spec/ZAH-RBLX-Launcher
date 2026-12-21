using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace RobloxMultiLauncher.Services;

/// <summary>
/// 全軟體共用的音效 + 背景音樂引擎。
///  - SFX:每個音效一小組 MediaPlayer,可重疊播放;短時間內重複觸發會自動節流(hover 不會爆音)。
///  - BGM:兩個 MediaPlayer 交疊循環(音檔頭尾各 4 秒淡入淡出,交疊即無縫);
///    播放大音效(啟動、開場)時 BGM 自動壓低(ducking);離開本軟體時自動淡出。
///  音檔放在 Assets\Audio\,缺檔或播放失敗一律靜默略過,不影響主程式。
/// </summary>
public static class AudioService
{
    private sealed class Voice
    {
        public string File = "";
        public double Gain = 1;
        public int Pool = 2;
        public int MinGapMs = 0;
        public int DuckMs = 0;
        public MediaPlayer[] Players = Array.Empty<MediaPlayer>();
        public int Next;
        public long Last;
    }

    private static readonly string Dir = Path.Combine(AppContext.BaseDirectory, "Assets", "Audio");
    private static readonly Dictionary<string, Voice> Sfx = new()
    {
        ["hover"]      = new Voice { File = "hover.wav",      Gain = 0.55, Pool = 2, MinGapMs = 70 },
        ["hover2"]     = new Voice { File = "hover2.wav",     Gain = 0.55, Pool = 2, MinGapMs = 70 },
        ["hover3"]     = new Voice { File = "hover3.wav",     Gain = 0.55, Pool = 2, MinGapMs = 70 },
        ["click"]      = new Voice { File = "click.wav",      Gain = 0.90, Pool = 3, MinGapMs = 30 },
        ["select"]     = new Voice { File = "select.wav",     Gain = 0.80, Pool = 2, MinGapMs = 40 },
        ["toggle_on"]  = new Voice { File = "toggle_on.wav",  Gain = 0.85, Pool = 2, MinGapMs = 40 },
        ["toggle_off"] = new Voice { File = "toggle_off.wav", Gain = 0.80, Pool = 2, MinGapMs = 40 },
        ["whoosh"]     = new Voice { File = "whoosh.wav",     Gain = 0.70, Pool = 2, MinGapMs = 150 },
        ["open"]       = new Voice { File = "open.wav",       Gain = 0.80, Pool = 2, MinGapMs = 150 },
        ["close"]      = new Voice { File = "close.wav",      Gain = 0.70, Pool = 2, MinGapMs = 150 },
        ["info"]       = new Voice { File = "info.wav",       Gain = 0.75, Pool = 2, MinGapMs = 120 },
        ["ok"]         = new Voice { File = "ok.wav",         Gain = 0.90, Pool = 2, MinGapMs = 150 },
        ["warn"]       = new Voice { File = "warn.wav",       Gain = 0.90, Pool = 2, MinGapMs = 150 },
        ["error"]      = new Voice { File = "error.wav",      Gain = 1.00, Pool = 2, MinGapMs = 150 },
        ["kill"]       = new Voice { File = "kill.wav",       Gain = 0.90, Pool = 2, MinGapMs = 150, DuckMs = 900 },
        ["ready"]      = new Voice { File = "ready.wav",      Gain = 0.75, Pool = 2, MinGapMs = 150 },
        ["launch"]     = new Voice { File = "launch.wav",     Gain = 1.00, Pool = 2, MinGapMs = 400, DuckMs = 4200 },
        ["intro"]      = new Voice { File = "intro.wav",      Gain = 1.00, Pool = 1, MinGapMs = 1000, DuckMs = 5200 },
    };

    // 同一個音效有多個變體時(hover 三種音高),隨機挑一個,避免連續滑過按鈕時聽起來很機械
    private static readonly Dictionary<string, string[]> Variants = new()
    {
        ["hover"] = new[] { "hover", "hover2", "hover3" },
    };
    private static readonly Random Rng = new();
    private static readonly Dictionary<string, long> LastByName = new();

    private static bool _inited;
    private static bool _active = true; // 本軟體目前是否在前景(縮小或切去別的視窗 = false)
    private static Dispatcher? _ui;

    // ───────── BGM 狀態 ─────────
    private const double Overlap = 4.0;     // 與音檔頭尾淡入淡出長度一致
    private const double BgmBase = 0.62;    // BGM 基準音量(再乘上使用者設定)
    private static readonly MediaPlayer?[] Bgm = new MediaPlayer?[2];
    private static int _cur;
    private static bool _nextStarted;
    private static bool _bgmRunning;
    private static DispatcherTimer? _tick;
    private static double _fade, _duck = 1, _quiet = 1;
    private static double _quietTarget = 1;
    private static DateTime _duckUntil = DateTime.MinValue;

    private static double Curve(double v) => Math.Pow(Math.Clamp(v, 0, 1), 1.5);

    public static void Init()
    {
        if (_inited) return;
        _inited = true;
        _ui = Application.Current?.Dispatcher;
        if (_ui == null || !Directory.Exists(Dir)) return;

        _xmas = Themes.Current.Id == "xmas";
        Themes.Changed += SyncTheme; // 切換主題時換音效組

        // 預先載入(背景優先權,不拖慢啟動)
        _ui.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            foreach (var v in Sfx.Values) Ensure(v);
        }));

        // 離開軟體(切去玩遊戲 / 其他視窗)時,BGM 淡出;回來淡入
        try
        {
            Application.Current!.Deactivated += (_, _) =>
            {
                _active = false;
                if (!UiSettings.Current.QuietWhenInactive) return;
                _quietTarget = 0;
                StopAllSfx(); // 已經在播的音效(例如啟動音)也立刻停掉
            };
            Application.Current.Activated += (_, _) => { _active = true; _quietTarget = 1; };
        }
        catch { }
    }

    private static bool _xmas; // 目前是否使用聖誕音效組 (Assets/Audio/xmas)

    private static string PathOf(string file)
    {
        if (_xmas)
        {
            string p = Path.Combine(Dir, "xmas", file);
            if (File.Exists(p)) return p; // 缺檔就退回原版
        }
        return Path.Combine(Dir, file);
    }

    private static void SyncTheme()
    {
        bool xmas = Themes.Current.Id == "xmas";
        if (xmas == _xmas) return;
        _xmas = xmas;
        foreach (var v in Sfx.Values)
        {
            foreach (var p in v.Players) { try { p.Close(); } catch { } }
            v.Players = Array.Empty<MediaPlayer>(); // 下次播放時重新載入
        }
        if (_bgmRunning) { StopBgm(); StartBgm(); }
    }

    private static void StopAllSfx()
    {
        foreach (var v in Sfx.Values)
            foreach (var p in v.Players) { try { p.Stop(); } catch { } }
    }

    /// <summary>建立該音效的播放器組(只建一次;缺檔就略過)。</summary>
    private static void Ensure(Voice v)
    {
        if (v.Players.Length > 0) return;
        try
        {
            string path = PathOf(v.File);
            if (!File.Exists(path)) return;
            var arr = new MediaPlayer[v.Pool];
            for (int i = 0; i < v.Pool; i++)
            {
                var p = new MediaPlayer();
                p.Open(new Uri(path));
                arr[i] = p;
            }
            v.Players = arr;
        }
        catch { }
    }

    // ───────── 音效 ─────────
    public static void Play(string name)
    {
        try
        {
            if (_ui == null) return;
            if (!_ui.CheckAccess()) { _ui.BeginInvoke(new Action(() => Play(name))); return; }
            var s = UiSettings.Current;
            if (!s.SfxOn) return;
            if (!_active && s.QuietWhenInactive) return; // 放在背景時完全不出聲
            string baseName = name;
            if (Variants.TryGetValue(name, out var alts)) name = alts[Rng.Next(alts.Length)];
            if (!Sfx.TryGetValue(name, out var v)) return;
            Ensure(v); // 預載尚未完成時(例如開場音)就地建立
            if (v.Players.Length == 0) return;

            long now = Environment.TickCount64;
            if (LastByName.TryGetValue(baseName, out var last) && now - last < v.MinGapMs) return;
            LastByName[baseName] = now;

            var p = v.Players[v.Next++ % v.Players.Length];
            p.Stop();
            p.Volume = Math.Clamp(v.Gain * Curve(s.MasterVolume) * Curve(s.SfxVolume), 0, 1);
            p.Play();

            if (v.DuckMs > 0) _duckUntil = DateTime.UtcNow.AddMilliseconds(v.DuckMs);
        }
        catch { /* 音效失敗不影響操作 */ }
    }

    // ───────── 背景音樂 ─────────
    public static void StartBgm()
    {
        try
        {
            if (_ui == null || _bgmRunning || !UiSettings.Current.BgmOn) return;
            string path = PathOf("bgm.mp3");
            if (!File.Exists(path)) return;

            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                var p = new MediaPlayer { Volume = 0 };
                p.MediaEnded += (_, _) => OnBgmEnded(idx);
                p.MediaFailed += (_, _) => { };
                p.Open(new Uri(path));
                Bgm[i] = p;
            }
            _cur = 0;
            _nextStarted = false;
            _fade = 0;
            _bgmRunning = true;
            Bgm[0]!.Play();

            _tick ??= new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
            _tick.Tick -= OnTick;
            _tick.Tick += OnTick;
            _tick.Start();
        }
        catch { _bgmRunning = false; }
    }

    private static void StopBgm()
    {
        _tick?.Stop();
        _bgmRunning = false;
        for (int i = 0; i < 2; i++)
        {
            try { Bgm[i]?.Stop(); Bgm[i]?.Close(); } catch { }
            Bgm[i] = null;
        }
    }

    private static void OnBgmEnded(int idx)
    {
        if (idx != _cur) return;
        // 目前這段播完:接手的是已經交疊啟動的另一個播放器
        int other = 1 - _cur;
        try { Bgm[_cur]?.Stop(); } catch { }
        if (!_nextStarted)
        {
            try { Bgm[other]?.Stop(); Bgm[other]!.Position = TimeSpan.Zero; Bgm[other]!.Play(); } catch { }
        }
        _cur = other;
        _nextStarted = false;
    }

    private static void OnTick(object? sender, EventArgs e)
    {
        try
        {
            var s = UiSettings.Current;
            if (!s.BgmOn) { StopBgm(); return; }

            // 淡入 / 壓低 / 離開視窗淡出 三個獨立的平滑係數
            _fade += (1 - _fade) * 0.018;
            bool ducking = DateTime.UtcNow < _duckUntil;
            double duckTarget = ducking ? 0.28 : 1;
            _duck += (duckTarget - _duck) * (ducking ? 0.18 : 0.03);
            _quiet += (_quietTarget - _quiet) * 0.06;

            double vol = BgmBase * Curve(s.MasterVolume) * Curve(s.BgmVolume) * _fade * _duck * _quiet;
            for (int i = 0; i < 2; i++)
                if (Bgm[i] != null) Bgm[i]!.Volume = Math.Clamp(vol, 0, 1);

            // 循環:剩 4 秒時啟動另一個播放器,與音檔結尾的淡出重疊
            var cur = Bgm[_cur];
            if (cur == null || _nextStarted) return;
            if (cur.NaturalDuration.HasTimeSpan)
            {
                var remain = cur.NaturalDuration.TimeSpan - cur.Position;
                if (remain.TotalSeconds <= Overlap && remain.TotalSeconds > 0)
                {
                    var other = Bgm[1 - _cur];
                    if (other != null)
                    {
                        other.Position = TimeSpan.Zero;
                        other.Play();
                        _nextStarted = true;
                    }
                }
            }
        }
        catch { }
    }

    private static bool _prevBgm = true, _prevSfx = true; // 一鍵靜音前的狀態

    /// <summary>一鍵全部靜音 / 取消靜音。回傳 true = 剛剛取消靜音。</summary>
    public static bool ToggleMute()
    {
        var s = UiSettings.Current;
        bool wasMuted = !s.BgmOn && !s.SfxOn;
        if (wasMuted)
        {
            s.BgmOn = _prevBgm; s.SfxOn = _prevSfx;
            if (!s.BgmOn && !s.SfxOn) s.BgmOn = s.SfxOn = true;
        }
        else { _prevBgm = s.BgmOn; _prevSfx = s.SfxOn; s.BgmOn = false; s.SfxOn = false; }
        ApplySettings();
        return wasMuted;
    }

    /// <summary>使用者在設定面板改了音量或開關後呼叫。</summary>
    public static void ApplySettings()
    {
        var s = UiSettings.Current;
        if (s.BgmOn && !_bgmRunning) StartBgm();
        else if (!s.BgmOn && _bgmRunning) StopBgm();
    }

    public static void Shutdown()
    {
        try
        {
            StopBgm();
            foreach (var v in Sfx.Values)
                foreach (var p in v.Players) { try { p.Close(); } catch { } }
        }
        catch { }
    }
}
