using System.Collections.ObjectModel;
using CView.Infrastructure.Caching;
using CView.Infrastructure.Messaging;
using CView.Infrastructure.Music;
using CView.Modules.Music.Domain.Library;
using CView.Modules.Music.Domain.Radio;
using CView.Modules.Music.Domain.Search;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.ViewModels.Contracts;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Player;
using CView.Modules.Music.ViewModels.Rows.Cards;
using CView.Modules.Music.ViewModels.Rows;
using CodeWF.Toolkit.EventBus;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Pages;

/// <summary>
/// 在线搜歌页(原型 searchView):顶栏搜索框是唯一入口——输入即过滤当前结果,回车落本页真搜;
/// 本地曲库与各搜歌源的结果同列,来源芯片切范围,搜索历史与推荐歌手给入口;骨架/空态/错误态三态。
/// 播放、插播、同步搜索框都发总线事件;本地结果行的专辑/歌手/歌单动作经 <see cref="IMusicLibraryActions" /> 回到库。
/// </summary>
public sealed partial class MusicSearchViewModel : ObservableObject, IMusicPage, IDisposable
{
    /// <summary>单源在线检索的等待上限(「全部来源」时不让一个挂掉的源拖住整页;超时的源按失败计)。</summary>
    private static readonly TimeSpan OnlineSearchCap = TimeSpan.FromSeconds(8);

    // 推荐歌手:预设歌手 × 搜索(GD api 仅 search/url/pic/lyric 四端点,实测 types=toplist 不支持)。
    private static readonly string[] RecommendArtists =
        ["周杰伦", "林俊杰", "邓紫棋", "陈奕迅", "五月天", "Taylor Swift", "薛之谦", "张惠妹", "Coldplay", "李荣浩"];

    private readonly ITrackLibrary _library;
    private readonly MusicLibraryRoot _root;
    private readonly IStationDirectory _directory;
    private readonly ISearchHistory _history;
    private readonly IMusicLibraryActions _actions;
    private readonly IEventBus _eventBus;
    private readonly EventBusSubscriptions _subscriptions;

    public MusicSearchViewModel(ITrackLibrary library, MusicLibraryRoot root, IMusicLibraryActions actions,
        IStationDirectory directory, ISearchHistory history, IEventBus eventBus)
    {
        _library = library;
        _root = root;
        _actions = actions;
        _directory = directory;
        _history = history;
        _eventBus = eventBus;
        _subscriptions = new EventBusSubscriptions(eventBus);
        _subscriptions.Add<NowPlayingChangedEvent>(e => Highlight(e.Item));
    }

    public bool Matches(string category) => category == MusicPageState.Search;

    /// <summary>进搜歌页装载(来源芯片/历史/推荐;没有任何结果时默认搜首位推荐歌手开屏)。</summary>
    public void Load(string category) => Activate();

    /// <summary>解除总线订阅(容器销毁这棵对象图时调用)。</summary>
    public void Dispose() => _subscriptions.Dispose();

    /// <summary>统一搜索结果行(本地曲库在前,其后按源顺序接在线结果;来源列区分)。</summary>
    public ObservableCollection<SearchResultRowViewModel> SearchResults { get; } = [];

    /// <summary>来源芯片(全部来源 / 本地曲库 / 各搜歌源)。</summary>
    public ObservableCollection<CategoryChipViewModel> SearchChips { get; } = [];

    /// <summary>搜索历史芯片(库内 app_kv;有命中的搜索记一条)。</summary>
    public ObservableCollection<string> SearchHistoryChips { get; } = [];

    /// <summary>推荐歌手芯片(进页默认搜首位歌手开屏;点击换歌手)。</summary>
    public ObservableCollection<CategoryChipViewModel> RecommendChips { get; } = [];

    public bool HasRecommendChips => RecommendChips.Count > 0;
    public bool HasSearchHistory => SearchHistoryChips.Count > 0;

