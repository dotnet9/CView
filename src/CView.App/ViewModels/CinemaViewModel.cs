using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Content.Cinema;
using CView.Infrastructure.Cinema;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Playback;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>影院面板:海报墙浏览(书架/海报/卡片/列表),电影与剧集分组,继续观看,筛选排序搜索与播放。</summary>
public partial class CinemaViewModel : ObservableObject
{
    private readonly CinemaDatabase _db;
    private readonly SettingsStore _settings;
    private readonly PlaybackProgressStore _playback;
    private readonly HttpClient _http = new();
    private readonly SemaphoreSlim _posterGate = new(4, 4);
    private readonly Action<string, string> _playFile;
    private readonly ConcurrentDictionary<string, Bitmap?> _imageCache = new();

    public CinemaViewModel(CinemaDatabase database, SettingsStore settings,
        Func<VideoPlayerSession> playerFactory,
        PlaybackProgressStore playback,
        Action<string, string> playFile)
    {
        _db = database;
        _settings = settings;
        _playback = playback;
        PlayerFactory = playerFactory;
        _playFile = playFile;
        foreach (var name in new[] { "全部", "电影", "电视剧", "未匹配" })
        {
            CategoryChips.Add(new CinemaChipViewModel(name, name == "全部",
                chip => SetCategory(chip.Name)));
        }

        Reload();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; }

    public PlaybackProgressStore Playback => _playback;

    /// <summary>海报墙卡片(全部,未经筛选)。</summary>
    public ObservableCollection<CinemaCardViewModel> Cards { get; } = new();

    /// <summary>当前筛选与排序下的海报墙。</summary>
    public ObservableCollection<CinemaCardViewModel> VisibleCards { get; } = new();

    /// <summary>首页继续观看(可续播,按最近更新)。</summary>
    public ObservableCollection<CinemaCardViewModel> ContinueWatching { get; } = new();

    /// <summary>类型芯片(来自库内数据)。</summary>
    public ObservableCollection<CinemaChipViewModel> GenreChips { get; } = new();

    /// <summary>分类导航芯片:全部 / 电影 / 电视剧 / 未匹配。</summary>
    public ObservableCollection<CinemaChipViewModel> CategoryChips { get; } = new();

