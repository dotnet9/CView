using System.Collections.ObjectModel;
using System.Net.Http;
using CView.Infrastructure.Caching;
using CView.Infrastructure.Library;
using CView.Infrastructure.Messaging;
using CView.Infrastructure.Music;
using CView.Modules.Music.Sources;
using CView.Infrastructure.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels;

/// <summary>曲库行(全部/专辑内/歌手内/收藏列表共用)。</summary>
public sealed partial class MusicTrackRowViewModel : ObservableObject
{
    public MusicTrackRowViewModel(MusicTrack track, Action<MusicTrackRowViewModel> play,
        Action<MusicTrackRowViewModel>? toggleFavorite = null)
    {
        Track = track;
        _play = play;
        _toggleFavorite = toggleFavorite;
    }

    private readonly Action<MusicTrackRowViewModel> _play;
    private readonly Action<MusicTrackRowViewModel>? _toggleFavorite;

    public MusicTrack Track { get; set; }

    public string Title => Track.Title;
    public string Artist => Track.Artist;
    public string Album => Track.Album;
    public string Duration => FormatDuration(Track.DurationMs);
    public bool IsFavorite => Track.Favorite;
    public string FavoriteGlyph => IsFavorite ? "♥" : "♡";

    /// <summary>上次播放相对时间(最近播放页副行;未播过为空,M103)。</summary>
    public string LastPlayedText => FormatLastPlayed(Track.LastPlayedAt);

    /// <summary>unix 秒 → 今天/昨天/N 天前 相对描述(双语经资源;测试态返回键名前缀,纯逻辑可测)。</summary>
    public static string FormatLastPlayed(long unixSeconds, DateTime? now = null)
    {
        if (unixSeconds <= 0)
        {
            return string.Empty;
        }

        var played = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime;
        var today = (now ?? DateTime.Now).Date;
        var days = (today - played.Date).Days;
        var clock = played.ToString("HH:mm");
        return days switch
        {
            0 => Tr.F(Lang.Summary.LastToday, clock),
            1 => Tr.F(Lang.Summary.LastYesterday, clock),
            _ => Tr.F(Lang.Summary.LastDays, days, clock),
        };
    }

    /// <summary>内嵌封面缓存路径(QQ 音乐式行内缩略图;缺失回落 ♪ 占位)。</summary>
    public string? CoverPath => string.IsNullOrWhiteSpace(Track.CoverPath) ? null : Track.CoverPath;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [RelayCommand]
    private void Play() => _play(this);

    /// <summary>行内收藏切换(QQ 音乐式;宿主写库并回写展示态)。</summary>
    [RelayCommand]
    private void ToggleFavorite() => _toggleFavorite?.Invoke(this);

    public void RefreshFavorite()
    {
        OnPropertyChanged(nameof(IsFavorite));
        OnPropertyChanged(nameof(FavoriteGlyph));
    }

    public static string FormatDuration(long ms)
    {
        if (ms <= 0)
        {
            return "--:--";
        }

        var total = (int)TimeSpan.FromMilliseconds(ms).TotalSeconds;
        return $"{total / 60:D2}:{total % 60:D2}";
    }
}

/// <summary>专辑卡(专辑墙;封面取专辑内任一曲目的内嵌封面缓存)。</summary>
public sealed record AlbumCardViewModel(
    string Key, string Album, string Artist, int Tracks, long DurationMs, string? CoverPath = null)
{
    public string Summary => Tr.F(Lang.Summary.AlbumTracksMinutes, Tracks, DurationMs / 60000);
}

public sealed partial class MusicSourceRow : ObservableObject
{
    public MusicSourceRow(MusicSource source, Action<MusicSourceRow> select)
    {
        Source = source;
        _select = select;
    }

    private readonly Action<MusicSourceRow> _select;

    public MusicSource Source { get; }

    public string Name => Source.Name;

    /// <summary>源类型徽标(radio-browser/GD/自建API/M3U)。</summary>
    public string KindBadge => Source.Kind switch
    {
        MusicSourceKinds.RadioBrowser => "🌐",
        MusicSourceKinds.GdMusic => "🎵",
        MusicSourceKinds.MusicApi => "🔗",
        _ => "📻",
    };

    /// <summary>源类型中文名(设置页行尾提示,M99)。</summary>
    public string KindBadgeTip => Source.Kind switch
    {
        MusicSourceKinds.RadioBrowser => "电台检索",
        MusicSourceKinds.GdMusic => "GD 搜歌",
        MusicSourceKinds.MusicApi => "自建 API 搜歌",
        _ => "电台 M3U",
    };

    public bool IsSelected => Source.Id == _currentSelectedId;
    private long _currentSelectedId;

    /// <summary>宿主通知当前选中源已变,刷新选中高亮。</summary>
    public void RefreshSelection(long selectedId)
    {
        _currentSelectedId = selectedId;
        OnPropertyChanged(nameof(IsSelected));
    }

    [RelayCommand]
    private void Select() => _select(this);
}

/// <summary>歌手卡(歌手墙)。</summary>
public sealed record ArtistCardViewModel(string Name, int Tracks, int Albums)
{
    public string Summary => Tr.F(Lang.Summary.ArtistAlbumsTracks, Albums, Tracks);
}

/// <summary>电台行(站点列表)。</summary>
public sealed partial class MusicStationRowViewModel : ObservableObject
{
    public MusicStationRowViewModel(MusicStation station, Action<MusicStationRowViewModel> play,
        Func<MusicStationRowViewModel, bool> toggleFavorite)
    {
        Station = station;
        _play = play;
        _toggleFavorite = toggleFavorite;
    }

    private readonly Action<MusicStationRowViewModel> _play;
    private readonly Func<MusicStationRowViewModel, bool> _toggleFavorite;

    public MusicStation Station { get; set; }

    public string Name => Station.Name;
    public string Group => Station.Group;
    public bool IsFavorite => Station.Favorite;
    public string FavoriteGlyph => IsFavorite ? "♥" : "♡";

    /// <summary>当前正在播放的电台行(M106;RefreshCurrentHighlight 按 URL 对账)。</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [RelayCommand]
    private void Play() => _play(this);

    [RelayCommand]
    private void ToggleFavorite() => _toggleFavorite(this);

    public void RefreshFavorite()
    {
        OnPropertyChanged(nameof(IsFavorite));
        OnPropertyChanged(nameof(FavoriteGlyph));
    }
}

/// <summary>
/// 音乐模块:曲库浏览(全部/专辑/歌手/收藏)+ 电台容器(源增删/拉取/站点即点即播)。
/// 播放统一走外壳管线(本地曲目带进度;电台流走直播态)。
/// Category 存稳定键(all/albums/artists/radio/favorites),显示名经资源翻译。
/// </summary>
public partial class MusicViewModel : ObservableObject
{
    public const string CategoryAll = "all";
    public const string CategoryHome = "home";
    public const string CategoryAlbums = "albums";
    public const string CategoryArtists = "artists";
    public const string CategoryRadio = "radio";
    public const string CategoryFavorites = "favorites";
    public const string CategoryPlaylists = "playlists";
    public const string PlaylistDetailPrefix = "playlist:";
    public const string CategoryMostPlayed = "most-played";
    public const string CategoryRecent = "recent";

    private readonly MusicDatabase _db;
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly string _musicRoot;
    private readonly SettingsStore _settings;

    public MusicViewModel(MusicDatabase db, string musicRoot, SettingsStore settings,
        NowPlayingViewModel nowPlaying)
    {
        _db = db;
        _musicRoot = musicRoot;
        _settings = settings;
        _nowPlaying = nowPlaying;
        MusicRoot = musicRoot;
        BuildCategoryChips();
        // 播放中心换歌/连播联动曲库行高亮:经进程内事件总线(发布方不感知消费方,QQ 音乐式联动)。
        _onNowPlayingChanged = _ => RefreshCurrentHighlight();
        InProcessEventBus.Instance.Subscribe(_onNowPlayingChanged);
    }

    private readonly Action<CView.Infrastructure.Music.NowPlayingChangedEvent> _onNowPlayingChanged;

    /// <summary>退订总线(库重建重建模块时调用;事件总线持强引用,不退订会滞留旧模块)。</summary>
    public void DetachEventBus() => InProcessEventBus.Instance.Unsubscribe(_onNowPlayingChanged);