    /// <summary>当前来源范围(null = 全部来源;local = 仅本地曲库;其余 = 搜歌源 id)。</summary>
    private string? _scope;

    /// <summary>搜索纪元:每次发起搜索自增;落后纪元的结果直接丢弃(新搜索取代在飞请求,防乱序覆盖)。</summary>
    private int _searchEpoch;

    private bool _isSearching;
    private string _liveFilter = string.Empty;
    private string _searchError = string.Empty;
    private string? _selectedRecommendKey;
    private int _failedSourceCount;

    /// <summary>本次实际执行的搜索词(空 = 还没搜过;页面只剩历史/推荐芯片)。</summary>
    [ObservableProperty]
    public partial string SearchQuery { get; private set; } = string.Empty;

    public bool ShowSearchLoading => _isSearching;

    public bool ShowSearchError => _searchError.Length > 0;

    public string SearchError => _searchError;

    /// <summary>还没搜过(进页瞬间;推荐开屏装载前的一小段)。</summary>
    public bool ShowSearchWelcome =>
        !_isSearching && !ShowSearchError && SearchQuery.Length == 0 && SearchResults.Count == 0;

    /// <summary>空态:搜过(或实时过滤后)一行都不剩。</summary>
    public bool ShowSearchEmpty =>
        !_isSearching && !ShowSearchError && !ShowSearchWelcome && VisibleSearchCount == 0;

    public bool HasSearchResults => SearchResults.Count > 0;

    /// <summary>实时过滤后仍可见的行数(空态判据)。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSearchEmpty))]
    public partial int VisibleSearchCount { get; private set; }

    /// <summary>结果说明行(原型 results-note):有结果报计数,没结果提示来源标签约定。</summary>
    public string SearchNote => HasSearchResults
        ? Tr.F(Lang.Search.NoteResultsFormat, SearchResults.Count)
        : Tr.R(Lang.Search.NoteIdle);

    /// <summary>部分在线源失败的说明(全部失败走错误态;有成功的源才在这里提示)。</summary>
    public string SearchFailureNote => _failedSourceCount > 0 && !ShowSearchError
        ? Tr.F(Lang.Search.PartialFailureFormat, _failedSourceCount)
        : string.Empty;

    /// <summary>搜索状态一次广播(装载/错误/空态/说明行互相牵连,统一刷新)。</summary>
    private void NotifySearchState()
    {
        OnPropertyChanged(nameof(ShowSearchLoading));
        OnPropertyChanged(nameof(ShowSearchError));
        OnPropertyChanged(nameof(SearchError));
        OnPropertyChanged(nameof(ShowSearchWelcome));
        OnPropertyChanged(nameof(ShowSearchEmpty));
        OnPropertyChanged(nameof(HasSearchResults));
        OnPropertyChanged(nameof(SearchNote));
        OnPropertyChanged(nameof(SearchFailureNote));
    }

    // —— 进页装载 ——

    /// <summary>进搜歌页装载:来源芯片/历史芯片/推荐芯片装一次;没有任何结果时默认搜首位推荐歌手开屏。</summary>
    public void Activate()
    {
        RebuildSearchChips();
        RefreshSearchHistory();
        if (RecommendChips.Count == 0)
        {
            foreach (var artist in RecommendArtists)
            {
                RecommendChips.Add(new CategoryChipViewModel(artist, artist) { Command = ApplyRecommendCommand });
            }

            OnPropertyChanged(nameof(HasRecommendChips));
        }

        if (SearchResults.Count == 0 && SearchQuery.Length == 0 && !_isSearching)
        {
            _ = RunRecommendAsync(RecommendArtists[0]);
        }
    }

    /// <summary>语言切换:来源芯片的「全部来源/本地曲库」重译。</summary>
    public void RefreshLocalized() => RebuildSearchChips();

    // —— 搜索 ——

