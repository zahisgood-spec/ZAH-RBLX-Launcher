using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using RobloxMultiLauncher.Models;
using RobloxMultiLauncher.Services;

namespace RobloxMultiLauncher;

/// <summary>
/// 探索遊戲:大橫幅(最熱門輪播)、熱門遊戲、繼續遊玩(最近啟動過的)、我的收藏(原本的常用遊戲)。
/// 點卡片 = 填入 Place ID 並跳出啟動方式選擇(目前帳號 / 勾選軟體帳號);點愛心 = 加入 / 移除收藏。
/// </summary>
public partial class GamesView : UserControl
{
    /// <summary>使用者點了某個遊戲(要直接進入)時觸發,參數是 Place ID。</summary>
    public event Action<string>? PlaceSelected;

    private const int HeroCount = 5;

    private List<GameEntry> _favEntries = GameStore.Load();

    private readonly List<GameCardVm> _popular = new();
    private readonly List<GameCardVm> _recent = new();
    private readonly List<GameCardVm> _favorites = new();
    private readonly List<GameCardVm> _hero = new();

    private readonly ObservableCollection<GameCardVm> _popView = new();
    private readonly ObservableCollection<GameCardVm> _recentView = new();
    private readonly ObservableCollection<GameCardVm> _favView = new();

    // 全站搜尋結果
    private readonly List<GameCardVm> _search = new();
    private readonly ObservableCollection<GameCardVm> _searchView = new();
    private CancellationTokenSource? _searchCts;
    private string _searchQuery = "";
    private string? _searchNext;

    private readonly GameCardVm _loadingHero = GameCardVm.Placeholder("正在載入熱門遊戲…");
    private readonly DispatcherTimer _heroTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private static readonly Brush DotOff = MakeBrush(0x55, 0xFF, 0xFF, 0xFF);

    private readonly List<ScaleTransform> _dotFills = new();
    private DateTime _noCardAnimUntil = DateTime.MinValue;

    private int _heroIndex;
    private DateTime _popularAt = DateTime.MinValue;
    private bool _popularLive, _popularFailed, _loadingPopular, _enriching, _enrichAgain;