    /// <summary>音乐根目录(设置页展示)。</summary>
    public string MusicRoot { get; private set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = Tr.R(Lang.Status.Initial);

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>初始落「音乐馆」(M109,IA 定案);侧栏「本地曲库」仍复位 all。</summary>
    [ObservableProperty]
    public partial string Category { get; set; } = CategoryHome;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    // —— 分组视图显隐 ——

    public bool ShowAll => Category == CategoryAll;
    public bool ShowHome => Category == CategoryHome;
    public bool ShowAlbums => Category == CategoryAlbums;
    public bool ShowArtists => Category == CategoryArtists;
    public bool ShowRadio => Category == CategoryRadio;
    public bool ShowFavorites => Category == CategoryFavorites;
    public bool ShowPlaylists => Category == CategoryPlaylists;
    public bool ShowPlaylistDetail => Category.StartsWith(PlaylistDetailPrefix, StringComparison.Ordinal);
    public bool IsInPlaylistDetail => ShowPlaylistDetail;

    /// <summary>当前歌单详情的歌单 id(非详情态 null)。</summary>
    public long? CurrentPlaylistId => long.TryParse(
        Category.StartsWith(PlaylistDetailPrefix, StringComparison.Ordinal)
            ? Category[PlaylistDetailPrefix.Length..] : string.Empty, out var id) ? id : null;
    public bool ShowMostPlayed => Category == CategoryMostPlayed;
    public bool ShowRecent => Category == CategoryRecent;

    /// <summary>归组芯片点击(专辑/歌手直达卡片;电台页拉源后进电台)。</summary>
    [RelayCommand]
    private Task SelectCategory(string? key)
    {
        Category = key ?? CategoryAll;
        return Task.CompletedTask;
    }

    /// <summary>曲库空态(全部组且无曲目)。</summary>
    public bool IsEmpty => Category is CategoryAll or CategoryFavorites && Tracks.Count == 0;

    // —— 音乐馆首页(M91) ——

    private (long Tracks, int Albums, int Artists, long TotalBytes)? _homeStats;

    /// <summary>曲库统计(曲数/专辑/歌手/占用),随 Reload 刷新。</summary>
    public (long Tracks, int Albums, int Artists, long TotalBytes) HomeStats => _homeStats ?? _db.GetLibraryStats();

    /// <summary>统计卡绑定文本(ValueTuple 字段过不了 Avalonia 编译绑定,经标量属性中转)。</summary>
    public string HomeTracksText => HomeStats.Tracks.ToString();
    public string HomeAlbumsText => HomeStats.Albums.ToString();
    public string HomeArtistsText => HomeStats.Artists.ToString();

    /// <summary>占用空间展示文本(GB 一位小数;不足 1GB 显示 MB)。</summary>
    public string HomeSizeText
    {
        get
        {
            var bytes = HomeStats.TotalBytes;
            return bytes >= 1L * 1024 * 1024 * 1024
                ? Tr.F(Lang.Home.SizeGb, bytes / 1024.0 / 1024 / 1024)
                : Tr.F(Lang.Home.SizeMb, bytes / 1024.0 / 1024);
        }
    }

    /// <summary>首页空态(整库无曲目:引导去添加本地音乐)。</summary>
    public bool ShowHomeEmpty => ShowHome && HomeStats.Tracks == 0;

    /// <summary>最近播放/最常听空态(没播过就没有记录,引导回「全部」点一首,M96)。</summary>
    public bool ShowRecentEmpty => (ShowRecent || ShowMostPlayed) && Tracks.Count == 0;

    /// <summary>最近播放页头摘要:近 7 天播放次数与去重曲目数(M105 数据面首用)。</summary>
    public string RecentSummary
    {
        get
        {
            var plays = _db.CountPlayHistory(7);
            return plays == 0
                ? string.Empty
                : Tr.F(Lang.Summary.RecentSummaryFormat, plays, Tracks.Count);
        }
    }

    /// <summary>近 7 天播放明细行(M111;时间+曲名+歌手,按播放次序倒序)。</summary>
    public sealed record HistoryDetailRow(string PlayedText, string Title, string Artist);

    /// <summary>近 7 天播放明细(M111;展开时装载)。</summary>
    public ObservableCollection<HistoryDetailRow> HistoryDetails { get; } = [];

    /// <summary>明细展开态(默认收起;M111)。</summary>
    [ObservableProperty]
    public partial bool ShowHistoryDetails { get; set; }

    /// <summary>展开/收起明细(展开时从 play_history 取数并映射曲目行)。</summary>
    [RelayCommand]
    private void ToggleHistoryDetails()
    {
        ShowHistoryDetails = !ShowHistoryDetails;
        if (!ShowHistoryDetails)
        {
            return;
        }

        var metas = _db.GetAllTracks().ToDictionary(t => t.FilePath, t => (t.Title, t.Artist));
        HistoryDetails.Clear();
        foreach (var (filePath, playedAt) in _db.GetPlayHistory(7, 200))
        {
            var (title, artist) = metas.TryGetValue(filePath, out var meta)
                ? meta
                : (System.IO.Path.GetFileNameWithoutExtension(filePath), string.Empty);
            HistoryDetails.Add(new HistoryDetailRow(
                MusicTrackRowViewModel.FormatLastPlayed(playedAt), title, artist));
        }
    }

    /// <summary>整库随机播放(音乐馆主键):全部曲目洗牌入队从头起播。</summary>
    [RelayCommand]
    private void ShuffleAll()
    {
        var tracks = _db.GetAllTracks();
        if (tracks.Count == 0)
        {
            return;
        }

        var items = tracks.Select(t => new NowPlayingItem(t.Title, t.Artist, t.Album,
            NowPlayingKinds.Local, FullPathOf(t.FilePath), CoverPath: NullIfEmpty(t.CoverPath))).ToList();
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }

        _db.BumpPlay(tracks[Random.Shared.Next(tracks.Count)].FilePath);
        _ = _nowPlaying.PlayQueueAsync(items, 0);
        StatusLine = Tr.R(Lang.Home.ShuffleStarted);
    }

    /// <summary>侧栏「在线搜歌」:进电台组并选中首个搜歌源(推荐歌手开屏随即填充;移动端唯一直达入口)。</summary>
    public long? FirstSearchKindSourceId() =>
        _db.GetSources().FirstOrDefault(s => MusicSourceKinds.IsSearchKind(s.Kind))?.Id;

    /// <summary>电台页源芯片点击:全部=null 选聚合,其余按 id 选中源(复用侧栏同管线,组过滤清零)。</summary>
    [RelayCommand]
    private async Task SelectSourceChip(string? key)
    {
        if (string.IsNullOrEmpty(key) || key == "all")
        {
            ClearSourceSelection();
            await ReloadAsync();
            return;
        }

        if (long.TryParse(key, out var id))
        {
            SelectSourceById(id);
            GroupFilter = null;
            await ReloadAsync();
        }
    }

    /// <summary>歌单墙空态(该组且无歌单)。</summary>
    public bool IsPlaylistsEmpty => ShowPlaylists && Playlists.Count == 0;

    public ObservableCollection<MusicTrackRowViewModel> Tracks { get; } = [];
    public ObservableCollection<AlbumCardViewModel> Albums { get; } = [];
    public ObservableCollection<ArtistCardViewModel> Artists { get; } = [];
    public ObservableCollection<MusicStationRowViewModel> Stations { get; } = [];
    public ObservableCollection<MusicSourceRow> Sources { get; } = [];

    /// <summary>歌单墙(曲目数与封面随查询聚合)。</summary>
    public ObservableCollection<PlaylistCardViewModel> Playlists { get; } = [];

    /// <summary>内联新建歌单名(歌单墙顶部输入)。</summary>
    [ObservableProperty]
    public partial string NewPlaylistName { get; set; } = string.Empty;

    /// <summary>在线搜歌结果(选中 GD/自建API 源时,搜索框搜歌)。</summary>
    public ObservableCollection<OnlineSongRow> OnlineSongs { get; } = [];

    /// <summary>音乐馆·最近在听(last_played 降序取前 6;行播放走 HomeRecent 整列入队)。</summary>
    public ObservableCollection<MusicTrackRowViewModel> HomeRecent { get; } = [];

    /// <summary>音乐馆·为你精选(专辑按曲目数降序取前 5;悬停播放键整张入队)。</summary>
    public ObservableCollection<AlbumCardViewModel> HomeAlbums { get; } = [];

    /// <summary>电台页·源芯片(全部电台 + 各站点/搜歌源;移动端无侧栏时此处是唯一选源入口)。</summary>
    public ObservableCollection<CategoryChipViewModel> SourceChips { get; } = [];

    /// <summary>在线结果对应的队列条目(与 OnlineSongs 同序;点播/连播共用)。</summary>
    private readonly List<NowPlayingItem> _onlineItems = [];

    /// <summary>搜索纪元:每次发起搜索/推荐装载自增;落后纪元的结果直接丢弃(新搜索取代在飞请求,防乱序覆盖)。</summary>
    private int _searchEpoch;

    /// <summary>手动搜索防重入标志(与页面级 IsBusy 分开:后台推荐在飞不拦手动搜索)。</summary>
    private bool _isSearching;

    /// <summary>在线搜歌独立搜索词(与曲库/站点过滤的 SearchText 分开,互不污染)。</summary>
    [ObservableProperty]
    public partial string OnlineSearchText { get; set; } = string.Empty;

    /// <summary>当前源是否已搜过(在线结果空态区分「还没搜」与「没搜到」)。</summary>
    [ObservableProperty]
    public partial bool HasSearchedOnline { get; set; }

    /// <summary>在线搜歌空态(搜歌源 + 已搜过 + 0 首)。</summary>
    public bool ShowOnlineEmpty => IsSearchKindSource && HasSearchedOnline && OnlineSongs.Count == 0;

    /// <summary>在线搜歌欢迎态(搜歌源 + 还没搜过)。</summary>
    public bool ShowOnlineWelcome => IsSearchKindSource && !HasSearchedOnline;

    /// <summary>选中源是否为在线搜歌源(与 IsSearchKindSource 一致,绑定用)。</summary>
    public bool ShowOnlineSongs => IsSearchKindSource;

    /// <summary>电台站点列表:选中源为站点源时按源过滤,未选显示全部。</summary>
    public bool ShowStationWall => !IsSearchKindSource;

    /// <summary>在线搜歌(当前选中源,按搜索词检索)。</summary>
    [RelayCommand]
    public async Task SearchOnlineAsync()
    {
        if (SelectedSource is null || _isSearching)
        {
            return;
        }

        var keyword = OnlineSearchText.Trim();
        if (keyword.Length == 0)
        {
            StatusLine = Tr.R(Lang.Status.OnlineKeywordRequired);
            return;
        }

        var provider = MusicSourceProviders.Resolve(SelectedSource.Source.Kind);
        if (provider is null || !provider.SupportsSearch)
        {
            return;
        }

        var epoch = ++_searchEpoch;
        _isSearching = true;
        IsBusy = true;
        try
        {
            var config = MusicSourceConfig.FromSource(SelectedSource.Source);
            var cacheKey = MusicCacheKeys.Search(config.Kind, config.Url, keyword);

            // 进程内缓存命中:换歌手来回切、重搜同词秒回(QQ 音乐式跟手感),不打骨架屏。
            if (MemoryStore.Shared.Get<IReadOnlyList<OnlineSong>>(cacheKey) is { } cached)
            {
                FillOnlineResults(cached, config);
                LeaveRecommendState();
                HasSearchedOnline = true;
                _db.AddSearchHistory(keyword);
                StatusLine = Tr.F(Lang.Status.OnlineSearchDoneFormat, OnlineSongs.Count);
                return;
            }

            var songs = await provider.SearchAsync(config, keyword, CancellationToken.None);
            if (epoch != _searchEpoch)
            {
                return; // 期间发起了更新的搜索:本次结果作废。
            }

            MemoryStore.Shared.Set(cacheKey, songs);
            FillOnlineResults(songs, config);
            LeaveRecommendState();
            HasSearchedOnline = true;
            _db.AddSearchHistory(keyword); // QQ 音乐式搜索历史:成功一次记一条。
            StatusLine = Tr.F(Lang.Status.OnlineSearchDoneFormat, OnlineSongs.Count);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
            if (epoch == _searchEpoch)
            {
                StatusLine = Tr.F(Lang.Status.OnlineSearchFailedFormat, ex.Message);
            }
        }
        finally
        {
            _isSearching = false;
            if (epoch == _searchEpoch)
            {
                IsBusy = false;
            }
        }
    }

