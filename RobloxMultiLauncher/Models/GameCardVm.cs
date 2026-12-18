using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RobloxMultiLauncher.Models;

/// <summary>探索頁上一張遊戲卡片(熱門、繼續遊玩、收藏三排共用)。</summary>
public sealed class GameCardVm : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private readonly bool _userNamed;

    public GameCardVm(string placeId, string name)
    {
        PlaceId = placeId;
        // 舊版把查不到名稱的收藏存成「遊戲 123」:當成沒有名稱,這樣之後查得到時才會更新
        _userNamed = !string.IsNullOrWhiteSpace(name) && name != $"遊戲 {placeId}";
        _name = _userNamed || placeId.Length == 0 ? name : $"遊戲 {placeId}";
    }

    public static GameCardVm Placeholder(string text) => new("", text);

    public string PlaceId { get; }

    private string _name;
    public string Name { get => _name; private set => Set(ref _name, value); }

    private ImageSource? _thumb;
    public ImageSource? Thumb { get => _thumb; private set => Set(ref _thumb, value); }

    private ImageSource? _icon;
    public ImageSource? Icon { get => _icon; private set => Set(ref _icon, value); }

    private string _sub = "";
    public string Sub { get => _sub; private set => Set(ref _sub, value); }

    private string _badge = "";
    /// <summary>縮圖左上角的小標籤:熱門排名、或「3 小時前」。空字串 = 不顯示。</summary>
    public string Badge { get => _badge; set => Set(ref _badge, value); }

    private string _heroTag = "";
    /// <summary>大橫幅上的標籤。</summary>
    public string HeroTag { get => _heroTag; set => Set(ref _heroTag, value); }

    private bool _isFavorite;
    public bool IsFavorite { get => _isFavorite; set => Set(ref _isFavorite, value); }

    /// <summary>有沒有查到真正的遊戲名稱(不是「遊戲 123」這種暫代名稱)。</summary>
    public bool HasRealName => _userNamed || _gotApiName;
    private bool _gotApiName;

    private long _playing;
    private int _rating = -1;

    private string _playingText = "";
    /// <summary>在線人數的短文字,例如「12.3 萬」;沒有資料時是空字串。</summary>
    public string PlayingText { get => _playingText; private set => Set(ref _playingText, value); }

    private string _ratingText = "";
    /// <summary>好評率的短文字,例如「95%」;沒有資料時是空字串。</summary>
    public string RatingText { get => _ratingText; private set => Set(ref _ratingText, value); }

    private double _ratingPercent;
    public double RatingPercent { get => _ratingPercent; private set => Set(ref _ratingPercent, value); }

    private bool _hasPlaying;
    public bool HasPlaying { get => _hasPlaying; private set => Set(ref _hasPlaying, value); }

    private bool _hasRating;
    public bool HasRating { get => _hasRating; private set => Set(ref _hasRating, value); }

    public void Apply(GameInfo i)
    {
        if (!_userNamed && i.Name.Length > 0) { Name = i.Name; _gotApiName = true; }
        _playing = i.Playing;
        long total = i.Up + i.Down;
        _rating = total > 0 ? (int)Math.Round(100.0 * i.Up / total) : -1;
        Thumb ??= Load(i.ThumbUrl);
        Icon ??= Load(i.IconUrl);

        var parts = new List<string>();
        bool en = Services.Loc.IsEn;
        if (_playing > 0) parts.Add(FormatCount(_playing) + (en ? " playing" : " 人在玩"));
        if (_rating >= 0) parts.Add(_rating + (en ? "% liked" : "% 好評"));
        Sub = string.Join(" · ", parts);

        HasPlaying = _playing > 0;
        PlayingText = _playing > 0 ? FormatCount(_playing) : "";
        HasRating = _rating >= 0;
        RatingText = _rating >= 0 ? _rating + "%" : "";
        RatingPercent = _rating >= 0 ? _rating : 0;
    }

    private static ImageSource? Load(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(url);
            bmp.EndInit(); // 網路圖片會在背景下載,下載完成後畫面自動更新
            return bmp;
        }
        catch { return null; }
    }

    private static string FormatCount(long n)
    {
        if (Services.Loc.IsEn)
        {
            if (n < 1_000) return n.ToString("N0");
            if (n < 1_000_000) return TrimZero(n / 1_000.0) + "K";
            if (n < 1_000_000_000) return TrimZero(n / 1_000_000.0) + "M";
            return TrimZero(n / 1_000_000_000.0) + "B";
        }
        if (n < 10_000) return n.ToString("N0");
        if (n < 100_000_000) return TrimZero(n / 10_000.0) + " 萬";
        return TrimZero(n / 100_000_000.0) + " 億";
    }

    private static string TrimZero(double v) => v.ToString("0.#");
}