    public GamesView()
    {
        InitializeComponent();
        PopList.ItemsSource = _popView;
        RecentList.ItemsSource = _recentView;
        FavList.ItemsSource = _favView;
        SearchList.ItemsSource = _searchView;

        HeroPanel.DataContext = _loadingHero;
        HeroActions.Visibility = Visibility.Collapsed;
        InitHeroFx();

        _heroTimer.Tick += (_, _) =>
        {
            if (_hero.Count > 1) SetHero((_heroIndex + 1) % _hero.Count);
        };
        // 看不到這頁的時候不要在背景輪播
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { _heroTimer.Start(); UpdateDots(); }
            else _heroTimer.Stop();
        };
    }

    private static Brush MakeBrush(byte a, byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        br.Freeze();
        return br;
    }

    // ---------- 進入頁面 ----------
    /// <summary>切到這一頁時呼叫:重新讀取收藏與最近遊玩,必要時更新熱門排行。</summary>
    public void Reload()
    {
        Msg.Text = "";
        _favEntries = GameStore.Load();
        BuildFavorites();
        BuildRecent();
        SyncFavFlags();
        ApplyFilter();

        if (_popular.Count == 0 || DateTime.UtcNow - _popularAt > TimeSpan.FromMinutes(10))
            _ = LoadPopularAsync();
        _ = EnrichAsync();
    }

    // ---------- 資料 ----------
    private GameCardVm MakeVm(string placeId, string name)
    {
        var vm = new GameCardVm(placeId, name);
        var info = GameCatalog.Cached(placeId);
        if (info != null) vm.Apply(info);
        return vm;
    }

    private void BuildFavorites()
    {
        var old = new Dictionary<string, GameCardVm>();
        foreach (var v in _favorites) old[v.PlaceId] = v;

        _favorites.Clear();
        var seen = new HashSet<string>();
        foreach (var e in _favEntries)
        {
            if (e.PlaceId.Length == 0 || !seen.Add(e.PlaceId)) continue;
            if (!old.TryGetValue(e.PlaceId, out var vm)) vm = MakeVm(e.PlaceId, e.Name);
            _favorites.Add(vm);
        }
    }

    private void BuildRecent()
    {
        _recent.Clear();
        foreach (var r in RecentStore.Load())
        {
            var vm = MakeVm(r.PlaceId, r.Name);
            vm.Badge = RelativeTime(r.LastPlayedUtc);
            _recent.Add(vm);
        }
    }

    /// <summary>同一個遊戲可能同時出現在好幾排,愛心狀態要一起更新。</summary>
    private void SyncFavFlags()
    {
        var ids = _favEntries.Select(e => e.PlaceId).ToHashSet();
        foreach (var v in _popular.Concat(_recent).Concat(_favorites).Concat(_search))
            v.IsFavorite = ids.Contains(v.PlaceId);
    }

    private async Task LoadPopularAsync()
    {
        if (_loadingPopular) return;
        _loadingPopular = true;
        _popularFailed = false;
        UpdateEmpties();
        try
        {
            var (games, live) = await GameCatalog.GetPopularAsync(18);
            _popular.Clear();
            int rank = 1;
            foreach (var g in games)
            {
                var vm = new GameCardVm(g.PlaceId, "");
                vm.Apply(g);
                vm.Badge = live ? "#" + rank : "";
                vm.HeroTag = live ? $"目前熱門 #{rank}" : "編輯精選";
                _popular.Add(vm);
                rank++;
            }
            _popularLive = live;
            _popularFailed = _popular.Count == 0;
            _popularAt = DateTime.UtcNow;
            SyncFavFlags();
            RebuildHero();
            ApplyFilter();
        }
        catch
        {
            _popularFailed = _popular.Count == 0;
        }
        finally
        {
            _loadingPopular = false;
            UpdateEmpties();
        }
    }

    /// <summary>幫還沒有縮圖 / 名稱的收藏與最近遊玩補資料。</summary>
    private async Task EnrichAsync()
    {
        if (_enriching) { _enrichAgain = true; return; }   // 執行中又有新卡片:跑完再補一輪,不要漏掉
        _enriching = true;
        try
        {
            var need = _favorites.Concat(_recent)
                .Where(v => v.Thumb == null && v.PlaceId.Length > 0)
                .Select(v => v.PlaceId).Distinct().ToList();
            if (need.Count == 0) return;

            var infos = (await GameCatalog.ResolveAsync(need)).ToDictionary(i => i.PlaceId, i => i);
            foreach (var v in _favorites.Concat(_recent))
            {
                if (!infos.TryGetValue(v.PlaceId, out var info)) continue;
                v.Apply(info);
            }
            foreach (var v in _recent)
                if (v.HasRealName) RecentStore.SetName(v.PlaceId, v.Name);
        }
        catch { }
        finally
        {
            _enriching = false;
            if (_enrichAgain) { _enrichAgain = false; _ = EnrichAsync(); }
        }
    }

    // ---------- 大橫幅 ----------
    private void RebuildHero()
    {
        _hero.Clear();
        _hero.AddRange(_popular.Take(HeroCount));
        BuildDots();
        if (_hero.Count == 0)
        {
            HeroPanel.DataContext = _loadingHero;
            HeroActions.Visibility = Visibility.Collapsed;
            return;
        }
        _heroIndex = 0;
        SetHero(0);
    }

    private readonly TranslateTransform _glintShift = new(-2000, 0);

    /// <summary>橫幅的三層動態:換張時掃過一道光;滑鼠移動時圖片微微跟著;往下捲時圖片比內容慢(視差)。</summary>
    private void InitHeroFx()
    {
        var glint = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.25), Transform = _glintShift };
        foreach (var (a, at) in new[] { (0, 0.38), (46, 0.5), (0, 0.62) })
            glint.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 255, 240, 205), at));
        HeroPanel.Children.Insert(3, new Border { Background = glint, IsHitTestVisible = false });

        static void Ease(TranslateTransform t, DependencyProperty p, double to, int ms) =>
            t.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuinticEase() });
        HeroPanel.MouseMove += (_, e) =>
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            var p = e.GetPosition(HeroPanel);
            Ease(HeroPan, TranslateTransform.XProperty, (0.5 - p.X / Math.Max(1, HeroPanel.ActualWidth)) * 22, 500);
            Ease(HeroPan, TranslateTransform.YProperty, (0.5 - p.Y / Math.Max(1, HeroPanel.ActualHeight)) * 14, 500);
        };
        HeroPanel.MouseLeave += (_, _) =>
        {
            Ease(HeroPan, TranslateTransform.XProperty, 0, 700);
            Ease(HeroPan, TranslateTransform.YProperty, 0, 700);
        };
        PageScroll.ScrollChanged += (_, e) => HeroScroll.Y = Math.Clamp(e.VerticalOffset * 0.22, 0, 60);
    }

    private void SetHero(int index)
    {
        if (index < 0 || index >= _hero.Count) return;
        _heroIndex = index;
        HeroPanel.DataContext = _hero[index];
        HeroActions.Visibility = Visibility.Visible;
        UpdateDots();
        HeroPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(320)));
        PlayHeroMotion();
        _glintShift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-HeroPanel.ActualWidth, HeroPanel.ActualWidth, TimeSpan.FromMilliseconds(1100)) { BeginTime = TimeSpan.FromMilliseconds(120), EasingFunction = new QuadraticEase() });
    }

    /// <summary>換一張橫幅:圖片慢慢推近(Ken Burns),標籤 / 標題 / 數據 / 按鈕依序從左滑入。</summary>
    private void PlayHeroMotion()
    {
        var zoom = new DoubleAnimation(1.0, 1.1, TimeSpan.FromSeconds(9));
        HeroZoom.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
        HeroZoom.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);

        Reveal(TagShift, HeroTagEl, 0);
        Reveal(TitleShift, HeroTitle, 70);
        Reveal(StatShift, HeroStats, 140);
        Reveal(ActShift, HeroActions, 210);
    }

    private static void Reveal(TranslateTransform shift, UIElement el, int delayMs)
    {
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var begin = TimeSpan.FromMilliseconds(delayMs);
        el.Opacity = 0;
        el.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { BeginTime = begin });
        shift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-26, 0, TimeSpan.FromMilliseconds(520)) { BeginTime = begin, EasingFunction = ease });
    }

    /// <summary>橫幅外框是圓角,圖片放大時要照圓角裁切,不然四個角會露出方角。</summary>
    private void HeroPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        HeroPanel.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 23, 23);
    }

    private void BuildDots()
    {
        HeroDots.Children.Clear();
        _dotFills.Clear();
        if (_hero.Count < 2) return;
        for (int i = 0; i < _hero.Count; i++)
        {
            int idx = i;
            var scale = new ScaleTransform(0, 1);
            _dotFills.Add(scale);
            var fill = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(1.5),
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = scale,
            };
            var track = new Border
            {
                Width = 38,
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = DotOff,
                Child = fill,
            };
            var hit = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(3, 9, 3, 9),
                Cursor = Cursors.Hand,
                Child = track,
            };
            hit.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true; // 點進度條只是切換橫幅,不要當成點整張橫幅
                SetHero(idx);
                _heroTimer.Stop();
                _heroTimer.Start(); // 手動切換後,重新計時
            };
            HeroDots.Children.Add(hit);
        }
        UpdateDots();
    }

    /// <summary>已經播過的填滿、正在播的用 6 秒慢慢填滿、還沒播的留空。</summary>
    private void UpdateDots()
    {
        for (int i = 0; i < _dotFills.Count; i++)
        {
            var sc = _dotFills[i];
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            if (i < _heroIndex) sc.ScaleX = 1;
            else if (i > _heroIndex) sc.ScaleX = 0;
            else sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, _heroTimer.Interval));
        }
    }

    // ---------- 搜尋與空狀態 ----------
    private static bool IsDigits(string s) => s.Length > 0 && s.All(c => c is >= '0' and <= '9');

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SyncChips();
        ApplyFilter();
        ScheduleSearch();
    }

    // ---------- 全站搜尋 ----------
    /// <summary>輸入停下來 0.45 秒後,向 Roblox 搜尋全站遊戲;輸入的是數字就當 Place ID 查。</summary>
    private async void ScheduleSearch()
    {
        _searchCts?.Cancel();
        string q = SearchBox.Text.Trim();
        bool isId = IsDigits(q);

        _search.Clear();
        _searchView.Clear();
        _searchNext = null;
        SearchMore.Visibility = Visibility.Collapsed;

        if (q.Length == 0 || (!isId && q.Length < 2))
        {
            _searchCts = null;
            SearchPanel.Visibility = Visibility.Collapsed;
            return;
        }

        var cts = new CancellationTokenSource();
        _searchCts = cts;
        _searchQuery = q;
        SearchPanel.Visibility = Visibility.Visible;
        SearchStatus.Text = "搜尋中…";
        try
        {
            await Task.Delay(450, cts.Token);
            await RunSearchAsync(q, null, cts);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { } // 使用者改了關鍵字
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested) return;
            string why = ex is HttpRequestException { StatusCode: { } code }
                ? ((int)code == 429 ? "Roblox 限流,請等一分鐘" : $"HTTP {(int)code}")
                : ex is OperationCanceledException ? "連線逾時" : "網路或資料異常";
            SearchStatus.Text = $"搜尋失敗({why})。";
        }
    }

    private async Task RunSearchAsync(string q, string? pageToken, CancellationTokenSource cts)
    {
        List<GameInfo> games;
        string? next = null;
        if (IsDigits(q))
            games = q.Length >= 5 ? await GameCatalog.ResolveAsync(new[] { q }) : new List<GameInfo>();
        else
            (games, next) = await GameCatalog.SearchAsync(q, pageToken, cts.Token);

        if (cts.IsCancellationRequested) return;

        foreach (var g in games)
        {
            if (_search.Any(v => v.PlaceId == g.PlaceId)) continue;
            var vm = new GameCardVm(g.PlaceId, "");
            vm.Apply(g);
            _search.Add(vm);
            _searchView.Add(vm);
        }
        _searchNext = next;
        SyncFavFlags();
        SearchMore.IsEnabled = true;
        SearchMore.Visibility = next != null ? Visibility.Visible : Visibility.Collapsed;
        SearchStatus.Text = _search.Count == 0
            ? (IsDigits(q) ? "找不到這個 Place ID 的遊戲。" : $"找不到「{q}」相關的遊戲。")
            : $"「{q}」共 {_search.Count} 個結果" + (next != null ? "(還有更多)" : "");
    }

    private async void SearchMore_Click(object sender, RoutedEventArgs e)
    {
        var cts = _searchCts;
        if (cts == null || _searchNext == null) return;
        SearchMore.IsEnabled = false;
        try { await RunSearchAsync(_searchQuery, _searchNext, cts); }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch
        {
            SearchMore.IsEnabled = true;
            SearchStatus.Text = "載入更多失敗,請再按一次。";
        }
    }

    private void ApplyFilter()
    {
        string q = SearchBox.Text.Trim();
        bool Match(GameCardVm v) =>
            q.Length == 0 || v.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || v.PlaceId.Contains(q);

        Fill(_popView, _popular.Where(Match));
        Fill(_recentView, _recent.Where(Match));
        Fill(_favView, _favorites.Where(Match));

        Hero.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        bool canAdd = IsDigits(q) && q.Length >= 3 && _favEntries.All(g => g.PlaceId != q);
        AddIdBtn.Visibility = canAdd ? Visibility.Visible : Visibility.Collapsed;
        if (canAdd) AddIdBtn.Content = $"收藏 Place ID {q}";

        UpdateEmpties();
    }

    private static void Fill(ObservableCollection<GameCardVm> col, IEnumerable<GameCardVm> items)
    {
        col.Clear();
        foreach (var v in items) col.Add(v);
    }

    private void UpdateEmpties()
    {
        bool searching = SearchBox.Text.Trim().Length > 0;

        bool loadingFirst = _loadingPopular && _popular.Count == 0;
        PopSkeleton.Visibility = loadingFirst ? Visibility.Visible : Visibility.Collapsed;
        PopEmptyPanel.Visibility = _popView.Count == 0 && !loadingFirst ? Visibility.Visible : Visibility.Collapsed;
        PopRetry.Visibility = Visibility.Collapsed;
        if (loadingFirst) PopEmpty.Text = "載入中…";
        else if (_popularFailed && _popular.Count == 0)
        {
            PopEmpty.Text = "連不上 Roblox,暫時拿不到熱門遊戲。";
            PopRetry.Visibility = Visibility.Visible;
        }
        else PopEmpty.Text = searching ? "沒有符合的熱門遊戲" : "目前沒有資料";
        PopSub.Text = _popular.Count == 0 ? "" : _popularLive ? "依目前線上人數排序" : "內建推薦(無法取得即時排行)";

        RecentEmpty.Visibility = _recentView.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RecentEmptyText.Text = searching ? "沒有符合的遊玩紀錄" : "還沒有遊玩紀錄。從帳號頁成功啟動遊戲後,會出現在這裡。";

        FavEmpty.Visibility = _favView.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FavEmptyText.Text = searching ? "沒有符合的收藏" : "還沒有收藏。點遊戲卡片右上角的愛心,就會放在這裡。";
    }

    // ---------- 互動 ----------
    private void Card_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GameCardVm v } && v.PlaceId.Length > 0) PlaceSelected?.Invoke(v.PlaceId);
    }

    /// <summary>點橫幅任何地方(圖片、文字、空白處)= 跟按「立即選擇進入」一樣。</summary>
    private void HeroPanel_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled) return;
        if (HeroPanel.DataContext is GameCardVm v && v.PlaceId.Length > 0) PlaceSelected?.Invoke(v.PlaceId);
    }

    private void HeroUse_Click(object sender, RoutedEventArgs e)
    {
        if (HeroPanel.DataContext is GameCardVm v && v.PlaceId.Length > 0) PlaceSelected?.Invoke(v.PlaceId);
    }

    private void Heart_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GameCardVm v } || v.PlaceId.Length == 0) return;
        if (_favEntries.Any(g => g.PlaceId == v.PlaceId))
            _favEntries.RemoveAll(g => g.PlaceId == v.PlaceId);
        else
            _favEntries.Add(new GameEntry { Name = v.HasRealName ? v.Name : "", PlaceId = v.PlaceId });
        GameStore.Save(_favEntries);

        _noCardAnimUntil = DateTime.UtcNow.AddMilliseconds(600); // 只是切換愛心,卡片不要重新播入場動畫
        BuildFavorites();
        SyncFavFlags();
        ApplyFilter();
    }

    private async void AddId_Click(object sender, RoutedEventArgs e)
    {
        string id = SearchBox.Text.Trim();
        if (!IsDigits(id)) { Msg.Text = "Place ID 必須是數字。"; return; }
        if (_favEntries.Any(g => g.PlaceId == id)) { Msg.Text = "這個遊戲已經在收藏裡了。"; return; }

        AddIdBtn.IsEnabled = false;
        Msg.Text = "查詢遊戲名稱中…";
        string? name = await RobloxPublicApi.GetGameNameAsync(id);
        _favEntries.Add(new GameEntry { Name = name ?? "", PlaceId = id });   // 查不到就留空,之後查得到會自動補上
        GameStore.Save(_favEntries);

        SearchBox.Text = "";
        Msg.Text = name == null ? "查不到這個 Place ID 的名稱,但已加入收藏。" : "";
        AddIdBtn.IsEnabled = true;

        _noCardAnimUntil = DateTime.UtcNow.AddMilliseconds(600);
        BuildFavorites();
        SyncFavFlags();
        ApplyFilter();
        _ = EnrichAsync();
    }

    /// <summary>快速分類:把關鍵字填進搜尋框,直接搜尋全站遊戲;再點一次已亮起的標籤就取消。</summary>
    private void Chip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: string kw } tb) return;
        if (tb.IsChecked == true)
        {
            SearchBox.Text = kw;
            SearchBox.CaretIndex = kw.Length;
            PageScroll.ScrollToTop();
        }
        else SearchBox.Text = "";
    }

    /// <summary>搜尋框內容和哪個分類標籤相同,就讓那個標籤亮起。</summary>
    private void SyncChips()
    {
        string q = SearchBox.Text.Trim();
        foreach (var child in ChipPanel.Children)
            if (child is ToggleButton { Tag: string kw } tb)
                tb.IsChecked = string.Equals(kw, q, StringComparison.OrdinalIgnoreCase);
    }

    private void PopRetry_Click(object sender, RoutedEventArgs e) => _ = LoadPopularAsync();

    /// <summary>左右箭頭:一次捲動兩張卡片的距離。Tag 格式「排名稱,方向」。</summary>
    private void Scroll_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        var parts = tag.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[1], out int dir)) return;
        ScrollViewer? sv = parts[0] switch
        {
            "Pop" => PopScroll,
            "Recent" => RecentScroll,
            "Fav" => FavScroll,
            _ => null,
        };
        if (sv != null) SmoothScrollTo(sv, Math.Clamp(sv.HorizontalOffset + dir * 504, 0, sv.ScrollableWidth));
    }

    // ---------- 動畫輔助 ----------
    public static readonly DependencyProperty AnimOffsetProperty = DependencyProperty.RegisterAttached(
        "AnimOffset", typeof(double), typeof(GamesView),
        new PropertyMetadata(0.0, (d, e) =>
        {
            if (d is ScrollViewer sv) sv.ScrollToHorizontalOffset((double)e.NewValue);
        }));

    /// <summary>橫向捲動用緩動動畫,不要一下子跳過去。</summary>
    private static void SmoothScrollTo(ScrollViewer sv, double target)
    {
        double from = sv.HorizontalOffset;
        var anim = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        anim.Completed += (_, _) => sv.ScrollToHorizontalOffset(target);
        sv.BeginAnimation(AnimOffsetProperty, anim);
    }

    /// <summary>卡片出現時,依在排裡的位置錯開淡入並上滑,看起來像一張張依序亮起。</summary>
    private void Card_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Grid card || card.RenderTransform is not TranslateTransform shift) return;
        Services.CardFx.Attach(card);
        if (DateTime.UtcNow < _noCardAnimUntil) return;
        if (shift.IsFrozen) { shift = shift.Clone(); card.RenderTransform = shift; } // 範本裡的物件若被凍結就複製一份才能做動畫

        int index = 0;
        if (VisualTreeHelper.GetParent(card) is ContentPresenter cp &&
            ItemsControl.ItemsControlFromItemContainer(cp) is { } list)
            index = Math.Max(0, list.ItemContainerGenerator.IndexFromContainer(cp));

        var begin = TimeSpan.FromMilliseconds(Math.Min(index, 7) * 55);
        card.Opacity = 0;
        card.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { BeginTime = begin });
        shift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(460))
            {
                BeginTime = begin,
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            });
    }

    /// <summary>橫向捲動的那一排會吃掉滾輪;把滾輪轉交給整頁的垂直捲動。</summary>
    private void Row_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        PageScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = sender,
        });
    }

    private static string RelativeTime(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 1) return "剛剛";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} 分鐘前";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} 小時前";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays} 天前";
        return utc.ToLocalTime().ToString("yyyy/MM/dd");
    }
}