    /// <summary>搜索结果落列表(手动搜索/推荐装载/缓存命中共用的唯一填充点)。</summary>
    private void FillOnlineResults(IReadOnlyList<OnlineSong> songs, MusicSourceConfig config)
    {
        OnlineSongs.Clear();
        _onlineItems.Clear();
        var rowIndex = 1;
        foreach (var song in songs)
        {
            // 队列条目带 OnlineRef+config:起播时由播放中心解析直链(直链有时效)。
            // 专辑随条目带上:播放页与队列展示看齐 QQ音乐(歌名/歌手/专辑)。
            _onlineItems.Add(new NowPlayingItem(song.Name, song.Artist, song.Album,
                Kind: NowPlayingKinds.Online, OnlineRef: song, OnlineSource: config));
            OnlineSongs.Add(new OnlineSongRow(song, PlayOnline, FetchRowCoverAsync, rowIndex++));
        }
    }

    /// <summary>离开推荐态:芯片全暗,列表以搜索词为准(手动搜索专用语义)。</summary>
    private void LeaveRecommendState()
    {
        _selectedRecommendKey = null;
        SyncRecommendChipSelection();
        OnPropertyChanged(nameof(ShowOnlineEmpty));
        OnPropertyChanged(nameof(ShowOnlineWelcome));
    }

    /// <summary>点播在线歌:搜索结果整列入队(该行起播);地址解析与连播由播放中心负责。
    /// 公开给视图层:整行点击即播(QQ 音乐式)与小 ▶ 按钮同路。</summary>
    public Task PlayOnline(OnlineSongRow row)
    {
        var index = OnlineSongs.IndexOf(row);
        if (index < 0 || index >= _onlineItems.Count)
        {
            return Task.CompletedTask;
        }

        _ = _nowPlaying.PlayQueueAsync(_onlineItems, index);
        StatusLine = Tr.F(Lang.Status.PlayingFormat, row.Name, row.Artist);
        return Task.CompletedTask;
    }

    // —— 搜索历史(QQ 音乐式:在线搜歌框旁时钟钮展开历史浮层;存取在 app_kv) ——

    /// <summary>搜索历史读库(浮层装填)。</summary>
    public IReadOnlyList<string> GetSearchHistory() => _db.GetSearchHistory();

    /// <summary>清空搜索历史(浮层清空钮)。</summary>
    public void ClearSearchHistory()
    {
        _db.ClearSearchHistory();
        StatusLine = Tr.R(Lang.Status.HistoryCleared);
    }

    /// <summary>按历史词直接搜:填词并走同一搜索管线。</summary>
    public async Task ApplyOnlineSearchAsync(string keyword)
    {
        OnlineSearchText = keyword;
        await SearchOnlineAsync();
    }

    // —— 右键动作(QQ 音乐式:下一首播放 / 查看专辑 / 查看歌手) ——

    /// <summary>曲库行「下一首播放」:插入当前曲目之后,不打断播放。</summary>
    public void QueueTrackNext(MusicTrackRowViewModel row)
    {
        _nowPlaying.InsertNext(TrackItem(row));
        StatusLine = Tr.F(Lang.Status.PlayNextFormat, row.Track.Title);
    }

    /// <summary>在线行「下一首播放」:在线条目带 OnlineRef+Source,轮到即解析直链。</summary>
    public void QueueOnlineNext(OnlineSongRow row)
    {
        var index = OnlineSongs.IndexOf(row);
        if (index >= 0 && index < _onlineItems.Count)
        {
            _nowPlaying.InsertNext(_onlineItems[index]);
            StatusLine = Tr.F(Lang.Status.PlayNextFormat, row.Name);
        }
    }

    /// <summary>曲库行「查看专辑」:按曲目键直达专辑详情(头图卡取库内曲目聚合)。</summary>
    public Task ViewAlbumOfTrack(MusicTrackRowViewModel row)
    {
        var tracks = _db.GetTracksByAlbum(row.Track.AlbumKey);
        var cover = tracks.Select(t => t.CoverPath).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
        var artist = row.Track.AlbumArtist.Length > 0 ? row.Track.AlbumArtist : row.Track.Artist;
        return OpenAlbumAsync(new AlbumCardViewModel(row.Track.AlbumKey, row.Track.Album, artist,
            tracks.Count, tracks.Sum(t => t.DurationMs), NullIfEmpty(cover)));
    }

    /// <summary>曲库行「查看歌手」:直达歌手详情。</summary>
    public Task ViewArtistOfTrack(MusicTrackRowViewModel row) =>
        OpenArtistAsync(new ArtistCardViewModel(row.Track.Artist,
            _db.GetTracksByArtist(row.Track.Artist).Count,
            _db.GetAlbums().Count(a => a.Artist == row.Track.Artist)));