    /// <summary>
    /// 执行统一搜索:本地库即时命中 + 范围内的搜歌源并发检索(单源 8 秒封顶,失败源计入说明行);
    /// 全部在线源失败落错误态(可重试)。空词等于清空搜索(回历史/推荐开屏态)。
    /// </summary>
    public async Task RunSearchAsync(string query)
    {
        var keyword = query.Trim();
        if (keyword.Length == 0)
        {
            ResetSearch();
            return;
        }

        var epoch = ++_searchEpoch;
        SearchQuery = keyword;
        _searchError = string.Empty;
        _failedSourceCount = 0;
        _isSearching = true;
        _liveFilter = string.Empty;
        _selectedRecommendKey = null;
        SyncRecommendChipSelection();
        NotifySearchState();

        IReadOnlyList<MusicTrack> localHits = _scope is null or "local"
            ? await Task.Run(() => _library.Search(keyword, 50))
            : [];

        var pending = SearchSourcesInScope()
            .Select(source => (Source: source, Task: SearchSourceAsync(source, keyword)))
            .ToList();
        foreach (var entry in pending)
        {
            // 超时后不再等待的任务若以异常收尾,在此观察掉,免得冒成 UnobservedTaskException。
            _ = entry.Task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        }

        if (pending.Count > 0)
        {
            await Task.WhenAny(Task.WhenAll(pending.Select(p => p.Task)), Task.Delay(OnlineSearchCap));
        }

        if (epoch != _searchEpoch)
        {
            return; // 期间又发起了新搜索:本次结果作废。
        }

        var gathered = pending.Select(p => p.Task.IsCompletedSuccessfully
            ? p.Task.Result
            : (p.Source, (IReadOnlyList<OnlineSong>?)null, p.Task.IsFaulted
                ? p.Task.Exception?.GetBaseException().Message ?? Tr.R(Lang.Search.Timeout)
                : Tr.R(Lang.Search.Timeout))).ToList();
        _isSearching = false;
        FillSearchResults(localHits, gathered);
        var responded = gathered.Count(g => g.Item2 is not null);
        _failedSourceCount = gathered.Count - responded;
        if (pending.Count > 0 && responded == 0)
        {
            _searchError = Tr.F(Lang.Search.FailedFormat, gathered[0].Item3);
            Post(Tr.F(Lang.Status.OnlineSearchFailedFormat, gathered[0].Item3));
        }
        else
        {
            if (SearchResults.Count > 0 || responded > 0)
            {
                _history.Add(keyword); // QQ 音乐式搜索历史:有命中(或在线源有应答)记一条。
                RefreshSearchHistory();
            }

            Post(Tr.F(Lang.Status.SearchDoneFormat, SearchResults.Count), notify: false);
        }

        NotifySearchState();
    }

    /// <summary>清空搜索(顶栏清空后回车):回历史/推荐开屏态,结果与错误一并清掉。</summary>
    public void ResetSearch()
    {
        _searchEpoch++;
        SearchResults.Clear();
        SearchQuery = string.Empty;
        _searchError = string.Empty;
        _failedSourceCount = 0;
        _isSearching = false;
        _liveFilter = string.Empty;
        VisibleSearchCount = 0;
        NotifySearchState();
        Activate();
    }

    /// <summary>输入即过滤(原型 applySearchFilter):只筛当前结果行不发请求;回车才真正搜索。</summary>
    public void ApplySearchFilter(string text)
    {
        _liveFilter = text.Trim();
        var visible = 0;
        foreach (var row in SearchResults)
        {
            row.IsVisible = row.Matches(_liveFilter);
            if (row.IsVisible)
            {
                visible++;
            }
        }

        VisibleSearchCount = visible;
        OnPropertyChanged(nameof(ShowSearchEmpty));
    }

    /// <summary>来源范围内的搜歌源(全部来源 = 所有搜歌源;本地曲库 = 无;其余 = 该 id 的搜歌源)。</summary>
    private List<MusicSource> SearchSourcesInScope() => _scope switch
    {
        "local" => [],
        null => _directory.Sources().Where(s => MusicSourceKinds.IsSearchKind(s.Kind)).ToList(),
        var scopeId => _directory.Sources()
            .Where(s => MusicSourceKinds.IsSearchKind(s.Kind) && s.Id.ToString() == scopeId)
            .ToList(),
    };

