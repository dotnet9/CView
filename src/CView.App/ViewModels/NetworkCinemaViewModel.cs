using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Content.Cinema;
using CView.Content.Resources;
using CView.Infrastructure.Library;
using CView.Infrastructure.NetworkCinema;
using CView.Infrastructure.Playback;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Resources;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>网络影院海报墙上的一张卡:跨源归并条目,海报懒加载。</summary>
public sealed partial class NCItemViewModel(NCItem item, NetworkCinemaViewModel host) : ObservableObject
{
    public NCItem Item { get; private set; } = item;

    public string Slug => Item.Slug;
    public string Title => Item.Title;
    public int? Year => Item.Year;
    public string Category => Item.Category;
    public bool IsSeries => Item.IsSeries;
    public string? Overview => Item.Overview;
    public string? Genres => Item.Genres;
    public double? Rating => Item.Rating;

    /// <summary>来源数角标(≥2 才显「N 源」)。</summary>
    public int SourceCount => Item.Sources.Count;

    public string SourceLine =>
        $"{Item.SourceNames}{(Item.MaxEpisodes > 1 ? $" · {Item.MaxEpisodes} 集" : string.Empty)}";

    public string RatingText => Item.Rating is null or 0 ? string.Empty : $"★{Item.Rating:0.0}";

    public bool HasRating => RatingText.Length > 0;

    /// <summary>右上角标:多源显「N 源」,否则多集显「N 集」。</summary>
    public string BadgeText => SourceCount > 1
        ? $"{SourceCount}源"
        : Item.MaxEpisodes > 1 ? $"{Item.MaxEpisodes}集" : string.Empty;

    public bool HasBadge => BadgeText.Length > 0;

    public string MetaLine => string.Join(" · ",
        new[] { Item.Year?.ToString(), Item.Category, Item.Area }
            .Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>更新日历的一行时间(MM-dd HH:mm)。</summary>
    public string UpdatedLine => DateTimeOffset.FromUnixTimeMilliseconds(Item.UpdatedAtMs)
        .ToLocalTime().ToString("MM-dd HH:mm");

    public string DayKey => DateTimeOffset.FromUnixTimeMilliseconds(Item.UpdatedAtMs)
        .ToLocalTime().ToString("yyyy-MM-dd");

    [ObservableProperty]
    public partial Bitmap? Poster { get; private set; }

    [ObservableProperty]
    public partial bool IsFollowed { get; set; }

    /// <summary>卡片挂上视觉树后请求海报(4 并发 gate 在 host)。</summary>
    public void RequestPoster() => host.LoadPosterAsync(this);

    /// <summary>单击进详情。</summary>
    public void OpenDetail() => _ = host.OpenDetailAsync(this);

    internal void SetItem(NCItem item)
    {
        Item = item;
        Poster = null;
        OnPropertyChanged(nameof(SourceCount));
        OnPropertyChanged(nameof(SourceLine));
        OnPropertyChanged(nameof(RatingText));
        OnPropertyChanged(nameof(MetaLine));
        OnPropertyChanged(nameof(UpdatedLine));
    }

    internal void SetPoster(Bitmap? bitmap) => Poster = bitmap;
}

/// <summary>
/// 网络影院:把资源模块里启用的 CMS 影视源聚合成电影/电视剧海报墙——
/// 同名条目跨源归并(「N 源」),详情页选源选线,TMDB 补全,关注与更新日历。
/// 源管理仍在「网络资源」模块,这里只聚合与播放。
/// </summary>
public partial class NetworkCinemaViewModel : ObservableObject
{
    private readonly NetworkCinemaDatabase _db;
    private readonly ResourceDatabase _sources;
    private readonly SettingsStore _settings;
    private readonly PlaybackProgressStore _playback;
    private readonly SemaphoreSlim _posterGate = new(4, 4);
    private readonly ConcurrentDictionary<string, Bitmap?> _posterCache = new();

    public NetworkCinemaViewModel(NetworkCinemaDatabase database, ResourceDatabase sources,
        SettingsStore settings, PlaybackProgressStore playback)
    {
        _db = database;
        _sources = sources;
        _settings = settings;
        _playback = playback;
        _db.Initialize();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; set; } = () => throw new InvalidOperationException("播放工厂未注入");