    /// <summary>在线歌曲行封面解析:按歌曲 pic_id 取直链(行内懒加载用;失败返回 null 走占位)。</summary>
    private async Task<string?> FetchRowCoverAsync(OnlineSong song, CancellationToken ct)
    {
        if (SelectedSource is null)
        {
            return null;
        }

        var config = MusicSourceConfig.FromSource(SelectedSource.Source);
        var provider = MusicSourceProviders.Resolve(config.Kind);
        if (provider is null)
        {
            return null;
        }

        try
        {
            return await provider.FetchCoverUrlAsync(config, song, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>在线歌曲行(搜索/推荐结果一条;QQ音乐式:序号|封面|歌名+歌手|专辑,封面懒加载)。</summary>
    public sealed partial class OnlineSongRow : ObservableObject
    {
        private static readonly HttpClient CoverHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly SemaphoreSlim CoverGate = new(4, 4); // 封面并发上限,防上游限流

        private readonly Func<OnlineSong, CancellationToken, Task<string?>>? _coverResolver;

        public OnlineSongRow(OnlineSong song, Func<OnlineSongRow, Task> play,
            Func<OnlineSong, CancellationToken, Task<string?>>? coverResolver, int index)
        {
            Song = song;
            _play = play;
            _coverResolver = coverResolver;
            Number = index.ToString();
            if (coverResolver is not null)
            {
                _ = LoadCoverAsync();
            }
        }

        public OnlineSong Song { get; }

        public string Number { get; }

        public string Name => Song.Name;

        public string Artist => Song.Artist;

        /// <summary>QQ音乐式副行:歌手 · 专辑(两者都有才连 ·;只有其一就只显其一)。</summary>
        public string Detail => string.IsNullOrWhiteSpace(Song.Album)
            ? Song.Artist
            : string.IsNullOrWhiteSpace(Song.Artist)
                ? Song.Album
                : $"{Song.Artist} · {Song.Album}";

        public string Album => Song.Album;

        /// <summary>封面缩略图(懒加载;null 时占位符)。</summary>
        [ObservableProperty]
        public partial Avalonia.Media.Imaging.Bitmap? CoverImage { get; private set; }

        private readonly Func<OnlineSongRow, Task> _play;

        [RelayCommand]
        private Task Play() => _play(this);

        private async Task LoadCoverAsync()
        {
            try
            {
                await CoverGate.WaitAsync();
                try
                {
                    // 直链与字节都走进程内缓存:同一首歌不重复请求 pic 接口、不重复下载图片。
                    var songKey = MusicCacheKeys.CoverUrl(Song.SourceId, Song.SongId, Song.PicId);
                    var url = MemoryStore.Shared.Get<string>(songKey);
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        url = await _coverResolver!(Song, CancellationToken.None);
                        if (string.IsNullOrWhiteSpace(url))
                        {
                            return;
                        }

                        MemoryStore.Shared.Set(songKey, url);
                    }

                    var bytesKey = MusicCacheKeys.CoverBytes(url);
                    var bytes = MemoryStore.Shared.Get<byte[]>(bytesKey);
                    if (bytes is null)
                    {
                        bytes = await CoverHttp.GetByteArrayAsync(url, CancellationToken.None);
                        MemoryStore.Shared.Set(bytesKey, bytes);
                    }

                    var bitmap = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(bytes));
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => CoverImage = bitmap);
                }
                finally
                {
                    CoverGate.Release();
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException
                or TaskCanceledException or ArgumentException)
            {
                // 封面拉不到就走 ♪ 占位,不打扰。
            }
        }
    }

    /// <summary>选中源行(左栏点击 → 右侧切该源资源;换源清在线结果,避免旧源歌曲误解析)。</summary>
    public void SelectSource(MusicSourceRow row) => SelectedSource = row;

    /// <summary>回「全部电台」:清除源选中,站点墙恢复全源聚合。</summary>
    public void ClearSourceSelection() => SelectedSource = null;

    /// <summary>源表变化(添加/删除源)通知:产品外壳据它重建侧栏源导航。</summary>
    public event EventHandler? SourcesChanged;

    private void RaiseSourcesChanged() => SourcesChanged?.Invoke(this, EventArgs.Empty);

    private long? _pendingSourceId;

    /// <summary>侧栏在线源点击:直达该源资源(跨组先切电台组)。</summary>
    public void OpenSourceById(long id)
    {
        if (Category != CategoryRadio)
        {
            _pendingSourceId = id;
            Category = CategoryRadio;
            return;
        }

        SelectSourceById(id);
        GroupFilter = null;
        _ = ReloadAsync();
    }

    private void SelectSourceById(long id)
    {
        var row = Sources.FirstOrDefault(s => s.Source.Id == id);
        if (row is not null)
        {
            SelectSource(row);
        }
    }

    /// <summary>当前分组过滤(侧栏树点分组后生效;null = 该源全部站点)。</summary>
    public string? GroupFilter
    {
        get => _groupFilter;
        set
        {
            if (_groupFilter == value)
            {
                return;
            }

            _groupFilter = value;
            OnPropertyChanged(nameof(GroupFilter));
            OnPropertyChanged(nameof(RadioTitle));
            NotifyPageHeader(); // 电台组标题跟随源·分组。
            SyncGroupChipSelection();
        }
    }

    private string? _groupFilter;

    private long? _pendingGroupId;
    private string? _pendingGroup;

    /// <summary>组名归一化:iptv-org 等源组名是分号串("Entertainment;Music"),取首段作展示与过滤键。</summary>
    public static string NormalizeGroupKey(string? group)
    {
        if (string.IsNullOrWhiteSpace(group))
        {
            return "未分组";
        }

        var first = group.Split(';')[0].Trim();
        return first.Length == 0 ? "未分组" : first;
    }

    /// <summary>右栏分组芯片(选中站点源后出现:全部 + 该源分组);null 键 = 全部。</summary>
    public ObservableCollection<CategoryChipViewModel> GroupChips { get; } = [];

    /// <summary>分组芯片行可见性(选中站点源才出;搜歌源/全部电台不显示)。</summary>
    public bool HasGroupChips => SelectedSource is not null && !IsSearchKindSource && GroupChips.Count > 0;

    /// <summary>分组芯片点击:按归一化组键过滤右侧站点(null/空 = 该源全部)。</summary>
    [RelayCommand]
    private async Task ApplyGroupFilter(string? key)
    {
        GroupFilter = string.IsNullOrEmpty(key) || key == "all" ? null : key;
        SyncGroupChipSelection();
        await ReloadAsync();
    }

    private void SyncGroupChipSelection()
    {
        foreach (var chip in GroupChips)
        {
            chip.IsCurrent = chip.Key == "all"
                ? GroupFilter is null
                : chip.Key == GroupFilter;
        }
    }

    /// <summary>分组显示名:「未分组」键走资源翻译,其余组名原样(键稳定与显示解耦)。</summary>
    private static string GroupLabel(string key) =>
        key == "未分组" ? Tr.R(Lang.Category.Ungrouped) : key;

    /// <summary>选中源变化后重建分组芯片(该源站点按归一化组聚合,组数上限 40,站点数降序)。</summary>
    private void RebuildGroupChips()
    {
        GroupChips.Clear();
        var sourceId = SelectedSource?.Source.Id;
        if (sourceId is null || IsSearchKindSource)
        {
            OnPropertyChanged(nameof(HasGroupChips));
            return;
        }

        GroupChips.Add(new CategoryChipViewModel("all", Tr.R(Lang.Category.All)));
        foreach (var group in _db.GetStations()
            .Where(s => s.SourceId == sourceId)
            .GroupBy(s => NormalizeGroupKey(s.Group))
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Take(40))
        {
            GroupChips.Add(new CategoryChipViewModel(group.Key, GroupLabel(group.Key)));
        }

        SyncGroupChipSelection();
        OnPropertyChanged(nameof(HasGroupChips));
    }

    // —— 推荐歌手(GD 等搜歌源:切源自动搜首位歌手填充列表,QQ音乐式开屏;失败静默降级纯搜索) ——
    // GD api 仅 search/url/pic/lyric 四端点(实测 types=toplist 不支持),推荐走预设歌手×搜索。
    private static readonly string[] RecommendArtists =
        ["周杰伦", "林俊杰", "邓紫棋", "陈奕迅", "五月天", "Taylor Swift", "薛之谦", "张惠妹", "Coldplay", "李荣浩"];

    private string? _loadedRecommendsForSourceId;
    private string? _selectedRecommendKey;

    /// <summary>右栏推荐歌手芯片(搜歌源专属;点击换歌手重填列表)。</summary>
    public ObservableCollection<CategoryChipViewModel> RecommendChips { get; } = [];

    /// <summary>推荐歌手芯片行可见性(搜歌源才显示)。</summary>
    public bool HasRecommendChips => IsSearchKindSource && RecommendChips.Count > 0;

    /// <summary>推荐歌手芯片点击:搜该歌手,填列表(点播/封面/歌词与搜索结果同管线)。</summary>
    [RelayCommand]
    private Task ApplyRecommend(string? artist) =>
        SelectedSource is null || string.IsNullOrWhiteSpace(artist)
            ? Task.CompletedTask
            : LoadRecommendSongsAsync(MusicSourceConfig.FromSource(SelectedSource.Source), artist);

    private void SyncRecommendChipSelection()
    {
        foreach (var chip in RecommendChips)
        {
            chip.IsCurrent = chip.Key == _selectedRecommendKey;
        }
    }

    private void ClearRecommends()
    {
        RecommendChips.Clear();
        _selectedRecommendKey = null;
        _loadedRecommendsForSourceId = null;
        OnPropertyChanged(nameof(HasRecommendChips));
    }

    /// <summary>切搜歌源装载推荐歌手芯片并默认搜首位(每源只装一次;打字过滤/重载不重装)。</summary>
    private Task LoadRecommendsAsync(string guardKey)
    {
        if (_loadedRecommendsForSourceId == guardKey)
        {
            return Task.CompletedTask;
        }

        _loadedRecommendsForSourceId = guardKey;
        foreach (var artist in RecommendArtists)
        {
            RecommendChips.Add(new CategoryChipViewModel(artist, artist));
        }

        OnPropertyChanged(nameof(HasRecommendChips));
        _selectedRecommendKey = RecommendArtists[0];
        SyncRecommendChipSelection();
        return SelectedSource is { } selected
            ? LoadRecommendSongsAsync(MusicSourceConfig.FromSource(selected.Source), RecommendArtists[0])
            : Task.CompletedTask;
    }

    /// <summary>搜推荐歌手填列表(与手动搜索同构:点播解析/封面/歌词全复用);网络期 IsBusy 驱动骨架屏;落后纪元结果作废。</summary>
    private async Task LoadRecommendSongsAsync(MusicSourceConfig config, string artist)
    {
        var provider = MusicSourceProviders.Resolve(config.Kind);
        if (provider is null)
        {
            return;
        }

        var epoch = ++_searchEpoch;
        IsBusy = true;
        try
        {
            var cacheKey = MusicCacheKeys.Search(config.Kind, config.Url, artist);

            // 缓存命中直接落列表(不打骨架屏)。
            if (MemoryStore.Shared.Get<IReadOnlyList<OnlineSong>>(cacheKey) is { } cached)
            {
                FillOnlineResults(cached, config);
                HasSearchedOnline = cached.Count > 0;
                OnPropertyChanged(nameof(ShowOnlineEmpty));
                OnPropertyChanged(nameof(ShowOnlineWelcome));
                SyncRecommendChipSelection();
                return;
            }

            var songs = await provider.SearchAsync(config, artist, CancellationToken.None);
            if (epoch != _searchEpoch)
            {
                return; // 期间用户已手动搜索或换歌手:本次推荐结果作废。
            }

            MemoryStore.Shared.Set(cacheKey, songs);
            FillOnlineResults(songs, config);
            HasSearchedOnline = songs.Count > 0;
            OnPropertyChanged(nameof(ShowOnlineEmpty));
            OnPropertyChanged(nameof(ShowOnlineWelcome));
            SyncRecommendChipSelection();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
            // 上游不可达:保持纯搜索态,不打扰。
        }
        finally
        {
            if (epoch == _searchEpoch)
            {
                IsBusy = false;
            }
        }
    }

    /// <summary>侧栏树点分组:选中源 + 按组过滤右侧站点列表。</summary>
    public void OpenSourceGroup(long id, string group)
    {
        // 语义:选中源 + 按组过滤右侧。SelectSource 内部会清 GroupFilter(换源默认看全部),
        // 因此组过滤在选中之后应用;跨组进入时先落 radio 组并装行对象再选中。
        if (Category != CategoryRadio)
        {
            _pendingSourceId = id;
            _pendingGroupId = id;
            _pendingGroup = group;
            Category = CategoryRadio; // OnCategoryChanged 触发重载消费 pending。
            return;
        }

        if (SelectedSource?.Source.Id != id)
        {
            SelectSourceById(id);
        }

        GroupFilter = group;
        _ = ReloadAsync();
    }

    /// <summary>右栏标题三态:全部电台 / 源名 / 源名 · 分组。</summary>
    public string RadioTitle
    {
        get
        {
            var baseName = SelectedSource?.Source.Name;
            if (string.IsNullOrEmpty(baseName))
            {
                return Tr.R(Lang.Sidebar.AllStations);
            }

            return GroupFilter is { } group ? $"{baseName} · {group}" : baseName;
        }
    }

    /// <summary>
    /// 页面大标题(QQ 音乐式页面语法):本地组显示「本地音乐」;电台组跟随源/分组标题;
    /// 歌单详情显示歌单名;头图卡在场时让位给上下文标题(专辑/歌手名等)。
    /// </summary>
    public string PageTitle =>
        IsContextHeader && ContextTitle.Length > 0
            ? ContextTitle
            : Category switch
            {
                CategoryHome => Tr.R(Lang.Home.Title),
                CategoryAlbums => Tr.R(Lang.Category.Albums),
                CategoryArtists => Tr.R(Lang.Category.Artists),
                CategoryRadio => RadioTitle,
                CategoryFavorites => Tr.R(Lang.Category.Favorites),
                CategoryMostPlayed => Tr.R(Lang.Category.MostPlayed),
                CategoryRecent => Tr.R(Lang.Category.RecentlyPlayed),
                CategoryPlaylists => Tr.R(Lang.Category.Playlists),
                var detail when detail.StartsWith(PlaylistDetailPrefix, StringComparison.Ordinal) =>
                    _db.GetPlaylists().FirstOrDefault(p => p.Id == CurrentPlaylistId)?.Name
                        ?? Tr.R(Lang.Category.Playlists),
                _ => Tr.R(Lang.Sidebar.LocalMusic),
            };

    /// <summary>标题旁计数(QQ 音乐式裸数字;随重载广播)。0 不显示——QQ 音乐无「0」态。</summary>
    public string PageCount => Category switch
    {
        CategoryHome => HomeStats.Tracks.ToString(),
        CategoryAlbums => Albums.Count.ToString(),
        CategoryArtists => Artists.Count.ToString(),
        CategoryRadio => IsSearchKindSource ? OnlineSongs.Count.ToString() : Stations.Count.ToString(),
        CategoryPlaylists => Playlists.Count.ToString(),
        _ => Tracks.Count.ToString(),
    };

    /// <summary>计数徽标可见性(0 隐藏,页头不出现难看的「0」)。</summary>
    public bool PageCountVisible => PageCount != "0";

    // —— 详情上下文头(QQ 音乐式:进专辑/歌手/歌单详情,页头让位给头图卡=大封面+标题+元信息) ——

    [ObservableProperty]
    public partial bool IsContextHeader { get; private set; }

    [ObservableProperty]
    public partial string ContextTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ContextSubtitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? ContextCoverPath { get; private set; }

    [ObservableProperty]
    public partial string ContextIcon { get; private set; } = "Disc3";

    /// <summary>头图卡一次落位并广播;title null = 退出头图态(页头恢复常规大标题)。</summary>
    private void SetContextHeader(string? title, string subtitle = "", string? cover = null, string icon = "Disc3")
    {
        IsContextHeader = title is not null;
        ContextTitle = title ?? string.Empty;
        ContextSubtitle = subtitle;
        ContextCoverPath = cover;
        ContextIcon = icon;
    }

    /// <summary>标题/计数联动广播(组切换、源切换、重载后统一调用)。</summary>
    private void NotifyPageHeader()
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageCount));
        OnPropertyChanged(nameof(PageCountVisible));
    }

    /// <summary>「全部电台」行选中态(未选任何源)。</summary>
    public bool IsAllStationsSelected => SelectedSource is null;

    [ObservableProperty]
    public partial bool IsPlayingStation { get; set; }


    /// <summary>删除源行(确认通过后由视图层调用;站点随删)。</summary>
    public void RemoveSourceRow(MusicSourceRow row) => RemoveSource(row);

    private MusicSourceRow? _selectedSource;

    /// <summary>当前选中的音乐源(空 = 全部源聚合)。</summary>
    public MusicSourceRow? SelectedSource
    {
        get => _selectedSource;
        private set => SelectSourceCore(value);
    }

    /// <summary>选中源是否为在线搜歌源(GD/自建API)。</summary>
    public bool IsSearchKindSource =>
        SelectedSource is not null && MusicSourceKinds.IsSearchKind(SelectedSource.Source.Kind);

    private void SelectSourceCore(MusicSourceRow? value, bool reload = true,
        bool clearGroupFilter = true)
    {
        if (ReferenceEquals(_selectedSource, value))
        {
            return;
        }

        _selectedSource = value;
        if (clearGroupFilter)
        {
            GroupFilter = null; // 换源默认看全部;行对象重建回指(reload:false)路径保留组过滤。
        }

        OnlineSongs.Clear();
        _onlineItems.Clear();
        HasSearchedOnline = false;
        // 列表已清,推荐防重装哨兵一并复位:侧栏重进同一源时推荐能重新装载
        // (结果有进程内缓存,秒回不打骨架屏;不复位则列表清空后永远不再填充)。
        _loadedRecommendsForSourceId = null;
        OnPropertyChanged(nameof(SelectedSource));
        OnPropertyChanged(nameof(IsSearchKindSource));
        OnPropertyChanged(nameof(HasGroupChips));
        OnPropertyChanged(nameof(RadioTitle)); // 选中源即换右栏标题(全部电台 ⇄ 源名)。
        NotifyPageHeader();
        OnPropertyChanged(nameof(ShowOnlineEmpty));
        OnPropertyChanged(nameof(ShowOnlineWelcome));
        OnPropertyChanged(nameof(SelectedSourceName));
        SyncSourceSelection();
        SyncSourceChipSelection();
        if (reload)
        {
            _ = ReloadAsync();
        }
    }

    /// <summary>按当前选中 id 刷新源行高亮(ReloadAsync 重建行对象后调用)。</summary>
    private void SyncSourceSelection()
    {
        var id = _selectedSource?.Source.Id ?? 0;
        foreach (var row in Sources)
        {
            row.RefreshSelection(id);
        }
    }

    /// <summary>源芯片选中态与 SelectedSource 同步(装载与换源后调用)。</summary>
    private void SyncSourceChipSelection()
    {
        var id = _selectedSource?.Source.Id.ToString();
        foreach (var chip in SourceChips)
        {
            chip.IsCurrent = chip.Key == "all" ? id is null : chip.Key == id;
        }
    }

    public string SelectedSourceName => SelectedSource?.Source.Name ?? string.Empty;

    /// <summary>库内是否已有音乐源(内置清单播种按此判断;Sources 是当前组 UI 集合,开库时恒空不可用)。</summary>
    public bool HasAnySource => _db.GetSources().Count > 0;

    /// <summary>播种前源自愈:同 kind+url 重复源合并保留最早一条(历史版本无查重入库的存量清理)。</summary>
    public int PruneDuplicateSources() => _db.RemoveDuplicateSources();

    /// <summary>是否已有同类型同地址的源(出厂清单幂等播种判据:同 kind+url 视为已在场)。</summary>
    public bool HasSource(string kind, string url) =>
        _db.GetSources().Any(s =>
            string.Equals(s.Kind, kind, StringComparison.OrdinalIgnoreCase)
            && string.Equals(s.Url, url, StringComparison.Ordinal));

    [ObservableProperty]
    public partial string NewSourceName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewSourceUrl { get; set; } = string.Empty;

    /// <summary>归组芯片(选中态随 Category 刷新)。</summary>
    public ObservableCollection<CategoryChipViewModel> CategoryChips { get; } = [];

    // —— 设置页·在线音源管理(M99;此前 UI 只能加 M3U,搜歌源全靠出厂清单) ——

    /// <summary>设置页源列表(独立于电台组 Sources,打开设置页时装载)。</summary>
    public ObservableCollection<MusicSourceRow> SettingsSources { get; } = [];

    /// <summary>设置页添加行:名称/地址/类型(芯片维护,M99)。</summary>
    [ObservableProperty]
    public partial string SettingsSourceName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SettingsSourceUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SettingsSourceKind { get; set; } = MusicSourceKinds.M3u;

    /// <summary>设置页状态行(添加/删除结果;空 = 静默)。</summary>
    [ObservableProperty]
    public partial string SettingsStatus { get; set; } = string.Empty;

    /// <summary>重载设置页源列表(名称+类型徽标,行选中动作在设置页不用)。</summary>
    public void ReloadSettingsSources()
    {
        SettingsSources.Clear();
        foreach (var source in _db.GetSources())
        {
            SettingsSources.Add(new MusicSourceRow(source, select: _ => { }));
        }
    }

    /// <summary>设置页添加音源(名称可空取 host;kind 芯片选择;成功后刷新列表与侧栏)。</summary>
    public async Task<string> AddSourceFromSettingsAsync(string name, string url, string kind)
    {
        var trimmedUrl = url.Trim();
        if (trimmedUrl.Length == 0)
        {
            return "先填源地址再添加。";
        }

        if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("http" or "https"))
        {
            return "源地址无效:填 http(s):// 开头的完整地址。";
        }

        var config = new MusicSourceConfig(
            string.IsNullOrWhiteSpace(name) ? parsed.Host : name.Trim(),
            string.IsNullOrWhiteSpace(kind) ? MusicSourceKinds.M3u : kind,
            trimmedUrl);
        await AddConfiguredSourceAsync(config);
        ReloadSettingsSources();
        return string.Empty;
    }

    /// <summary>设置页删除音源(确认在视图层做;成功后刷新列表与侧栏)。</summary>
    public async Task RemoveSettingsSourceAsync(long id)
    {
        await RemoveSourceByIdAsync(id);
        ReloadSettingsSources();
    }

    /// <summary>按当前语言重建归组芯片(稳定键保留,选中态按当前 Category 恢复)。</summary>
    private void BuildCategoryChips()
    {
        CategoryChips.Clear();
        foreach (var (key, name) in new[]
        {
            (CategoryHome, Tr.R(Lang.Home.Title)),
            (CategoryAll, Tr.R(Lang.Category.All)),
            (CategoryAlbums, Tr.R(Lang.Category.Albums)),
            (CategoryArtists, Tr.R(Lang.Category.Artists)),
            (CategoryRadio, Tr.R(Lang.Category.Radio)),
            (CategoryFavorites, Tr.R(Lang.Category.Favorites)),
            (CategoryMostPlayed, Tr.R(Lang.Category.MostPlayed)),
            (CategoryRecent, Tr.R(Lang.Category.RecentlyPlayed)),
            (CategoryPlaylists, Tr.R(Lang.Category.Playlists)),
        })
        {
            CategoryChips.Add(new CategoryChipViewModel(key, name));
        }

        SyncCategoryChipSelection();
    }

    private void SyncCategoryChipSelection()
    {
        foreach (var chip in CategoryChips)
        {
            chip.IsCurrent = chip.Key == Category
                || (chip.Key == CategoryPlaylists && Category.StartsWith(PlaylistDetailPrefix, StringComparison.Ordinal));
        }
    }

    /// <summary>语言切换:重建归组芯片显示名并重载当前墙面与状态行。</summary>
    public async Task RefreshLocalized()
    {
        BuildCategoryChips();
        await ReloadAsync();
    }

    partial void OnCategoryChanged(string value)
    {
        // Show* 是 Category 的派生计算属性:必须逐个广播,否则视图 IsVisible 绑定停在初始状态
        // (切组后旧视图不关、新视图不开——用户看到的"电台页还是曲库/空白"即此因)。
        OnPropertyChanged(nameof(ShowAll));
        OnPropertyChanged(nameof(ShowHome));
        OnPropertyChanged(nameof(ShowRecentEmpty));
        OnPropertyChanged(nameof(ShowAlbums));
        OnPropertyChanged(nameof(ShowArtists));
        OnPropertyChanged(nameof(ShowRadio));
        OnPropertyChanged(nameof(ShowFavorites));
        OnPropertyChanged(nameof(ShowMostPlayed));
        OnPropertyChanged(nameof(ShowRecent));
        OnPropertyChanged(nameof(ShowPlaylists));
        OnPropertyChanged(nameof(ShowPlaylistDetail));
        OnPropertyChanged(nameof(IsInPlaylistDetail));
        OnPropertyChanged(nameof(IsAllStationsSelected));
        SyncCategoryChipSelection();
        SetContextHeader(null); // 离开专辑/歌手/歌单详情:页头恢复常规大标题。
        NotifyPageHeader();
        _ = ReloadAsync();
    }

    partial void OnSearchTextChanged(string value) => _ = ReloadAsync();

    /// <summary>重扫本地曲库(TagLib 读标签;批量入库)。</summary>
    [RelayCommand]
    public async Task RescanAsync()
    {
        if (!Directory.Exists(_musicRoot))
        {
            StatusLine = Tr.R(Lang.Status.RootMissing);
            return;
        }

        IsBusy = true;
        try
        {
            StatusLine = Tr.R(Lang.Status.Scanning);
            var coverDir = Path.Combine(_db.DataDirectory, "CoverCache");
            var report = await Task.Run(() => MusicLibraryScanner.Scan(
                _musicRoot, _db, coverCacheDir: coverDir));
            await Task.Run(() => PruneOrphanCovers(coverDir));
            await ReloadAsync();
            StatusLine = Tr.F(Lang.Status.ScanDoneFormat, report.Upserted, report.Pruned, report.Skipped, MusicTrackCount);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or TagLib.UnsupportedFormatException or TagLib.CorruptFileException)
        {
            StatusLine = Tr.F(Lang.Status.ScanFailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>开库后调用:装当前组视图(不自动扫描,等用户点)。</summary>
    public Task ReloadAsync()
    {
        var search = SearchText.Trim();
        Tracks.Clear();
        Albums.Clear();
        Artists.Clear();
        Stations.Clear();
        switch (Category)
        {
            case CategoryHome:
                _homeStats = _db.GetLibraryStats();
                OnPropertyChanged(nameof(HomeStats));
                OnPropertyChanged(nameof(HomeSizeText));
                OnPropertyChanged(nameof(ShowHomeEmpty));
                OnPropertyChanged(nameof(ShowRecentEmpty));
                HomeRecent.Clear();
                foreach (var track in _db.GetRecentlyPlayed(6))
                {
                    HomeRecent.Add(HomeRow(track));
                }

                HomeAlbums.Clear();
                foreach (var album in _db.GetAlbums().OrderByDescending(a => a.Tracks).Take(5))
                {
                    HomeAlbums.Add(new AlbumCardViewModel(album.AlbumKey, album.Album, album.Artist,
                        album.Tracks, album.DurationMs, NullIfEmpty(album.CoverPath)));
                }

                StatusLine = Tr.R(Lang.Home.Title);
                break;
            case CategoryAlbums:
                foreach (var album in _db.GetAlbums()
                    .Where(a => search.Length == 0
                        || a.Album.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || a.Artist.Contains(search, StringComparison.OrdinalIgnoreCase)))
                {
                    Albums.Add(new AlbumCardViewModel(album.AlbumKey, album.Album, album.Artist,
                        album.Tracks, album.DurationMs, NullIfEmpty(album.CoverPath)));
                }

                StatusLine = Tr.F(Lang.Status.AlbumsFormat, Albums.Count);
                break;
            case CategoryArtists:
                foreach (var artist in _db.GetArtists()
                    .Where(a => search.Length == 0 || a.Artist.Contains(search, StringComparison.OrdinalIgnoreCase)))
                {
                    Artists.Add(new ArtistCardViewModel(artist.Artist, artist.Tracks, artist.Albums));
                }

                StatusLine = Tr.F(Lang.Status.ArtistsFormat, Artists.Count);
                break;
            case CategoryRadio:
                foreach (var station in _db.GetStations()
                    .Where(s => (SelectedSource is null || s.SourceId == SelectedSource.Source.Id)
                        && (GroupFilter is null || NormalizeGroupKey(s.Group) == GroupFilter)
                        && (search.Length == 0
                        || s.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || s.Group.Contains(search, StringComparison.OrdinalIgnoreCase))))
                {
                    Stations.Add(StationRow(station));
                }

                Sources.Clear();
                foreach (var source in _db.GetSources())
                {
                    Sources.Add(new MusicSourceRow(source, select: SelectSource));
                }

                // 源芯片(全部电台 + 各源):移动端无侧栏时的唯一选源入口;桌面与侧栏双入口等价。
                SourceChips.Clear();
                SourceChips.Add(new CategoryChipViewModel("all", Tr.R(Lang.Sidebar.AllStations)));
                foreach (var source in _db.GetSources())
                {
                    SourceChips.Add(new CategoryChipViewModel(source.Id.ToString(), source.Name));
                }

                SyncSourceChipSelection();

                // 行对象是重建的:按 id 找回选中(源已删则回落全部源),不触发二次重载。
                var selected = Sources.FirstOrDefault(s => s.Source.Id == _selectedSource?.Source.Id);
                if (!ReferenceEquals(_selectedSource, selected))
                {
                    // 行对象重建回指:仅刷新引用与高亮,组过滤保留(reload:false + 不清组)。
                    SelectSourceCore(selected, reload: false, clearGroupFilter: false);
                }
                else
                {
                    SyncSourceSelection();
                }

                RebuildGroupChips();

                // 搜歌源(GD 等):切到即装推荐歌手并默认搜首位(QQ音乐式开屏);
                // 防重装哨兵按源 id,打字过滤/重载不重装。非搜歌源(站点源/全部电台)清推荐。
                if (IsSearchKindSource && SelectedSource is { } searchSource)
                {
                    _ = LoadRecommendsAsync(searchSource.Source.Id.ToString());
                }
                else
                {
                    ClearRecommends();
                }

                // 侧栏在线源直达:重载完成后按 pending id 选中(带组则同时应用过滤)。
                if (_pendingSourceId is { } pid)
                {
                    _pendingSourceId = null;
                    SelectSourceById(pid);
                    if (_pendingGroupId == pid)
                    {
                        _pendingGroupId = null;
                        GroupFilter = _pendingGroup; // 组过滤最后应用(SelectSourceById 会清,顺序敏感)。
                        _ = ReloadAsync(); // 本次装载用的是设置前的过滤值:再装一次使组内列表生效。
                    }
                }

                StatusLine = Tr.F(Lang.Status.RadioFormat, Stations.Count, Sources.Count);
                break;
            case CategoryPlaylists:
                Playlists.Clear();
                foreach (var playlist in _db.GetPlaylists())
                {
                    Playlists.Add(new PlaylistCardViewModel(playlist.Id, playlist.Name,
                        playlist.TrackCount, NullIfEmpty(playlist.CoverPath)));
                }

                StatusLine = Tr.F(Lang.Status.PlaylistsFormat, Playlists.Count);
                break;
            case var detail when detail.StartsWith(PlaylistDetailPrefix, StringComparison.Ordinal):
            {
                var playlist = _db.GetPlaylists().FirstOrDefault(p =>
                    p.Id == CurrentPlaylistId);
                if (playlist is null)
                {
                    Category = CategoryPlaylists;
                    break;
                }

                Tracks.Clear();
                foreach (var track in _db.GetPlaylistTracks(playlist.Id))
                {
                    Tracks.Add(TrackRow(track));
                }

                // 头图卡(QQ 音乐歌单详情):歌单名 + 曲目数 + 封面(封面缓存有则用)。
                SetContextHeader(playlist.Name, Tr.F(Lang.Summary.PlaylistTracks, playlist.TrackCount),
                    NullIfEmpty(playlist.CoverPath), "ListMusic");
                StatusLine = Tr.F(Lang.Status.PlaylistDetailFormat, playlist.Name, Tracks.Count);
                break;
            }
            case CategoryFavorites:
                FillTracks(_db.GetFavoriteTracks(), Tr.R(Lang.Category.Favorites));
                break;
            case CategoryMostPlayed:
                FillTracks(_db.GetMostPlayed(), Tr.R(Lang.Category.MostPlayed));
                break;
            case CategoryRecent:
                FillTracks(_db.GetRecentlyPlayed(), Tr.R(Lang.Category.RecentlyPlayed));
                OnPropertyChanged(nameof(RecentSummary)); // 页头摘要随装载刷新(M105)
                ShowHistoryDetails = false; // 离开重进收起(M111)
                HistoryDetails.Clear();
                break;
            default:
                FillTracks(search.Length == 0
                    ? _db.GetAllTracks()
                    : _db.SearchTracks(search, 500), Tr.R(Lang.Category.All));
                break;
        }

        RefreshCurrentHighlight();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsPlaylistsEmpty));
        NotifyPageHeader(); // 计数随重载落定(QQ 音乐式标题旁裸数字)。
        return Task.CompletedTask;
    }

    private long MusicTrackCount => _db.CountTracks();

    private void FillTracks(IReadOnlyList<MusicTrack> tracks, string label)
    {
        foreach (var track in tracks)
        {
            Tracks.Add(TrackRow(track));
        }

        StatusLine = Tr.F(Lang.Status.ListFormat, label, Tracks.Count);
    }

    private MusicTrackRowViewModel TrackRow(MusicTrack track)
    {
        var row = new MusicTrackRowViewModel(track, r => PlayTrack(r), r =>
        {
            _db.SetTracksFavorite([r.Track.FilePath], !r.Track.Favorite);
            r.Track = r.Track with { Favorite = !r.Track.Favorite };
            r.RefreshFavorite();
            if (Category == CategoryFavorites)
            {
                _ = ReloadAsync(); // 收藏列表里取消收藏即出列(QQ 音乐行为)。
            }
        });
        return row;
    }

    /// <summary>首页「最近在听」行:点击整列入队从该行起播(与曲库行同语义)。</summary>
    private MusicTrackRowViewModel HomeRow(MusicTrack track) =>
        new(track, r =>
        {
            _db.BumpPlay(r.Track.FilePath);
            RefreshCurrentHighlight();
            var start = HomeRecent.IndexOf(r);
            _ = _nowPlaying.PlayQueueAsync(HomeRecent.Select(TrackItem).ToList(), Math.Max(0, start));
            StatusLine = Tr.F(Lang.Status.PlayingFormat, r.Track.Title, r.Track.Artist);
        }, r =>
        {
            _db.SetTracksFavorite([r.Track.FilePath], !r.Track.Favorite);
            r.Track = r.Track with { Favorite = !r.Track.Favorite };
            r.RefreshFavorite();
        });

    private MusicStationRowViewModel StationRow(MusicStation station) =>
        new(station, r =>
        {
            _ = _nowPlaying.PlayQueueAsync(
                [new NowPlayingItem(r.Station.Name, Kind: NowPlayingKinds.Station, PlayTarget: r.Station.Url)], 0);
            StatusLine = Tr.F(Lang.Status.PlayingFormat, r.Station.Name, r.Station.Group);
        },
            r =>
            {
                var now = _db.SetStationFavorite(r.Station.Id, !r.Station.Favorite);
                r.Station = r.Station with { Favorite = now };
                r.RefreshFavorite();
                RaiseSourcesChanged(); // 收藏电台分区随收藏变化重建(侧栏)。
                return now;
            });

    /// <summary>播一首曲目:当前视图整列入队(该行起播),连播走播放中心。</summary>
    private void PlayTrack(MusicTrackRowViewModel row)
    {
        _db.BumpPlay(row.Track.FilePath);
        RefreshCurrentHighlight();
        var start = Tracks.IndexOf(row);
        _ = _nowPlaying.PlayQueueAsync(Tracks.Select(TrackItem).ToList(), Math.Max(0, start));
        StatusLine = Tr.F(Lang.Status.PlayingFormat, row.Track.Title, row.Track.Artist);
    }

    /// <summary>播放全部:当前列表从头整列入队(QQ 音乐式批量动作;曲库/收藏/歌单详情/专辑内共用)。</summary>
    [RelayCommand]
    private void PlayAll()
    {
        if (Tracks.Count == 0)
        {
            return;
        }

        _ = _nowPlaying.PlayQueueAsync(Tracks.Select(TrackItem).ToList(), 0);
        StatusLine = Tr.F(Lang.Status.PlayingFormat, Tracks[0].Track.Title, Tracks[0].Track.Artist);
    }

    /// <summary>在线结果播放全部:整列入队,从首曲解析起播(QQ 音乐搜索结果同款批量动作)。</summary>
    [RelayCommand]
    private void PlayAllOnline()
    {
        if (_onlineItems.Count == 0)
        {
            return;
        }

        _ = _nowPlaying.PlayQueueAsync(_onlineItems, 0);
        StatusLine = Tr.F(Lang.Status.PlayingFormat, _onlineItems[0].Title, _onlineItems[0].Artist);
    }

    /// <summary>卡片墙悬停播放:整张专辑从头入队(QQ 音乐卡片浮层;封面缓存随条目带上)。</summary>
    [RelayCommand]
    private void PlayAlbum(AlbumCardViewModel? album)
    {
        if (album is not null)
        {
            PlayTracksNow(_db.GetTracksByAlbum(album.Key));
        }
    }

    /// <summary>卡片墙悬停播放:整位歌手曲目入队。</summary>
    [RelayCommand]
    private void PlayArtist(ArtistCardViewModel? artist)
    {
        if (artist is not null)
        {
            PlayTracksNow(_db.GetTracksByArtist(artist.Name));
        }
    }

    /// <summary>卡片墙悬停播放:整份歌单入队。</summary>
    [RelayCommand]
    private void PlayPlaylist(PlaylistCardViewModel? playlist)
    {
        if (playlist is not null)
        {
            PlayTracksNow(_db.GetPlaylistTracks(playlist.Id));
        }
    }

    /// <summary>卡片播放公共管线:曲目集合转队列条目从头起播,首曲计一次播放。</summary>
    private void PlayTracksNow(IReadOnlyList<MusicTrack> tracks)
    {
        if (tracks.Count == 0)
        {
            return;
        }

        var items = tracks.Select(t => new NowPlayingItem(t.Title, t.Artist, t.Album,
            NowPlayingKinds.Local, FullPathOf(t.FilePath), CoverPath: NullIfEmpty(t.CoverPath))).ToList();
        _db.BumpPlay(tracks[0].FilePath);
        _ = _nowPlaying.PlayQueueAsync(items, 0);
        StatusLine = Tr.F(Lang.Status.PlayingFormat, tracks[0].Title, tracks[0].Artist);
    }

    /// <summary>曲库行 → 队列条目(PlayTarget 存完整路径,续播/落盘用它)。</summary>
    private NowPlayingItem TrackItem(MusicTrackRowViewModel row)
    {
        return new NowPlayingItem(row.Track.Title, row.Track.Artist, row.Track.Album,
            NowPlayingKinds.Local, FullPathOf(row.Track.FilePath), CoverPath: NullIfEmpty(row.Track.CoverPath));
    }

    /// <summary>库曲目 → 队列条目(AI 本地连播管线复用;绝对路径 + 封面,M93)。</summary>
    public NowPlayingItem TrackItemOf(MusicTrack track) =>
        new(track.Title, track.Artist, track.Album, NowPlayingKinds.Local,
            FullPathOf(track.FilePath), CoverPath: NullIfEmpty(track.CoverPath));

    /// <summary>在线搜歌并整列连播(AI play_online_music 工具管线,M93):
    /// 优先当前选中搜歌源,回落首个搜歌源;直链解析与连播由播放中心承担。</summary>
    public async Task<string> SearchAndPlayOnlineAsync(string keyword)
    {
        var trimmed = keyword.Trim();
        if (trimmed.Length == 0)
        {
            return "先给一个歌名或歌手关键词。";
        }

        var source = SelectedSource is { } selected && MusicSourceKinds.IsSearchKind(selected.Source.Kind)
            ? selected.Source
            : _db.GetSources().FirstOrDefault(s => MusicSourceKinds.IsSearchKind(s.Kind));
        if (source is null)
        {
            return "没有已配置的搜歌音源:先在「在线电台」添加 GD 音乐台或自建 API 源。";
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
        await _nowPlaying.PlayQueueAsync(items, 0);
        StatusLine = Tr.F(Lang.Status.PlayingFormat, items[0].Title, items[0].Artist);
        return $"已播放「{items[0].Title}」,搜索结果 {items.Count} 首全部入队连播(源:{source.Name})。";
    }

    /// <summary>库内相对路径 → 完整路径(绝对路径原样)。</summary>
    private string FullPathOf(string filePath) =>
        Path.IsPathRooted(filePath) ? filePath : Path.Combine(_musicRoot, filePath);

    /// <summary>清理封面缓存孤儿:删掉不再被任何曲目引用的缓存文件(扫描后自动维护)。</summary>
    private void PruneOrphanCovers(string coverDir)
    {
        try
        {
            if (!Directory.Exists(coverDir))
            {
                return;
            }

            var used = _db.GetUsedCoverPaths().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(coverDir))
            {
                if (!used.Contains(file))
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 缓存清理失败不影响曲库(下次扫描再试)。
            System.Diagnostics.Trace.WriteLine($"[CView] 封面缓存清理失败:{ex.Message}");
        }
    }

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>连播换歌/手动切歌时联动曲库行高亮(按播放中心当前条目;首页/电台行同参,M106)。</summary>
    private void RefreshCurrentHighlight()
    {
        var current = _nowPlaying.CurrentItem;
        foreach (var row in Tracks)
        {
            row.IsCurrent = current is { Kind: NowPlayingKinds.Local }
                && row.Track.FilePath == current.PlayTarget;
        }

        foreach (var row in HomeRecent)
        {
            row.IsCurrent = current is { Kind: NowPlayingKinds.Local }
                && row.Track.FilePath == current.PlayTarget;
        }

        foreach (var row in Stations)
        {
            row.IsCurrent = current is { Kind: NowPlayingKinds.Station }
                && row.Station.Url == current.PlayTarget;
        }
    }

    /// <summary>进专辑曲目列表(按专辑键过滤装进 Tracks,组名借位显示)。</summary>
    public async Task OpenAlbumAsync(AlbumCardViewModel album)
    {
        Category = CategoryAll;
        SearchText = string.Empty;
        Tracks.Clear();
        foreach (var track in _db.GetTracksByAlbum(album.Key))
        {
            Tracks.Add(TrackRow(track));
        }

        StatusLine = Tr.F(Lang.Status.AlbumOpenFormat, album.Album, Tracks.Count, album.Artist);
        // 头图卡(QQ 音乐专辑详情):专辑名 + 曲数/时长 + 封面。
        SetContextHeader(album.Album, Tr.F(Lang.Summary.AlbumTracksMinutes, Tracks.Count, album.DurationMs / 60000),
            album.CoverPath, "Disc3");
        NotifyPageHeader(); // 专辑直达改变了 Tracks 计数(标题旁数字跟随)。
        await Task.CompletedTask;
    }

    /// <summary>进歌手曲目列表。</summary>
    public async Task OpenArtistAsync(ArtistCardViewModel artist)
    {
        Category = CategoryAll;
        SearchText = string.Empty;
        Tracks.Clear();
        foreach (var track in _db.GetTracksByArtist(artist.Name))
        {
            Tracks.Add(TrackRow(track));
        }

        StatusLine = Tr.F(Lang.Status.ArtistOpenFormat, artist.Name, Tracks.Count);
        // 头图卡(QQ 音乐歌手页):歌手名 + 专辑/曲目统计,无封面给话筒占位。
        SetContextHeader(artist.Name, artist.Summary, null, "Mic2");
        NotifyPageHeader();
        await Task.CompletedTask;
    }

    /// <summary>收藏/取消收藏当前列表选中曲目(按多数态反向)。</summary>
    [RelayCommand]
    public void ToggleFavorite()
    {
        if (Tracks.Count == 0)
        {
            return;
        }

        var makeFavorite = Tracks.Any(t => !t.IsFavorite);
        _db.SetTracksFavorite(Tracks.Select(t => t.Track.FilePath).ToList(), makeFavorite);
        foreach (var row in Tracks)
        {
            row.Track = row.Track with { Favorite = makeFavorite };
            row.RefreshFavorite();
        }

        StatusLine = Tr.F(makeFavorite ? Lang.Status.FavOnFormat : Lang.Status.FavOffFormat, Tracks.Count);
    }

    /// <summary>添加电台源并拉取入库(按 kind 走对应 Provider;失败写状态行不炸界面)。</summary>
    [RelayCommand]
    public async Task AddSourceAsync(string? kindOverride = null)
    {
        var url = NewSourceUrl.Trim();
        if (url.Length == 0)
        {
            StatusLine = Tr.R(Lang.Status.SourceUrlRequired);
            return;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("http" or "https" or "file"))
        {
            StatusLine = Tr.R(Lang.Status.SourceUrlInvalid);
            return;
        }

        var name = string.IsNullOrWhiteSpace(NewSourceName) ? parsed.Host : NewSourceName.Trim();
        var config = new MusicSourceConfig(name, kindOverride ?? MusicSourceKinds.M3u, url);
        await AddConfiguredSourceAsync(config);
        NewSourceName = string.Empty;
        NewSourceUrl = string.Empty;
    }

    /// <summary>按完整配置加源并拉取(内置清单播种走此入口;kind 专属参数随 config 进库,取用时还原)。</summary>
    public async Task AddConfiguredSourceAsync(MusicSourceConfig config)
    {
        if (HasSource(config.Kind, config.Url))
        {
            // 同类型同地址已在场:不重复入库(侧栏重复源即此因的存量,播种前自愈清理)。
            StatusLine = Tr.F(Lang.Status.SourceExistsFormat, config.Name);
            return;
        }

        IsBusy = true;
        try
        {
            var source = _db.AddSource(config.Name, config.Url, config.Kind, config.EncodeParams());
            RaiseSourcesChanged();
            var added = await PullSourceAsync(source);
            // 先重载再写状态:ReloadAsync 会覆盖状态行,添加结果要最后落。
            await ReloadAsync();
            StatusLine = added >= 0
                ? Tr.F(Lang.Status.SourceAddedFormat, source.Name, added)
                : Tr.F(Lang.Status.SourceAddedPullFailedFormat, source.Name);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>重拉全部源(表空/网络失败后补)。</summary>
    [RelayCommand]
    public async Task RefreshStationsAsync()
    {
        IsBusy = true;
        try
        {
            var total = 0;
            foreach (var source in _db.GetSources())
            {
                var added = await PullSourceAsync(source);
                total += Math.Max(added, 0);
            }

            await ReloadAsync();
            StatusLine = Tr.F(Lang.Status.PullDoneFormat, total);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>拉单源 M3U 入站点表;网络失败返回 -1(不炸界面)。</summary>
    private async Task<int> PullSourceAsync(MusicSource source)
    {
        try
        {
            var provider = MusicSourceProviders.Resolve(source.Kind);
            if (provider is null || !provider.SupportsStationPull)
            {
                // 在线搜歌源(GD/自建API)无站点清单可拉:视为成功(0),歌曲走在线搜索。
                return 0;
            }

            var entries = await provider.PullStationsAsync(
                MusicSourceConfig.FromSource(source), CancellationToken.None);
            var stations = entries
                .Select(e => (e.Name, e.Url, e.Group, source.Id))
                .ToList();
            return _db.UpsertStations(stations);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or System.Net.Sockets.SocketException or TaskCanceledException
            or InvalidOperationException or MusicSourceException)
        {
            return -1;
        }
    }

    // —— 歌单(M55) ——

    /// <summary>歌单墙卡片。</summary>
    public sealed record PlaylistCardViewModel(
        long Id, string Name, int TrackCount, string? CoverPath);

    /// <summary>内联新建歌单(名字空则忽略;成功后停留歌单墙)。</summary>
    [RelayCommand]
    public async Task CreatePlaylistAsync()
    {
        var name = NewPlaylistName.Trim();
        if (name.Length == 0)
        {
            StatusLine = Tr.R(Lang.Status.PlaylistNameRequired);
            return;
        }

        var createdName = await CreatePlaylistNamedAsync(name);
        NewPlaylistName = string.Empty;
        StatusLine = Tr.F(Lang.Status.PlaylistCreatedFormat, createdName);
    }

    /// <summary>按名字建歌单并刷新(右键菜单「新歌单」与内联输入共用);返回歌单 id。</summary>
    public async Task<long> CreatePlaylistNamedAsync(string name)
    {
        var created = _db.CreatePlaylist(name.Trim());
        await ReloadAsync();
        return created.Id;
    }

    /// <summary>进歌单详情(卡片点击)。</summary>
    public async Task OpenPlaylistAsync(PlaylistCardViewModel playlist)
    {
        Category = $"{PlaylistDetailPrefix}{playlist.Id}";
        await Task.CompletedTask;
    }

    /// <summary>重命名当前歌单(详情页 ✎;头图卡与页头即时跟随,M94 补上 M55 就有的 DB 方法 UI)。</summary>
    public async Task RenameCurrentPlaylistAsync(string name)
    {
        var trimmed = name.Trim();
        if (CurrentPlaylistId is not { } id || trimmed.Length == 0)
        {
            return;
        }

        var old = _db.GetPlaylists().FirstOrDefault(p => p.Id == id)?.Name ?? string.Empty;
        _db.RenamePlaylist(id, trimmed);
        SetContextHeader(trimmed, Tr.F(Lang.Summary.PlaylistTracks, Tracks.Count),
            ContextCoverPath, "ListMusic"); // 头图卡标题即时跟随
        NotifyPageHeader();
        StatusLine = Tr.F(Lang.Status.PlaylistRenamedFormat, old, trimmed);
        await ReloadAsync();
    }

    /// <summary>删除当前歌单(详情页;视图层先确认,删除后回落歌单墙)。</summary>
    public async Task DeleteCurrentPlaylistAsync()
    {
        if (CurrentPlaylistId is not { } id)
        {
            return;
        }

        var name = _db.GetPlaylists().FirstOrDefault(p => p.Id == id)?.Name ?? string.Empty;
        _db.DeletePlaylist(id);
        Category = CategoryPlaylists;
        StatusLine = Tr.F(Lang.Status.PlaylistDeletedFormat, name);
        await Task.CompletedTask;
    }

    /// <summary>曲目加入歌单(右键菜单;成功刷新状态行)。</summary>
    public async Task AddTrackToPlaylistAsync(long playlistId, string filePath)
    {
        _db.AddTracksToPlaylist(playlistId, [filePath]);
        var name = _db.GetPlaylists().FirstOrDefault(p => p.Id == playlistId)?.Name ?? string.Empty;
        if (IsInPlaylistDetail && CurrentPlaylistId == playlistId)
        {
            await ReloadAsync(); // 详情页内加入:列表即时可见
        }

        StatusLine = Tr.F(Lang.Status.AddedToPlaylistFormat, name);
    }

    /// <summary>从 M3U 条目导入歌单(M108):仅收库内文件(非库内路径会静默消失,故过滤并报数);
    /// 路径按库根归一后对账;歌单名空则用文件名兜底由调用方填。</summary>
    public async Task<string> ImportPlaylistFromM3UAsync(string playlistName, IEnumerable<string> urls)
    {
        var trimmedName = playlistName.Trim();
        if (trimmedName.Length == 0)
        {
            return "先给歌单名再导入。";
        }

        var libraryPaths = _db.GetAllTracks().Select(t => t.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fullPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in libraryPaths)
        {
            fullPaths.Add(path);
            fullPaths.Add(FullPathOf(path));
        }

        var all = urls.Select(u => u.Trim()).Where(u => u.Length > 0).ToList();
        var matched = all
            .Where(u => !u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            .Select(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : u)
            .Where(u => fullPaths.Contains(u))
            .ToList();

        var created = await CreatePlaylistNamedAsync(trimmedName);
        if (matched.Count > 0)
        {
            _db.AddTracksToPlaylist(created, matched.Select(RelativeOf));
        }

        await ReloadAsync();
        return Tr.F(Lang.Status.ImportDoneFormat, matched.Count, all.Count, trimmedName);
    }

    /// <summary>绝对路径 → 库内相对路径(不在根下原样返回;导入对账用,M108)。</summary>
    private string RelativeOf(string path) =>
        Path.GetFullPath(path).StartsWith(Path.GetFullPath(_musicRoot), StringComparison.OrdinalIgnoreCase)
            ? Path.GetRelativePath(Path.GetFullPath(_musicRoot), path)
            : path;

    /// <summary>歌单详情内上移/下移曲目(M100;仅详情态生效,交换后重载列表)。</summary>
    public async Task MovePlaylistTrackAsync(string filePath, int direction)
    {
        if (CurrentPlaylistId is not { } id)
        {
            return;
        }

        var moved = _db.MovePlaylistTrack(id, filePath, direction);
        if (moved)
        {
            await ReloadAsync();
            StatusLine = Tr.R(direction < 0 ? Lang.Status.MovedUp : Lang.Status.MovedDown);
        }
    }

    /// <summary>歌单详情内移出一首(行内 ✕)。</summary>
    public async Task RemoveTrackFromPlaylistAsync(string filePath)
    {
        if (CurrentPlaylistId is not { } id)
        {
            return;
        }

        _db.RemoveTrackFromPlaylist(id, filePath);
        await ReloadAsync();
        StatusLine = Tr.R(Lang.Status.RemovedFromPlaylist);
    }

    /// <summary>删除电台源(站点随删;删的是选中源则回落全部源)。</summary>
    public void RemoveSource(MusicSourceRow row)
    {
        _db.RemoveSource(row.Source.Id);
        Sources.Remove(row);
        RaiseSourcesChanged();
        StatusLine = Tr.F(Lang.Status.SourceRemovedFormat, row.Source.Name);
        if (ReferenceEquals(SelectedSource, row))
        {
            SelectedSource = null;
        }
        else
        {
            _ = ReloadAsync();
        }
    }

    /// <summary>播放指定电台(侧栏「收藏电台」点击):直播态入播放中心。</summary>
    public void PlayStationById(long stationId)
    {
        var station = _db.GetStations().FirstOrDefault(st => st.Id == stationId);
        if (station is null)
        {
            return;
        }

        _ = _nowPlaying.PlayQueueAsync(
            [new NowPlayingItem(station.Name, Kind: NowPlayingKinds.Station, PlayTarget: station.Url)], 0);
        StatusLine = Tr.F(Lang.Status.PlayingFormat, station.Name, station.Group);
    }

    /// <summary>按 id 删源(侧栏源项右键;确认已在视图层做)。</summary>
    public async Task RemoveSourceByIdAsync(long id)
    {
        var name = _db.GetSources().FirstOrDefault(s => s.Id == id)?.Name ?? string.Empty;
        _db.RemoveSource(id);
        RaiseSourcesChanged();
        if (SelectedSource?.Source.Id == id)
        {
            SelectedSource = null;
        }

        await ReloadAsync();
        StatusLine = Tr.F(Lang.Status.SourceRemovedFormat, name);
    }

    /// <summary>按 URL 添加在线源(侧栏「添加在线源」;默认 m3u,名取 host)。</summary>
    public async Task AddOnlineSourceAsync(string url)
    {
        NewSourceUrl = url;
        NewSourceName = string.Empty;
        await AddSourceAsync("m3u");
    }

    /// <summary>换音乐根目录(欢迎页/设置页);重置浏览态。</summary>
    public void ResetRoot(string musicRoot)
    {
        MusicRoot = musicRoot;
        OnPropertyChanged(nameof(MusicRoot));
        _ = ReloadAsync();
    }
}

/// <summary>归组芯片:稳定键 + 本地化显示名 + 当前组高亮。</summary>
public sealed partial class CategoryChipViewModel : ObservableObject
{
    public CategoryChipViewModel(string key, string name)
    {
        Key = key;
        Name = name;
    }

    /// <summary>稳定逻辑键(all/albums/artists/radio/favorites),随语言不变。</summary>
    public string Key { get; }

    /// <summary>当前语言的显示名。</summary>
    public string Name { get; }

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}