    /// <summary>单源检索(进程内缓存命中秒回;异常转成结果元组,调用方按源计数)。</summary>
    private static async Task<(MusicSource Source, IReadOnlyList<OnlineSong>? Songs, string Error)> SearchSourceAsync(
        MusicSource source, string keyword)
    {
        try
        {
            var provider = MusicSourceProviders.Resolve(source.Kind);
            if (provider is null || !provider.SupportsSearch)
            {
                return (source, null, Tr.F(Lang.Player.UnknownSourceKindFormat, source.Kind));
            }

            var config = MusicSourceConfig.FromSource(source);
            var cacheKey = MusicCacheKeys.Search(config.Kind, config.Url, keyword);
            if (MemoryStore.Shared.Get<IReadOnlyList<OnlineSong>>(cacheKey) is { } cached)
            {
                return (source, cached, string.Empty);
            }

            var songs = await provider.SearchAsync(config, keyword, CancellationToken.None);
            MemoryStore.Shared.Set(cacheKey, songs);
            return (source, songs, string.Empty);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
            return (source, null, ex.Message);
        }
    }

    /// <summary>结果落列表:本地行在前(带时长),其后按源顺序接在线行(带源配置供封面/起播解析)。</summary>
    private void FillSearchResults(IReadOnlyList<MusicTrack> local,
        IReadOnlyList<(MusicSource Source, IReadOnlyList<OnlineSong>? Songs, string Error)> online)
    {
        SearchResults.Clear();
        var index = 0;
        foreach (var track in local)
        {
            SearchResults.Add(new SearchResultRowViewModel(_root.ItemOf(track),
                index++, Tr.R(Lang.Category.LocalLibrary), PlayFrom, durationMs: track.DurationMs,
                queueNext: QueueNext)
            {
                Track = track,
            });
        }

        foreach (var (source, songs, _) in online)
        {
            if (songs is null)
            {
                continue;
            }

            var config = MusicSourceConfig.FromSource(source);
            foreach (var song in songs)
            {
                var item = new NowPlayingItem(song.Name, song.Artist, song.Album,
                    Kind: NowPlayingKinds.Online, OnlineRef: song, OnlineSource: config);
                SearchResults.Add(new SearchResultRowViewModel(item, index++, source.Name,
                    PlayFrom, online: (config, song), queueNext: QueueNext));
            }
        }

        ApplySearchFilter(_liveFilter);
    }

    // —— 来源范围 / 重试 / 芯片 ——

    /// <summary>来源芯片点击:换范围后用当前搜索词重搜(结果有进程内缓存,换芯片秒回)。</summary>
    public async Task SelectSearchScopeAsync(string? key)
    {
        _scope = key is null or "all" ? null : key;
        SyncSearchChipSelection();
        if (SearchQuery.Length > 0)
        {
            await RunSearchAsync(SearchQuery);
        }
    }

    [RelayCommand]
    private Task SelectSearchScope(string? key) => SelectSearchScopeAsync(key);

    /// <summary>错误态「↻ 重试」:按当前搜索词与范围再来一次。</summary>
    [RelayCommand]
    private Task RetrySearch() => RunSearchAsync(SearchQuery);

    /// <summary>搜索历史/推荐芯片点击:同步顶栏输入框(原型行为)并按该词搜索。</summary>
    public async Task SearchKeywordAsync(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return;
        }

