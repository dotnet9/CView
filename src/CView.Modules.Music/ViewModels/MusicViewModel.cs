using System.Collections.ObjectModel;
using CView.Infrastructure.Library;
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
    public MusicTrackRowViewModel(MusicTrack track, Action<MusicTrackRowViewModel> play)
    {
        Track = track;
        _play = play;
    }

    private readonly Action<MusicTrackRowViewModel> _play;

    public MusicTrack Track { get; set; }

    public string Title => Track.Title;
    public string Artist => Track.Artist;
    public string Album => Track.Album;
    public string Duration => FormatDuration(Track.DurationMs);
    public bool IsFavorite => Track.Favorite;
    public string FavoriteGlyph => IsFavorite ? "♥" : "♡";

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [RelayCommand]
    private void Play() => _play(this);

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

/// <summary>专辑卡(专辑墙)。</summary>
public sealed record AlbumCardViewModel(
    string Key, string Album, string Artist, int Tracks, long DurationMs)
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
    public const string CategoryAlbums = "albums";
    public const string CategoryArtists = "artists";
    public const string CategoryRadio = "radio";
    public const string CategoryFavorites = "favorites";
    public const string CategoryMostPlayed = "most-played";

    private readonly MusicDatabase _db;
    private readonly Action<string, string> _playFile;
    private readonly Action<string, string> _playLive;
    private readonly string _musicRoot;
    private readonly SettingsStore _settings;

    public MusicViewModel(MusicDatabase db, string musicRoot, SettingsStore settings,
        Action<string, string> playFile, Action<string, string> playLive)
    {
        _db = db;
        _musicRoot = musicRoot;
        _settings = settings;
        _playFile = playFile;
        _playLive = playLive;
        MusicRoot = musicRoot;
        BuildCategoryChips();
    }

    /// <summary>音乐根目录(设置页展示)。</summary>
    public string MusicRoot { get; private set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = Tr.R(Lang.Status.Initial);

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string Category { get; set; } = CategoryAll;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>当前播放曲目(播放条展示;null = 没在播本地曲目)。</summary>
    [ObservableProperty]
    public partial MusicTrackRowViewModel? Current { get; set; }

    /// <summary>播放条显隐(有当前曲目才显示)。</summary>
    public bool HasCurrent => Current is not null;

    // —— 分组视图显隐 ——

    public bool ShowAll => Category == CategoryAll;
    public bool ShowAlbums => Category == CategoryAlbums;
    public bool ShowArtists => Category == CategoryArtists;
    public bool ShowRadio => Category == CategoryRadio;
    public bool ShowFavorites => Category == CategoryFavorites;
    public bool ShowMostPlayed => Category == CategoryMostPlayed;

    /// <summary>归组芯片点击(专辑/歌手直达卡片;电台页拉源后进电台)。</summary>
    [RelayCommand]
    private Task SelectCategory(string? key)
    {
        Category = key ?? CategoryAll;
        return Task.CompletedTask;
    }

    /// <summary>曲库空态(全部组且无曲目)。</summary>
    public bool IsEmpty => Category is CategoryAll or CategoryFavorites && Tracks.Count == 0;

    partial void OnCurrentChanged(MusicTrackRowViewModel? value) => OnPropertyChanged(nameof(HasCurrent));

    public ObservableCollection<MusicTrackRowViewModel> Tracks { get; } = [];
    public ObservableCollection<AlbumCardViewModel> Albums { get; } = [];
    public ObservableCollection<ArtistCardViewModel> Artists { get; } = [];
    public ObservableCollection<MusicStationRowViewModel> Stations { get; } = [];
    public ObservableCollection<MusicSourceRow> Sources { get; } = [];

    /// <summary>在线搜歌结果(选中 GD/自建API 源时,搜索框搜歌)。</summary>
    public ObservableCollection<OnlineSongRow> OnlineSongs { get; } = [];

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
        if (SelectedSource is null || IsBusy)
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

        IsBusy = true;
        try
        {
            var config = MusicSourceConfig.FromSource(SelectedSource.Source);
            var songs = await provider.SearchAsync(config, keyword, CancellationToken.None);
            OnlineSongs.Clear();
            foreach (var song in songs)
            {
                OnlineSongs.Add(new OnlineSongRow(song, row => ResolveAndPlayOnline(row.Song)));
            }

            HasSearchedOnline = true;
            OnPropertyChanged(nameof(ShowOnlineEmpty));
            OnPropertyChanged(nameof(ShowOnlineWelcome));
            StatusLine = Tr.F(Lang.Status.OnlineSearchDoneFormat, OnlineSongs.Count);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
            StatusLine = Tr.F(Lang.Status.OnlineSearchFailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>解析在线歌曲播放地址并起播(经 _playLive 主管线;解析期占 IsBusy 防双击)。</summary>
    private async Task ResolveAndPlayOnline(OnlineSong song)
    {
        var source = SelectedSource;
        if (source is null || IsBusy)
        {
            return;
        }

        var provider = MusicSourceProviders.Resolve(source.Source.Kind);
        if (provider is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var config = MusicSourceConfig.FromSource(source.Source);
            var url = await provider.ResolvePlayUrlAsync(config, song, CancellationToken.None);
            _playLive(song.Name, url);
            StatusLine = Tr.F(Lang.Status.PlayingFormat, song.Name, song.Artist);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
            or MusicSourceException or TaskCanceledException)
        {
            StatusLine = Tr.F(Lang.Status.OnlinePlayFailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>在线歌曲行(搜索结果一条)。</summary>
    public sealed partial class OnlineSongRow(OnlineSong song, Func<OnlineSongRow, Task> play) : ObservableObject
    {
        public OnlineSong Song { get; } = song;

        public string Name => Song.Name;

        public string Artist => Song.Artist;

        [RelayCommand]
        private Task Play() => play(this);
    }

    /// <summary>选中源行(左栏点击 → 右侧切该源资源;换源清在线结果,避免旧源歌曲误解析)。</summary>
    public void SelectSource(MusicSourceRow row) => SelectedSource = row;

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

    private void SelectSourceCore(MusicSourceRow? value, bool reload = true)
    {
        if (ReferenceEquals(_selectedSource, value))
        {
            return;
        }

        _selectedSource = value;
        OnlineSongs.Clear();
        HasSearchedOnline = false;
        OnPropertyChanged(nameof(SelectedSource));
        OnPropertyChanged(nameof(IsSearchKindSource));
        OnPropertyChanged(nameof(ShowOnlineEmpty));
        OnPropertyChanged(nameof(ShowOnlineWelcome));
        OnPropertyChanged(nameof(SelectedSourceName));
        SyncSourceSelection();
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

    public string SelectedSourceName => SelectedSource?.Source.Name ?? string.Empty;

    /// <summary>库内是否已有音乐源(内置清单播种按此判断;Sources 是当前组 UI 集合,开库时恒空不可用)。</summary>
    public bool HasAnySource => _db.GetSources().Count > 0;

    [ObservableProperty]
    public partial string NewSourceName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewSourceUrl { get; set; } = string.Empty;

    /// <summary>归组芯片(选中态随 Category 刷新)。</summary>
    public ObservableCollection<CategoryChipViewModel> CategoryChips { get; } = [];

    /// <summary>按当前语言重建归组芯片(稳定键保留,选中态按当前 Category 恢复)。</summary>
    private void BuildCategoryChips()
    {
        CategoryChips.Clear();
        foreach (var (key, name) in new[]
        {
            (CategoryAll, Tr.R(Lang.Category.All)),
            (CategoryAlbums, Tr.R(Lang.Category.Albums)),
            (CategoryArtists, Tr.R(Lang.Category.Artists)),
            (CategoryRadio, Tr.R(Lang.Category.Radio)),
            (CategoryFavorites, Tr.R(Lang.Category.Favorites)),
            (CategoryMostPlayed, Tr.R(Lang.Category.MostPlayed)),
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
            chip.IsCurrent = chip.Key == Category;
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
        SyncCategoryChipSelection();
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
            var report = await Task.Run(() => MusicLibraryScanner.Scan(_musicRoot, _db));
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
            case CategoryAlbums:
                foreach (var album in _db.GetAlbums()
                    .Where(a => search.Length == 0
                        || a.Album.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || a.Artist.Contains(search, StringComparison.OrdinalIgnoreCase)))
                {
                    Albums.Add(new AlbumCardViewModel(album.AlbumKey, album.Album, album.Artist, album.Tracks, album.DurationMs));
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

                // 行对象是重建的:按 id 找回选中(源已删则回落全部源),不触发二次重载。
                var selected = Sources.FirstOrDefault(s => s.Source.Id == _selectedSource?.Source.Id);
                if (!ReferenceEquals(_selectedSource, selected))
                {
                    SelectSourceCore(selected, reload: false);
                }
                else
                {
                    SyncSourceSelection();
                }

                StatusLine = Tr.F(Lang.Status.RadioFormat, Stations.Count, Sources.Count);
                break;
            case CategoryFavorites:
                FillTracks(_db.GetFavoriteTracks(), Tr.R(Lang.Category.Favorites));
                break;
            case CategoryMostPlayed:
                FillTracks(_db.GetMostPlayed(), Tr.R(Lang.Category.MostPlayed));
                break;
            default:
                FillTracks(search.Length == 0
                    ? _db.GetAllTracks()
                    : _db.SearchTracks(search, 500), Tr.R(Lang.Category.All));
                break;
        }

        RefreshCurrentHighlight();
        OnPropertyChanged(nameof(IsEmpty));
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
        var row = new MusicTrackRowViewModel(track, r => PlayTrack(r));
        return row;
    }

    private MusicStationRowViewModel StationRow(MusicStation station) =>
        new(station, r => _playLive(r.Station.Name, r.Station.Url),
            r =>
            {
                var now = _db.SetStationFavorite(r.Station.Id, !r.Station.Favorite);
                r.Station = r.Station with { Favorite = now };
                r.RefreshFavorite();
                return now;
            });

    /// <summary>播一首曲目:经外壳播放管线(PlayerWindow 带进度/音轨)。</summary>
    private void PlayTrack(MusicTrackRowViewModel row)
    {
        _db.BumpPlay(row.Track.FilePath);
        Current = row;
        RefreshCurrentHighlight();
        var fullPath = Path.IsPathRooted(row.Track.FilePath)
            ? row.Track.FilePath
            : Path.Combine(_musicRoot, row.Track.FilePath);
        _playFile(row.Track.Title, fullPath);
        StatusLine = Tr.F(Lang.Status.PlayingFormat, row.Track.Title, row.Track.Artist);
    }

    /// <summary>播放上一首/下一首(当前视图列表内循环)。</summary>
    [RelayCommand]
    private void Next()
    {
        if (Tracks.Count == 0)
        {
            return;
        }

        var index = Current is null ? -1 : Tracks.IndexOf(Tracks.FirstOrDefault(t => t.Track.FilePath == Current.Track.FilePath)!);
        PlayTrack(Tracks[(index + 1) % Tracks.Count]);
    }

    [RelayCommand]
    private void Previous()
    {
        if (Tracks.Count == 0)
        {
            return;
        }

        var index = Current is null ? 0 : Tracks.IndexOf(Tracks.FirstOrDefault(t => t.Track.FilePath == Current.Track.FilePath)!);
        PlayTrack(Tracks[(index - 1 + Tracks.Count) % Tracks.Count]);
    }

    private void RefreshCurrentHighlight()
    {
        foreach (var row in Tracks)
        {
            row.IsCurrent = Current is not null && row.Track.FilePath == Current.Track.FilePath;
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
            || parsed.Scheme is not ("http" or "https"))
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
        IsBusy = true;
        try
        {
            var source = _db.AddSource(config.Name, config.Url, config.Kind, config.EncodeParams());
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

    /// <summary>删除电台源(站点随删;删的是选中源则回落全部源)。</summary>
    public void RemoveSource(MusicSourceRow row)
    {
        _db.RemoveSource(row.Source.Id);
        Sources.Remove(row);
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

    /// <summary>换音乐根目录(欢迎页/设置页);重置浏览态。</summary>
    public void ResetRoot(string musicRoot)
    {
        MusicRoot = musicRoot;
        OnPropertyChanged(nameof(MusicRoot));
        Current = null;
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