    /// <summary>分集请求播放(标题 + 直链 + 进度键);由视图转成播放会话。</summary>
    public event EventHandler<(string Title, Uri Url, string ProgressKey)>? PlayRequested;

    public ObservableCollection<NCItemViewModel> Cards { get; } = new();
    public ObservableCollection<NCItemViewModel> VisibleCards { get; } = new();
    public ObservableCollection<CinemaChipViewModel> CategoryChips { get; } = new();
    public ObservableCollection<CalendarDayGroup> CalendarDays { get; } = new();

    [ObservableProperty]
    public partial NCItemViewModel? Selected { get; set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "点「刷新聚合」抓取全部已启用站点;源管理在网络资源模块。";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Category { get; set; } = "全部";

    [ObservableProperty]
    public partial bool IsCalendarMode { get; set; }

    public bool HasCards => Cards.Count > 0;
    public bool HasCalendar => CalendarDays.Count > 0;

    /// <summary>详情:选源芯片 + 当前源分集 + 关注。</summary>
    public ObservableCollection<CinemaChipViewModel> SourceChips { get; } = new();
    public ObservableCollection<NCEpisodeItem> Episodes { get; } = new();

    [ObservableProperty]
    public partial NCSource? SelectedSource { get; set; }

    [ObservableProperty]
    public partial string DetailMeta { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FollowLabel { get; set; } = "☆ 关注";

    [ObservableProperty]
    public partial bool IsLoadingDetail { get; set; }

    public NetworkCinemaDatabase Db => _db;

    public NetworkCinemaViewModel BuildCategories()
    {
        CategoryChips.Clear();
        foreach (var name in new[] { "全部", "电影", "电视剧", "关注", "继续观看" })
        {
            CategoryChips.Add(new CinemaChipViewModel(name, name == "全部",
                chip => SetCategory(chip.Name)));
        }

        return this;
    }

    public void SetCategory(string category)
    {
        Category = category;
        if (category == "继续观看")
        {
            RebuildContinueWatching();
        }

        RebuildVisible();
    }

    /// <summary>刷新聚合:逐源拉分类 → 找电影/电视剧类目 → 拉前几页摘要入库归并。</summary>
    [RelayCommand]
    public async Task RefreshAggregatesAsync()
    {
        var sources = _sources.GetSources();
        if (sources.Count == 0)
        {
            StatusLine = "还没有站点源;先到「网络资源」添加 CMS 接口站点。";
            return;
        }

        IsBusy = true;
        var nowMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        var totalInserted = 0;
        var totalMerged = 0;
        try
        {
                foreach (var source in sources)
                {
                    var client = new CmsClient(source.ApiUrl);
                    try
                    {
                        var categories = await client.GetCategoriesAsync();
                        // 电影/电视剧类目按名字启发:含「电视/剧/连续」算剧集;
                        // 站点没分类时全部归「电影」。
                        var series = categories.Where(c => SeriesCategory(c.Name)).ToList();
                        var movies = categories.Where(c => !SeriesCategory(c.Name) && MovieCategory(c.Name)).ToList();
                        if (movies.Count == 0 && series.Count == 0)
                        {
                            movies.Add(new CmsCategory(0, "全部"));
                        }

                        foreach (var category in movies)
                        {
                            var pulled = await PullCategoryAsync(client, source, "电影", category.Id, nowMs);
                            totalInserted += pulled.Item1;
                            totalMerged += pulled.Item2;
                        }

                        foreach (var category in series)
                        {
                            var pulled = await PullCategoryAsync(client, source, "电视剧", category.Id, nowMs);
                            totalInserted += pulled.Item1;
                            totalMerged += pulled.Item2;
                        }
                    }
                    catch (Exception ex)
                    {
                        StatusLine = $"{source.Name} 抓取失败:{ex.Message}";
                    }
                }

                Reload();
                StatusLine = $"聚合完成:新增 {totalInserted},归并更新 {totalMerged};共 {Cards.Count} 部";
            }
            finally
            {
                IsBusy = false;
            }
    }

    /// <summary>单源单分类拉前 2 页摘要;返回(新增, 归并)。</summary>
    private async Task<(int Inserted, int Merged)> PullCategoryAsync(CmsClient client,
        CView.Infrastructure.Resources.ResourceSource source, string category, int categoryId, long nowMs)
    {
        var inserted = 0;
        var merged = 0;
        foreach (var page in new[] { 1, 2 })
        {
            try
            {
                var result = await client.GetVodListAsync(page, categoryId == 0 ? null : categoryId);
                var (i, m) = _db.UpsertSummaries(source.Id, source.Name, category,
                    result.Items.Select(v => (v.Id, v.Name, v.Pic, v.Remarks, ParseYear(v.Year))).ToList(),
                    nowMs);
                inserted += i;
                merged += m;
                if (result.Items.Count == 0)
                {
                    break;
                }
            }
            catch (Exception)
            {
                break;
            }
        }

        return (inserted, merged);
    }

    private static int? ParseYear(string? year) =>
        int.TryParse(year?[^4..], out var value) && value is >= 1900 and <= 2100 ? value : null;

    private static bool SeriesCategory(string name) =>
        name.Contains("电视") || name.Contains("剧") || name.Contains("连续");

    private static bool MovieCategory(string name) =>
        name.Contains("电影") || name.Contains("影片") || name.Contains("影院") || name.Length == 0;

    /// <summary>全库重建卡片(聚合/详情写回后调用)。</summary>
    public void Reload()
    {
        var follows = _db.GetFollows().Select(f => f.TitleNorm).ToHashSet();
        Cards.Clear();
        foreach (var item in _db.GetAll())
        {
            Cards.Add(new NCItemViewModel(item, this) { IsFollowed = follows.Contains(item.TitleNorm) });
        }

        OnPropertyChanged(nameof(HasCards));
        RebuildVisible();
    }

    private void RebuildVisible()
    {
        IEnumerable<NCItemViewModel> cards = Cards;
        if (Category == "电影")
        {
            cards = cards.Where(c => !c.IsSeries);
        }
        else if (Category == "电视剧")
        {
            cards = cards.Where(c => c.IsSeries);
        }
        else if (Category == "关注")
        {
            cards = cards.Where(c => c.IsFollowed);
        }
        else if (Category == "继续观看")
        {
            cards = cards.Where(HasContinueProgress);
        }

        if (SearchText.Trim().Length > 0)
        {
            var q = SearchText.Trim().ToLowerInvariant();
            cards = cards.Where(c => c.Title.ToLowerInvariant().Contains(q)
                || (c.Item.Actors ?? string.Empty).ToLowerInvariant().Contains(q));
        }

        VisibleCards.Clear();
        foreach (var card in cards)
        {
            VisibleCards.Add(card);
        }

        StatusLine = $"{VisibleCards.Count} 部 · 库内 {Cards.Count}";
    }

    /// <summary>继续观看口径:该条目任一分集有可续播进度。</summary>
    private bool HasContinueProgress(NCItemViewModel card)
    {
        foreach (var group in LoadPlayGroups(card.Item))
        {
            for (var i = 0; i < group.Episodes.Count; i++)
            {
                var pos = _playback.GetResumable(ProgressKey(card.Item.Slug, group.GroupIndex, i));
                if (pos is not null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    [RelayCommand]
    private async Task ApplyFiltersAsync()
    {
        await Task.CompletedTask;
        RebuildVisible();
    }

    // —— 详情:选源 → 拉详情(缓存优先,失败换源) → 分集 + 播放 ——

    /// <summary>打开详情侧栏(点卡片)。</summary>
    public async Task OpenDetailAsync(NCItemViewModel card)
    {
        Selected = card;
        _currentSlug = card.Slug;
        DetailMeta = BuildMetaLine(card.Item);
        FollowLabel = card.IsFollowed ? "♥ 已关注" : "☆ 关注";
        RebuildSourceChips(card.Item);
        Episodes.Clear();
        IsLoadingDetail = true;
        try
        {
            // 已有播放缓存且覆盖首选源 → 直接用;否则拉详情补全。
            var cached = LoadPlayGroups(card.Item);
            if (SelectedSource is { } source && cached.FirstOrDefault(g => g.SourceId == source.SourceId) is { } group)
            {
                FillEpisodes(group);
            }
            else
            {
                await LoadDetailAsync(card.Item);
            }
        }
        finally
        {
            IsLoadingDetail = false;
        }
    }

    /// <summary>选源芯片切换:命中缓存直接展示,否则拉该源详情。</summary>
    public async Task SelectSourceAsync(CinemaChipViewModel chip)
    {
        if (Selected is null || chip.Value is not string sourceId)
        {
            return;
        }

        foreach (var c in SourceChips)
        {
            c.IsSelected = c.Value as string == sourceId;
        }

        SelectedSource = Selected.Item.Sources.FirstOrDefault(s => s.SourceId == sourceId);
        var cached = LoadPlayGroups(Selected.Item)
            .FirstOrDefault(g => g.SourceId == sourceId);
        if (cached is not null)
        {
            FillEpisodes(cached);
            return;
        }

        IsLoadingDetail = true;
        try
        {
            await LoadDetailAsync(Selected.Item, sourceId);
        }
        finally
        {
            IsLoadingDetail = false;
        }
    }

    /// <summary>拉一个源的详情(播放地址+简介)写库并展示。</summary>
    private async Task LoadDetailAsync(NCItem item, string? preferSourceId = null)
    {
        var sources = preferSourceId is null
            ? item.Sources
            : item.Sources.Where(s => s.SourceId == preferSourceId).Concat(
                item.Sources.Where(s => s.SourceId != preferSourceId));
        foreach (var source in sources)
        {
            var api = _sources.GetSources().FirstOrDefault(s => s.Id == source.SourceId);
            if (api is null)
            {
                continue;
            }

            try
            {
                var client = new CmsClient(api.ApiUrl);
                var details = await client.GetDetailAsync([source.VodId]);
                var detail = details.FirstOrDefault();
                if (detail is null)
                {
                    continue;
                }

                var groups = detail.PlayGroups.Select((g, gi) => new NCPlayGroup(
                    source.SourceId, source.SourceName, gi, g.Group,
                    g.Item2.Select((e, ei) => new NCEpisode(e.Item1, e.Item2, gi, ei)).ToList())).ToList();

                // 播放缓存按源合并存库。
                var cache = LoadPlayCache(item) ?? [];
                cache[source.SourceId] = groups;
                _db.UpsertDetail(item.Slug, detail.Overview, detail.Rating > 0 ? detail.Rating : null,
                    detail.CategoryName, detail.Actors, detail.Director, detail.Area,
                    JsonSerializer.Serialize(cache, JsonOpts), DateTimeOffset.Now.ToUnixTimeMilliseconds());

                if (Selected?.Slug == item.Slug)
                {
                    var fresh = _db.GetItem(item.Slug);
                    if (fresh is not null && Selected is { } card)
                    {
                        card.SetItem(fresh);
                        DetailMeta = BuildMetaLine(fresh);
                    }
                }

                if (SelectedSource is null || SelectedSource.SourceId == source.SourceId)
                {
                    SelectedSource ??= item.Sources[0];
                    FillEpisodes(groups.FirstOrDefault(g => g.SourceId == (SelectedSource?.SourceId ?? "")) ?? groups[0]);
                }

                return;
            }
            catch (Exception)
            {
                // 换下一个源。
            }
        }

        StatusLine = "该条目所有源都拉不到详情;稍后重试或换源。";
    }

    /// <summary>TMDB 补全:标题(+年份)搜索,电影/剧各试一次,命中即补海报/简介/评分/类型。</summary>
    [RelayCommand]
    public async Task TmdbFillAsync()
    {
        if (Selected is null)
        {
            return;
        }

        var key = _settings.Load().TmdbApiKey;
        if (string.IsNullOrWhiteSpace(key))
        {
            StatusLine = "先在设置页填 TMDB API Key 再补全。";
            return;
        }

        var item = Selected.Item;
        IsLoadingDetail = true;
        try
        {
            var client = new TmdbClient(key);
            // 两种详情类型无公共基类,海报/简介/评分/类型分分支提取。
            string? overview;
            double? rating;
            string? genres;
            string? posterUrl;
            if (item.IsSeries)
            {
                var search = await client.SearchTvAsync(item.Title, item.Year);
                var hit = search.FirstOrDefault();
                if (hit is null)
                {
                    StatusLine = $"TMDB 没找到「{item.Title}」。";
                    return;
                }

                var detail = await client.GetTvAsync(hit.Id);
                if (detail is null)
                {
                    return;
                }

                (overview, rating, genres, posterUrl) =
                    (detail.Overview, detail.Rating > 0 ? detail.Rating : null,
                     string.Join("/", detail.Genres), detail.PosterUrl);
            }
            else
            {
                var search = await client.SearchMovieAsync(item.Title, item.Year);
                var hit = search.FirstOrDefault();
                if (hit is null)
                {
                    StatusLine = $"TMDB 没找到「{item.Title}」。";
                    return;
                }

                var detail = await client.GetMovieAsync(hit.Id);
                if (detail is null)
                {
                    return;
                }

                (overview, rating, genres, posterUrl) =
                    (detail.Overview, detail.Rating > 0 ? detail.Rating : null,
                     string.Join("/", detail.Genres), detail.PosterUrl);
            }

            _db.UpsertDetail(item.Slug, overview, rating, genres, item.Actors, null, item.Area, null,
                DateTimeOffset.Now.ToUnixTimeMilliseconds());
            if (string.IsNullOrEmpty(_db.GetItem(item.Slug)?.Poster) && posterUrl is not null)
            {
                _db.UpsertPoster(item.Slug, TmdbClient.ImageUrl(posterUrl));
            }

            if (_db.GetItem(item.Slug) is { } fresh && Selected is { } card)
            {
                card.SetItem(fresh);
                DetailMeta = BuildMetaLine(fresh);
            }

            StatusLine = $"已按 TMDB 补全「{item.Title}」。";
        }
        catch (Exception ex)
        {
            StatusLine = $"TMDB 补全失败:{ex.Message}";
        }
        finally
        {
            IsLoadingDetail = false;
        }
    }

    /// <summary>当前详情条目的 slug(分集进度键用)。</summary>
    private string _currentSlug = string.Empty;

    private void FillEpisodes(NCPlayGroup group)
    {
        Episodes.Clear();
        foreach (var episode in group.Episodes)
        {
            var progress = _playback.GetResumable(ProgressKey(_currentSlug, group.GroupIndex, episode.Index));
            Episodes.Add(new NCEpisodeItem(
                episode,
                progress is not null ? $"{(int)Math.Round(progress.PositionMs * 100.0 / Math.Max(1, progress.DurationMs))}%" : string.Empty));
        }
    }

    private void RebuildSourceChips(NCItem item)
    {
        SourceChips.Clear();
        var first = true;
        foreach (var source in item.Sources)
        {
            var captured = source;
            SourceChips.Add(new CinemaChipViewModel(
                $"{source.SourceName}({source.EpisodeCount}集)", first,
                chip => _ = SelectSourceAsync(chip), captured.SourceId));
            first = false;
        }

        SelectedSource = item.Sources.FirstOrDefault();
    }

    private static string BuildMetaLine(NCItem item) => string.Join(" · ",
        new[]
        {
            item.Year?.ToString(),
            item.Category,
            item.Area,
            item.Rating is > 0 ? $"★{item.Rating:0.0}" : null,
            item.Genres,
        }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>播放一集:直链 + 进度键发出;视图转播放会话。</summary>
    public void PlayEpisode(NCEpisodeItem episode)
    {
        if (Selected is null || SelectedSource is null || string.IsNullOrEmpty(episode.Episode.Url))
        {
            StatusLine = "该分集没有可用播放地址;换源试试。";
            return;
        }

        var key = ProgressKey(Selected.Slug, episode.Episode.GroupIndex, episode.Episode.Index);
        PlayRequested?.Invoke(this,
            ($"{Selected.Title} · {episode.Episode.Title}", new Uri(episode.Episode.Url), key));
    }

    [RelayCommand]
    private void ToggleFollow()
    {
        if (Selected is null)
        {
            return;
        }

        var target = !Selected.IsFollowed;
        _db.SetFollow(Selected.Item.TitleNorm, Selected.Title, target);
        Selected.IsFollowed = target;
        FollowLabel = target ? "♥ 已关注" : "☆ 关注";
        if (Category == "关注")
        {
            RebuildVisible();
        }
    }

    // —— 更新日历:近 14 天有更新的条目按天归组 ——

    [RelayCommand]
    public void OpenCalendar()
    {
        IsCalendarMode = true;
        CalendarDays.Clear();
        var nowMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        var groups = _db.GetRecent(14, nowMs)
            .GroupBy(i => DateTimeOffset.FromUnixTimeMilliseconds(i.UpdatedAtMs).ToLocalTime().ToString("MM-dd"))
            .OrderByDescending(g => g.Key);
        foreach (var day in groups)
        {
            CalendarDays.Add(new CalendarDayGroup(day.Key,
                day.Select(i => new NCItemViewModel(i, this)).ToList()));
        }

        OnPropertyChanged(nameof(HasCalendar));
    }

    [RelayCommand]
    public void CloseCalendar() => IsCalendarMode = false;

    /// <summary>重建「继续观看」分类的卡片集合(进度键 → 条目)。</summary>
    private void RebuildContinueWatching()
    {
        // 有进度的分集键前缀 nc: → 反查条目。保持轻量:只看库内条目的分集缓存。
        foreach (var card in Cards)
        {
            _ = HasContinueProgress(card);
        }
    }

    // —— 海报懒加载(资源模块同款 4 并发) ——

    public void LoadPosterAsync(NCItemViewModel card)
    {
        if (card.Poster is not null || card.Item.Poster is null)
        {
            return;
        }

        if (_posterCache.TryGetValue(card.Slug, out var cached))
        {
            card.SetPoster(cached);
            return;
        }

        _ = Task.Run(async () =>
        {
            await _posterGate.WaitAsync();
            try
            {
                using var response = await _http.GetAsync(card.Item.Poster);
                await using var stream = await response.Content.ReadAsStreamAsync();
                var bitmap = new Bitmap(stream);
                _posterCache[card.Slug] = bitmap;
                await Dispatcher.UIThread.InvokeAsync(() => card.SetPoster(bitmap));
            }
            catch (Exception)
            {
                _posterCache[card.Slug] = null;
            }
            finally
            {
                _posterGate.Release();
            }
        });
    }

    /// <summary>详情侧栏海报(同管线,直接回调位图)。</summary>
    public void LoadDetailPosterAsync(string url, Action<Bitmap?> done)
    {
        if (_posterCache.TryGetValue($"detail:{url}", out var cached))
        {
            done(cached);
            return;
        }

        _ = Task.Run(async () =>
        {
            await _posterGate.WaitAsync();
            try
            {
                using var response = await _http.GetAsync(url);
                await using var stream = await response.Content.ReadAsStreamAsync();
                var bitmap = new Bitmap(stream);
                _posterCache[$"detail:{url}"] = bitmap;
                await Dispatcher.UIThread.InvokeAsync(() => done(bitmap));
            }
            catch (Exception)
            {
                await Dispatcher.UIThread.InvokeAsync(() => done(null));
            }
            finally
            {
                _posterGate.Release();
            }
        });
    }

    /// <summary>播放窗口回写的分集进度(nc:slug:group:ep 键)。</summary>
    public void SaveProgress(string progressKey, long positionMs, long durationMs) =>
        _playback.Save(progressKey, positionMs, durationMs);

    private readonly HttpClient _http = new();

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    private static string ProgressKey(string slug, int groupIndex, int episodeIndex) =>
        $"nc:{slug}:{groupIndex}:{episodeIndex}";

    /// <summary>播放缓存读库:sourceId → 分组列表。</summary>
    private Dictionary<string, List<NCPlayGroup>>? LoadPlayCache(NCItem item)
    {
        if (string.IsNullOrEmpty(item.PlayJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, List<NCPlayGroup>>>(item.PlayJson, JsonOpts);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private List<NCPlayGroup> LoadPlayGroups(NCItem item) =>
        LoadPlayCache(item)?.SelectMany(kv => kv.Value).ToList() ?? [];
}

/// <summary>一个源的播放分组(缓存与分集行共用)。</summary>
public sealed record NCPlayGroup(string SourceId, string SourceName, int GroupIndex, string GroupName,
    IReadOnlyList<NCEpisode> Episodes);

/// <summary>一集:标题 + 直链 + 定位(组/集序号,进度键用)。</summary>
public sealed record NCEpisode(string Title, string Url, int GroupIndex, int Index);

/// <summary>详情页分集行。</summary>
public sealed record NCEpisodeItem(NCEpisode Episode, string ProgressText)
{
    public bool HasProgress => ProgressText.Length > 0;
}

/// <summary>更新日历的一天。</summary>
public sealed record CalendarDayGroup(string Day, IReadOnlyList<NCItemViewModel> Items);