        RequestSearchText(keyword);
        await RunSearchAsync(keyword);
    }

    [RelayCommand]
    private Task SearchHistoryChip(string? keyword) =>
        keyword is null ? Task.CompletedTask : SearchKeywordAsync(keyword);

    /// <summary>清空搜索历史(芯片旁的清空键)。</summary>
    [RelayCommand]
    private void ClearSearchHistory()
    {
        _history.Clear();
        RefreshSearchHistory();
        Post(Tr.R(Lang.Status.HistoryCleared));
    }

    /// <summary>推荐歌手点击:搜该歌手填列表(点播/封面/歌词与搜索结果同管线);同步顶栏输入框。</summary>
    [RelayCommand]
    private Task ApplyRecommend(string? artist) =>
        string.IsNullOrWhiteSpace(artist) ? Task.CompletedTask : RunRecommendAsync(artist, syncSearchBox: true);

    private async Task RunRecommendAsync(string artist, bool syncSearchBox = false)
    {
        _selectedRecommendKey = artist;
        SyncRecommendChipSelection();
        if (syncSearchBox)
        {
            RequestSearchText(artist);
        }

        await RunSearchAsync(artist);
        _selectedRecommendKey = artist; // RunSearchAsync 清了芯片选中;推荐词落回高亮
        SyncRecommendChipSelection();
    }

    private void RebuildSearchChips()
    {
        SearchChips.Clear();
        SearchChips.Add(new CategoryChipViewModel("all", Tr.R(Lang.Sidebar.AllStations)) { Command = SelectSearchScopeCommand });
        SearchChips.Add(new CategoryChipViewModel("local", Tr.R(Lang.Category.LocalLibrary)) { Command = SelectSearchScopeCommand });
        foreach (var source in _directory.Sources().Where(s => MusicSourceKinds.IsSearchKind(s.Kind)))
        {
            SearchChips.Add(new CategoryChipViewModel(source.Id.ToString(), source.Name) { Command = SelectSearchScopeCommand });
        }

        // 范围里的源被删了就回落全部来源。
        if (_scope is { } scope && scope != "local" && SearchChips.All(c => c.Key != scope))
        {
            _scope = null;
        }

        SyncSearchChipSelection();
    }

    private void SyncSearchChipSelection()
    {
        var current = _scope ?? "all";
        foreach (var chip in SearchChips)
        {
            chip.IsCurrent = chip.Key == current;
        }
    }

    private void SyncRecommendChipSelection()
    {
        foreach (var chip in RecommendChips)
        {
            chip.IsCurrent = chip.Key == _selectedRecommendKey;
        }
    }

    private void RefreshSearchHistory()
    {
        SearchHistoryChips.Clear();
        foreach (var keyword in _history.Recent())
        {
            SearchHistoryChips.Add(keyword);
        }

        OnPropertyChanged(nameof(HasSearchHistory));
    }

    // —— 行动作 ——

    /// <summary>点播搜索结果行:整结果列入队(该行起播);地址解析与连播由播放中心负责。</summary>
    private void PlayFrom(SearchResultRowViewModel row)
    {
        var index = SearchResults.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        _eventBus.Publish(new MusicPlayRequestedEvent(SearchResults.Select(r => r.Item).ToList(), index,
            Tr.F(Lang.Status.PlayingFormat, row.Title, row.Artist)));
    }

    /// <summary>搜索行「下一首播放」:插到当前曲目之后,不打断播放。</summary>
    public void QueueNext(SearchResultRowViewModel row)
    {
        _eventBus.Publish(new MusicInsertNextRequestedEvent(row.Item));
        Post(Tr.F(Lang.Status.PlayNextFormat, row.Title));
    }

    /// <summary>请宿主把顶栏搜索框换成指定词(历史/推荐芯片点击,原型同步改输入框内容)。</summary>
    private void RequestSearchText(string text)
    {
        SearchBoxText = text;
        _eventBus.Publish(new MusicSearchTextRequestedEvent(text));
    }

    /// <summary>顶栏搜索框文本:逐字输入即过滤当前结果(原型「输入即过滤」),回车才真正搜索。</summary>
    [ObservableProperty]
    public partial string SearchBoxText { get; set; } = string.Empty;

    partial void OnSearchBoxTextChanged(string value) => ApplySearchFilter(value);

    /// <summary>顶栏搜索框回车:按当前文本真搜(空词 = 清空搜索)。</summary>
    [RelayCommand]
    private Task SubmitSearch() => RunSearchAsync(SearchBoxText);

    /// <summary>右键「添加到歌单」的可选歌单(经库动作口取)。</summary>
    public IReadOnlyList<PlaylistCardViewModel> PlaylistChoices => _actions.Playlists;

    /// <summary>本地结果行「查看专辑」。</summary>
    public void ViewAlbum(SearchResultRowViewModel row)
    {
        if (row.Track is { } track)
        {
            _actions.OpenAlbumOf(track);
        }
    }

    /// <summary>本地结果行「查看歌手」。</summary>
    public void ViewArtist(SearchResultRowViewModel row)
    {
        if (row.Track is { } track)
        {
            _actions.OpenArtistOf(track.Artist);
        }
    }

    /// <summary>本地结果行「添加到歌单」。</summary>
    public async Task AddToPlaylistAsync(SearchResultRowViewModel row, long playlistId)
    {
        if (row.Track is { } track)
        {
            await _actions.AddTrackToPlaylistAsync(playlistId, track.FilePath);
        }
    }

    /// <summary>连播换歌/手动切歌时点亮当前结果行。</summary>
    public void Highlight(NowPlayingItem? current)
    {
        var currentPath = current is { Kind: NowPlayingKinds.Local } ? current.PlayTarget : null;
        foreach (var row in SearchResults)
        {
            row.IsCurrent = row.IsLocal
                ? currentPath is not null && row.Item.PlayTarget == currentPath
                : current is { Kind: NowPlayingKinds.Online, OnlineRef: { } playing }
                  && row.Item.OnlineRef is { } song
                  && song.SourceId == playing.SourceId && song.SongId == playing.SongId;
        }
    }

    /// <summary>
    /// AI play_online_music 工具:按关键词在线搜歌并整列连播。优先当前来源范围内的搜歌源,回落首个搜歌源。
    /// 返回给助手看的结果说明。
    /// </summary>
    public async Task<string> PlayKeywordAsync(string keyword)
    {
        var trimmed = keyword.Trim();
        if (trimmed.Length == 0)
        {
            return "先给一个歌名或歌手关键词。";
        }

        var source = _scope is { } scope && long.TryParse(scope, out var scopeId)
            ? _directory.Sources().FirstOrDefault(s => s.Id == scopeId && MusicSourceKinds.IsSearchKind(s.Kind))
            : null;
        source ??= _directory.Sources().FirstOrDefault(s => MusicSourceKinds.IsSearchKind(s.Kind));
        if (source is null)
        {
            return "没有已配置的搜歌音源:先在设置的「在线音源」里添加 GD 音乐台或自建 API 源。";
        }

        var config = MusicSourceConfig.FromSource(source);
        var provider = MusicSourceProviders.Resolve(source.Kind);
        if (provider is null || !provider.SupportsSearch)
        {
            return $"源「{source.Name}」不支持在线搜歌。";
        }

        IReadOnlyList<OnlineSong> songs;
        try
        {
            songs = await provider.SearchAsync(config, trimmed, CancellationToken.None);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
            return $"在线搜歌失败:{ex.Message}";
        }

        if (songs.Count == 0)
        {
            return $"没搜到与「{trimmed}」相关的歌曲。";
        }

        var items = songs.Select(s => new NowPlayingItem(s.Name, s.Artist, s.Album,
            NowPlayingKinds.Online, OnlineRef: s, OnlineSource: config)).ToList();
        _eventBus.Publish(new MusicPlayRequestedEvent(items, 0,
            Tr.F(Lang.Status.PlayingFormat, items[0].Title, items[0].Artist)));
        return $"已播放「{items[0].Title}」,搜索结果 {items.Count} 首全部入队连播(源:{source.Name})。";
    }

    private void Post(string text, bool notify = true) =>
        _eventBus.Publish(new MusicStatusEvent(text, notify));
}