    [ObservableProperty]
    public partial CinemaCardViewModel? Selected { get; set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "选择影片文件夹建立影院。";

    [ObservableProperty]
    public partial string TmdbApiKey { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CategoryLabel))]
    public partial string Category { get; set; } = "全部";

    [ObservableProperty]
    public partial string? SelectedGenre { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortLabel))]
    public partial int SortIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilterLabel))]
    public partial int FilterIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ViewModeLabel))]
    public partial int ViewModeIndex { get; set; }

    public bool HasCards => Cards.Count > 0;
    public bool HasContinue => ContinueWatching.Count > 0;

    public string SortLabel => SortLabels[SortIndex];
    public string FilterLabel => FilterLabels[FilterIndex];
    public string ViewModeLabel => ViewModeLabels[ViewModeIndex];
    public string CategoryLabel => Category;

    public IReadOnlyList<string> SortLabels => ["最近添加", "标题", "年份", "评分", "片长"];
    public IReadOnlyList<string> FilterLabels => ["全部状态", "未看", "在看", "已看", "收藏"];
    public IReadOnlyList<string> ViewModeLabels => ["书架", "海报墙", "卡片", "列表"];

    /// <summary>请求播放某分集;由窗口转成播放会话。</summary>
    public event EventHandler<CinemaMovie>? PlayRequested;

    /// <summary>详情变化(收藏/进度)通知外壳刷新。</summary>
    public event EventHandler? LibraryChanged;

    /// <summary>扫描根目录;外壳「重新扫描影院」复用。</summary>
    public string? MoviesRoot { get; private set; }

    public async Task ScanFolderAsync(string folder)
    {
        MoviesRoot = folder;
        StatusLine = "扫描影片中…";
        var count = await Task.Run(() => _db.ImportFolder(folder));
        Reload();
        StatusLine = $"新入库 {count} 部,共 {_db.GetAll().Count} 项";
        LibraryChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task ScrapeAsync()
    {
        var key = TmdbApiKey.Trim();
        if (key.Length == 0)
        {
            StatusLine = "先填 TMDB API Key(设置里保存过则自动带出)。";
            return;
        }

        _settings.Save(_settings.Load() with { TmdbApiKey = key });
        var client = new TmdbClient(key);
        var pending = _db.GetUnmatched();
        StatusLine = $"刮削中:待补 {pending.Count} 项…";
        var hit = 0;
        foreach (var item in pending)
        {
            StatusLine = item.IsSeries
                ? $"刮削中:{item.SeriesTitle}(剧集)"
                : $"刮削中:{item.Title}";
            try
            {
                if (item.IsSeries)
                {
                    var seriesTitle = item.SeriesTitle ?? item.Title;
                    var results = await client.SearchTvAsync(seriesTitle);
                    var best = results.FirstOrDefault();
                    if (best is null)
                    {
                        continue;
                    }

                    var detail = await client.GetTvAsync(best.Id);
                    if (detail is not null)
                    {
                        hit++;
                        _db.SaveTvMatch(seriesTitle, detail, best.Id);
                    }
                }
                else
                {
                    var results = await client.SearchMovieAsync(item.Title, item.Year);
                    var best = results.FirstOrDefault();
                    if (best is null)
                    {
                        continue;
                    }

                    var detail = await client.GetMovieAsync(best.Id);
                    if (detail is not null)
                    {
                        _db.SaveMatch(item.FilePath, detail, best.Id);
                        hit++;
                    }
                }
            }
            catch (Exception)
            {
                // 单项失败不中断整轮;状态行最后统一汇报。
            }
        }

        Reload();
        StatusLine = $"刮削完成:命中 {hit} / {pending.Count} 项";
        LibraryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>请求播放:详情页按钮 / 海报卡双击。</summary>
    [RelayCommand]
    private void Play()
    {
        if (Selected is { } card)
        {
            PlayEpisode(card.ResumeTarget ?? card.Episodes[0]);
        }
    }

    public void PlayEpisode(CinemaMovie episode)
    {
        PlayRequested?.Invoke(this, episode);
        var title = episode.IsSeries
            ? $"{episode.SeriesTitle ?? episode.Title} S{episode.Season ?? 1:E2}E{episode.Episode:00}"
            : episode.Title;
        _playFile(title, episode.FilePath);
    }

    [RelayCommand]
    private void CycleSort()
    {
        SortIndex = (SortIndex + 1) % SortLabels.Count;
        ApplyFilters();
    }

    [RelayCommand]
    private void CycleFilter()
    {
        FilterIndex = (FilterIndex + 1) % FilterLabels.Count;
        ApplyFilters();
    }

    [RelayCommand]
    private void CycleViewMode()
    {
        ViewModeIndex = (ViewModeIndex + 1) % ViewModeLabels.Count;
    }

    /// <summary>列表视图单独走 ListBox 模板,其余三态共用海报卡模板。</summary>
    public bool IsListView => ViewModeIndex == 3;

    [RelayCommand]
    private void SetCategory(string? category)
    {
        if (category is not null)
        {
            Category = category;
            foreach (var chip in CategoryChips)
            {
                chip.SetSelected(chip.Name == Category);
            }

            ApplyFilters();
        }
    }

    [RelayCommand]
    private void SetGenre(string? genre)
    {
        SelectedGenre = SelectedGenre == genre ? null : genre;
        foreach (var chip in GenreChips)
        {
            chip.SetSelected(chip.Name == SelectedGenre);
        }

        ApplyFilters();
    }

    [RelayCommand]
    private void ApplyFilters() => RebuildVisible();

    /// <summary>详情页收藏开关:剧集收藏整个系列。</summary>
    public void ToggleFavorite(CinemaCardViewModel card)
    {
        var target = !card.Favorite;
        foreach (var episode in card.Episodes)
        {
            _db.SetFavorite(episode.FilePath, target);
        }

        card.SetFavorite(target);
        if (FilterIndex == 4)
        {
            ApplyFilters();
        }
    }

    /// <summary>播放窗口关闭后刷新观看状态(重建卡片,保留选中)。</summary>
    public void RefreshProgress()
    {
        var selectedPath = Selected?.Head.FilePath;
        Reload();
        if (selectedPath is not null)
        {
            Selected = Cards.FirstOrDefault(c => c.Head.FilePath == selectedPath);
        }
    }

    /// <summary>海报/背景懒加载:内存缓存 → 网络 → 位图回 UI 线程。</summary>
    public void LoadImageAsync(string? url, Action<Bitmap?> done)
    {
        if (string.IsNullOrEmpty(url))
        {
            done(null);
            return;
        }

        if (_imageCache.TryGetValue(url, out var cached))
        {
            done(cached);
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _posterGate.WaitAsync();
                try
                {
                    var bytes = await _http.GetByteArrayAsync(url);
                    return bytes.Length == 0 ? null : new Bitmap(new MemoryStream(bytes));
                }
                finally
                {
                    _posterGate.Release();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }).ContinueWith(t =>
        {
            var bitmap = t.Result;
            _imageCache[url] = bitmap;
            if (bitmap is not null)
            {
                Dispatcher.UIThread.Post(() => done(bitmap));
            }
        });
    }

    public void Reload()
    {
        var movies = _db.GetAll();
        var progressMap = _playback.GetAll();

        Cards.Clear();
        foreach (var group in movies
                     .GroupBy(m => m.IsSeries ? m.SeriesTitle ?? m.Title : null)
                     .OrderBy(g => g.Key, StringComparer.CurrentCulture))
        {
            var card = group.Key is null
                ? new CinemaCardViewModel(group.First(), null, PlayEpisode, SelectCard, ToggleFavorite)
                : new CinemaCardViewModel(group.ToList(), PlayEpisode, SelectCard, ToggleFavorite);
            card.SetProgress(progressMap);
            Cards.Add(card);
        }

        RebuildGenres();
        RebuildContinue(progressMap);
        RebuildVisible();
        TmdbApiKey = _settings.Load().TmdbApiKey ?? string.Empty;
        OnPropertyChanged(nameof(HasCards));
        OnPropertyChanged(nameof(HasContinue));
    }

    private void SelectCard(CinemaCardViewModel card) => Selected = card;

    private void RebuildGenres()
    {
        GenreChips.Clear();
        foreach (var genre in Cards
                     .SelectMany(c => (c.GenresText ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries))
                     .Select(g => g.Trim())
                     .Where(g => g.Length > 0)
                     .GroupBy(g => g)
                     .OrderByDescending(g => g.Count())
                     .Take(12)
                     .Select(g => g.Key))
        {
            GenreChips.Add(new CinemaChipViewModel(genre, genre == SelectedGenre,
                chip => SetGenre(chip.Name)));
        }
    }

    private void RebuildContinue(IReadOnlyDictionary<string, PlaybackPosition> progressMap)
    {
        ContinueWatching.Clear();
        var resumable = Cards
            .Where(c => c.ResumeTarget is not null && c.Resume is not null)
            .Select(c => (
                Card: c,
                At: progressMap.TryGetValue(c.ResumeTarget!.FilePath, out var p) ? p.UpdatedAtMs : 0L))
            .OrderByDescending(x => x.At)
            .Take(12);
        foreach (var (card, _) in resumable)
        {
            ContinueWatching.Add(card);
        }
    }

    private void RebuildVisible()
    {
        var query = SearchText.Trim();
        IEnumerable<CinemaCardViewModel> cards = Cards;

        if (Category == "电影")
        {
            cards = cards.Where(c => !c.IsSeries);
        }
        else if (Category == "电视剧")
        {
            cards = cards.Where(c => c.IsSeries);
        }
        else if (Category == "未匹配")
        {
            cards = cards.Where(c => !c.Matched);
        }

        if (SelectedGenre is { } genre)
        {
            cards = cards.Where(c => (c.GenresText ?? "").Contains(genre));
        }

        if (FilterIndex == 1)
        {
            cards = cards.Where(c => !c.IsWatched && !c.IsWatching);
        }
        else if (FilterIndex == 2)
        {
            cards = cards.Where(c => c.IsWatching);
        }
        else if (FilterIndex == 3)
        {
            cards = cards.Where(c => c.IsWatched);
        }
        else if (FilterIndex == 4)
        {
            cards = cards.Where(c => c.Favorite);
        }

        if (query.Length > 0)
        {
            var q = query.ToLowerInvariant();
            cards = cards.Where(c => c.SearchText.Contains(q));
        }

        cards = SortIndex switch
        {
            0 => cards.OrderByDescending(c => c.Head.AddedAt).ThenBy(c => c.Title),
            1 => cards.OrderBy(c => c.Title, StringComparer.CurrentCulture),
            2 => cards.OrderByDescending(c => c.Year ?? 0),
            3 => cards.OrderByDescending(c => c.Rating ?? 0),
            4 => cards.OrderByDescending(c => c.RuntimeMinutes ?? 0),
            _ => cards,
        };

        VisibleCards.Clear();
        foreach (var card in cards)
        {
            VisibleCards.Add(card);
        }

        StatusLine = $"{VisibleCards.Count} 张卡片 · {Cards.Count} 项入库";
    }
}
