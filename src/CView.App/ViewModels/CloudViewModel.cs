using System.Collections.ObjectModel;
using CView.Content.Cloud;
using CView.Content.Cinema;
using CView.Infrastructure.Cinema;
using CView.Infrastructure.Cloud;
using CView.Infrastructure.Platform;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>面包屑一条。</summary>
public sealed record CloudCrumb(string Name, string Path);

/// <summary>
/// 网络存储面板:WebDAV 账号管理 + 目录树浏览;视频文件下载到图库缓存后播放。
/// 「扫描网盘影片」把远端视频入库为影院网盘行,海报墙在影院模块「网盘」分类。
/// </summary>
public partial class CloudViewModel : ObservableObject
{
    /// <summary>目录遍历规模上限:目录数与文件数双闸,防呆不限速的账号。</summary>
    private const int MaxDirs = 400, MaxVideos = 4000;

    private readonly CloudDatabase _db;
    private readonly CinemaDatabase _cinema;
    private readonly SettingsStore _settings;
    private readonly string _cacheDir;
    private ICloudFileClient? _client;
    private readonly HttpClient _imageHttp = new();

    public CloudViewModel(CloudDatabase database, string cacheDir,
        Func<VideoPlayerSession> playerFactory,
        CinemaDatabase cinema, SettingsStore settings)
    {
        _db = database;
        _cacheDir = cacheDir;
        _cinema = cinema;
        _settings = settings;
        PlayerFactory = playerFactory;
        ReloadAccounts();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; }

    public ObservableCollection<CloudAccountItemViewModel> Accounts { get; } = new();

    public ObservableCollection<WebDavEntry> Entries { get; } = new();

    public ObservableCollection<CloudCrumb> Breadcrumbs { get; } = new();

    [ObservableProperty]
    public partial CloudAccount? SelectedAccount { get; set; }

    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewUser { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewPass { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrentPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "添加 WebDAV 或 SMB 账号开始(坚果云/Alist/群晖/家庭 NAS)。";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>视频文件请求播放(已下载到本地缓存);由视图转成播放会话。</summary>
    public event EventHandler<(string Title, string LocalFile)>? PlayRequested;

    /// <summary>账号表单(Popover)开合;新增/编辑时打开,保存后收起。</summary>
    [ObservableProperty]
    public partial bool IsFormOpen { get; set; }

    /// <summary>打开空白表单新增账号。</summary>
    [RelayCommand]
    private void NewAccount()
    {
        SelectedAccount = SelectedAccount; // 保持当前选中不动
        NewName = string.Empty;
        NewUrl = string.Empty;
        NewUser = string.Empty;
        NewPass = string.Empty;
        IsFormOpen = true;
    }

    partial void OnSelectedAccountChanged(CloudAccount? value)
    {
        _client?.Dispose();
        _client = null;
        Entries.Clear();
        Breadcrumbs.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var item in Accounts)
        {
            item.IsCurrent = item.Id == value.Id;
        }

        // 库里的坏账号(空地址/非法 URL)不让它拖垮打开图库:提示并跳过。
        if (CView.Infrastructure.Cloud.CloudEndpoint.Validate(value.BaseUrl) is { } reason)
        {
            StatusLine = $"账号「{value.Name}」不可用:{reason};选中它修改地址即可。";
            return;
        }

        _client = CView.Infrastructure.Cloud.CloudEndpoint.CreateClient(
            value.BaseUrl, value.UserName, value.Password,
            token => PersistRotatedToken(value.Id, token));
        CurrentPath = string.Empty;
        Breadcrumbs.Add(new CloudCrumb(value.Name, string.Empty));
        _ = OpenPathAsync(string.Empty);
    }

    /// <summary>阿里云盘 refresh token 轮换后回存(线程安全:回调来自后台线程)。</summary>
    private void PersistRotatedToken(string accountId, string token) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _db.UpdatePassword(accountId, token);
            StatusLine = "阿里云盘令牌已自动轮换并回存。";
        });

    /// <summary>测试连接:对根路径做一次 PROPFIND(连接失败给出可读原因)。</summary>
    [RelayCommand]
    private async Task TestConnectAsync()
    {
        if (string.IsNullOrWhiteSpace(NewUrl))
        {
            StatusLine = "先填服务器地址(https://dav… 或 smb://主机/共享名)。";
            return;
        }

        if (CView.Infrastructure.Cloud.CloudEndpoint.Validate(NewUrl) is { } unusable)
        {
            StatusLine = unusable;
            return;
        }

        IsBusy = true;
        StatusLine = "测试连接中…";
        try
        {
            using var probe = CView.Infrastructure.Cloud.CloudEndpoint.CreateClient(NewUrl, NewUser, NewPass);
            await probe.ListAsync(string.Empty);
            StatusLine = "连接成功,可以保存。";
        }
        catch (Exception ex)
        {
            StatusLine = $"连接失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SaveAccount()
    {
        if (string.IsNullOrWhiteSpace(NewName) || string.IsNullOrWhiteSpace(NewUrl))
        {
            StatusLine = "名称与地址必填。";
            return;
        }

        if (CView.Infrastructure.Cloud.CloudEndpoint.Validate(NewUrl) is { } invalid)
        {
            StatusLine = invalid;
            return;
        }

        if (SelectedAccount is { } editing)
        {
            _db.UpdateAccount(editing.Id, NewName.Trim(), NewUrl.Trim(), NewUser.Trim(), NewPass);
            StatusLine = $"已更新「{NewName}」";
        }
        else
        {
            _db.AddAccount(NewName.Trim(), NewUrl.Trim(), NewUser.Trim(), NewPass);
            StatusLine = $"已添加「{NewName}」";
        }

        IsFormOpen = false;
        ReloadAccounts();
    }

    [RelayCommand]
    private void DeleteAccount()
    {
        if (SelectedAccount is null)
        {
            return;
        }

        _db.DeleteAccount(SelectedAccount.Id);
        StatusLine = "已删除账号。";
        ReloadAccounts();
    }

    /// <summary>开始编辑选中账号(密码留空表示不改)。</summary>
    [RelayCommand]
    private void EditAccount()
    {
        if (SelectedAccount is not { } account)
        {
            return;
        }

        NewName = account.Name;
        NewUrl = account.BaseUrl;
        NewUser = account.UserName;
        NewPass = string.Empty;
        IsFormOpen = true;
    }

    /// <summary>进入目录 / 播放文件。</summary>
    public async Task OpenEntryAsync(WebDavEntry entry)
    {
        if (entry.IsDirectory)
        {
            await OpenPathAsync(NormalizePath(entry.Href));
            return;
        }

        if (!IsVideoFile(entry.DisplayName))
        {
            StatusLine = $"「{entry.DisplayName}」不是视频,暂不支持在线预览。";
            return;
        }

        if (_client is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            Directory.CreateDirectory(_cacheDir);
            var target = Path.Combine(_cacheDir, entry.DisplayName);
            StatusLine = $"缓存中:{entry.DisplayName}({entry.Size / 1024 / 1024} MB)…";
            await _client.DownloadAsync(entry.Href, target);
            StatusLine = $"已缓存 {entry.DisplayName},起播。";
            PlayRequested?.Invoke(this, (entry.DisplayName, target));
        }
        catch (Exception ex)
        {
            StatusLine = $"下载失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenBreadcrumbAsync(object? parameter)
    {
        if (parameter is CloudCrumb crumb)
        {
            await OpenPathAsync(crumb.Path);
        }
    }

    // —— 网盘影片:递归扫描入库 + TMDB 补全 + 海报落盘 ——

    /// <summary>递归走 WebDAV 目录,把视频文件入库为影院网盘行并刮削;海报墙到影院页「网盘」分类看。</summary>
    [RelayCommand]
    public async Task ScanMoviesAsync()
    {
        if (_client is null || SelectedAccount is not { } account)
        {
            StatusLine = "先选择一个网盘账号再扫描影片。";
            return;
        }

        IsBusy = true;
        try
        {
            StatusLine = "递归找影片中…";
            var videos = await WalkVideosAsync();
            if (videos.Count == 0)
            {
                StatusLine = "没找到视频文件;确认目录里有影片再扫。";
                return;
            }

            var movies = new List<CinemaMovie>(videos.Count);
            foreach (var (href, name, size) in videos)
            {
                var parsed = MovieNameParser.Parse(name);
                var path = NormalizePath(href);
                var scheme = CView.Infrastructure.Cloud.CloudEndpoint.KindOf(account.BaseUrl);
                movies.Add(new CinemaMovie(
                    CloudMovieKey.Build(scheme, account.Id, path),
                    parsed.Title,
                    parsed.Year,
                    size,
                    TmdbId: null,
                    PosterPath: null,
                    Overview: null,
                    Rating: null,
                    RuntimeMinutes: null,
                    parsed.IsSeries ? "series" : "movie",
                    parsed.IsSeries ? parsed.Title : null,
                    parsed.Season,
                    parsed.Episode,
                    Source: $"{scheme}:{account.Id}"));
            }

            var inserted = await Task.Run(() => _cinema.UpsertCloudMovies(movies));
            StatusLine = $"入库完成:新 {inserted} / 共 {movies.Count} 项;刮削中…";
            var hit = await ScrapeCloudAsync();
            StatusLine = $"网盘影片就绪:新入库 {inserted},刮削命中 {hit};到影院页选「网盘」看海报墙。";
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
            or System.Net.Sockets.SocketException or TaskCanceledException)
        {
            StatusLine = $"扫描失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>广度优先走目录;目录数/文件数到上限即停(状态行说明截断)。</summary>
    private async Task<List<(string Href, string Name, long Size)>> WalkVideosAsync()
    {
        var videos = new List<(string, string, long)>();
        var queue = new Queue<string>();
        queue.Enqueue(string.Empty);
        var dirs = 0;
        var truncated = false;
        while (queue.Count > 0 && dirs < MaxDirs && videos.Count < MaxVideos)
        {
            var path = queue.Dequeue();
            dirs++;
            IReadOnlyList<WebDavEntry> entries;
            try
            {
                entries = await _client!.ListAsync(path);
            }
            catch (HttpRequestException)
            {
                continue; // 单目录失败不废整轮。
            }

            foreach (var entry in entries)
            {
                if (entry.IsDirectory)
                {
                    queue.Enqueue(NormalizePath(entry.Href));
                }
                else if (IsVideoFile(entry.DisplayName))
                {
                    videos.Add((entry.Href, entry.DisplayName, entry.Size));
                    if (videos.Count >= MaxVideos)
                    {
                        truncated = true;
                        break;
                    }
                }
            }
        }

        if (truncated || queue.Count > 0)
        {
            StatusLine = $"目录规模超出上限({MaxDirs} 目录 / {MaxVideos} 文件),本轮截断。";
        }

        return videos;
    }

    /// <summary>对网盘行做 TMDB 补全:未匹配的搜索取最佳;已匹配的把海报/背景落到本地(离线可用)。</summary>
    private async Task<int> ScrapeCloudAsync()
    {
        var apiKey = _settings.Load().TmdbApiKey;
        if (string.IsNullOrEmpty(apiKey))
        {
            StatusLine = "未设置 TMDB Key,只入库不刮削;到影院页填 Key 后点「TMDB 刮削」。";
            return 0;
        }

        var client = new TmdbClient(apiKey);
        var rows = _cinema.GetAll().Where(m => m.IsCloud).ToList();
        var hit = 0;

        // 未匹配:剧集按系列去重取首行,搜索取最佳写回整系列。
        var seenSeries = new HashSet<string>();
        foreach (var row in rows.Where(m => m.TmdbId is null))
        {
            StatusLine = row.IsSeries ? $"刮削:{row.SeriesTitle ?? row.Title}(网盘剧集)" : $"刮削:{row.Title}(网盘)";
            try
            {
                if (row.IsSeries)
                {
                    var seriesTitle = row.SeriesTitle ?? row.Title;
                    if (!seenSeries.Add(seriesTitle))
                    {
                        continue;
                    }

                    var results = await client.SearchTvAsync(seriesTitle);
                    var best = results.FirstOrDefault();
                    if (best is null)
                    {
                        continue;
                    }

                    var detail = await client.GetTvAsync(best.Id);
                    if (detail is not null)
                    {
                        _cinema.SaveTvMatch(seriesTitle, detail, best.Id);
                        hit++;
                    }
                }
                else
                {
                    var results = await client.SearchMovieAsync(row.Title, row.Year);
                    var best = results.FirstOrDefault();
                    if (best is null)
                    {
                        continue;
                    }

                    var detail = await client.GetMovieAsync(best.Id);
                    if (detail is not null)
                    {
                        _cinema.SaveMatch(row.FilePath, detail, best.Id);
                        hit++;
                    }
                }
            }
            catch (Exception)
            {
                // 单项失败不中断;下一轮扫描会再补。
            }
        }

        // 海报/背景落盘:URL 换本地路径,离线亮海报;剧集按系列刷全部行。
        var artRows = rows.Where(m => m.TmdbId is not null
            && m.PosterPath is { Length: > 0 } && m.PosterPath.StartsWith("http", StringComparison.Ordinal));
        var artSeen = new HashSet<string>();
        foreach (var row in artRows)
        {
            var key = row.IsSeries ? row.SeriesTitle ?? row.Title : row.FilePath;
            if (!artSeen.Add(key))
            {
                continue;
            }

            try
            {
                var poster = await CacheImageAsync(row.PosterPath!, $"poster-{row.TmdbId}.jpg");
                var backdrop = await CacheImageAsync(row.BackdropPath, $"backdrop-{row.TmdbId}.jpg");
                if (poster is not null || backdrop is not null)
                {
                    _cinema.SetPosterLocal(key, poster, backdrop, row.IsSeries);
                }
            }
            catch (Exception)
            {
                // 图片失败不影响元数据。
            }
        }

        return hit;
    }

    /// <summary>下载图片到 CloudCache/Posters;失败返回 null。</summary>
    private async Task<string?> CacheImageAsync(string? url, string fileName)
    {
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        var dir = Path.Combine(_cacheDir, "Posters");
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, fileName);
        if (File.Exists(target))
        {
            return target;
        }

        var bytes = await _imageHttp.GetByteArrayAsync(url);
        if (bytes.Length == 0)
        {
            return null;
        }

        await File.WriteAllBytesAsync(target, bytes);
        return target;
    }

    [RelayCommand]
    private Task GoUpAsync()
    {
        var path = CurrentPath.TrimEnd('/');
        var index = path.LastIndexOf('/');
        var parent = index <= 0 ? string.Empty : path[..index];
        return OpenPathAsync(parent);
    }

    [RelayCommand]
    private Task RefreshAsync() => OpenPathAsync(CurrentPath);

    /// <summary>列目录并回填面包屑。</summary>
    private async Task OpenPathAsync(string path)
    {
        if (_client is null || SelectedAccount is null)
        {
            return;
        }

        IsBusy = true;
        StatusLine = $"打开 {SelectedAccount.Name}/{path} …";
        try
        {
            var entries = await _client.ListAsync(path);
            Entries.Clear();
            foreach (var entry in entries
                         .OrderByDescending(e => e.IsDirectory)
                         .ThenBy(e => e.DisplayName, StringComparer.CurrentCulture))
            {
                Entries.Add(entry);
            }

            CurrentPath = path;
            RebuildBreadcrumbs(path);
            var dirs = entries.Count(e => e.IsDirectory);
            StatusLine = $"{entries.Count} 项({dirs} 个文件夹)";
        }
        catch (Exception ex)
        {
            StatusLine = $"列目录失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RebuildBreadcrumbs(string path)
    {
        Breadcrumbs.Clear();
        Breadcrumbs.Add(new CloudCrumb(SelectedAccount!.Name, string.Empty));
        var accumulated = string.Empty;
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            accumulated += segment + "/";
            Breadcrumbs.Add(new CloudCrumb(segment, accumulated));
        }
    }

    private void ReloadAccounts()
    {
        var selectedId = SelectedAccount?.Id;
        Accounts.Clear();
        foreach (var account in _db.GetAccounts())
        {
            var item = new CloudAccountItemViewModel(account)
            {
                IsCurrent = account.Id == selectedId,
            };
            Accounts.Add(item);
        }

        // 选中保持:之前选中的还在就沿用,否则选第一个可用的(坏账号也能选中看提示)。
        SelectedAccount = _db.GetAccounts().FirstOrDefault(a => a.Id == selectedId)
            ?? _db.GetAccounts().FirstOrDefault();
    }

    /// <summary>点选账号列表行。</summary>
    public void SelectAccount(CloudAccountItemViewModel? item)
    {
        SelectedAccount = item?.Account;
    }

    /// <summary>PROPFIND 返回的 href 已带尾斜杠;统一成「段/段/」形态。</summary>
    private static string NormalizePath(string href)
    {
        var prefix = "http";
        var index = href.IndexOf("://", StringComparison.Ordinal);
        if (index >= 0)
        {
            // 去掉协议与主机,只留路径。
            var pathStart = href.IndexOf('/', index + 3);
            href = pathStart < 0 ? string.Empty : href[pathStart..];
            prefix = string.Empty;
        }

        return Uri.UnescapeDataString(href).TrimStart('/');
    }

    private static bool IsVideoFile(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return extension is ".mp4" or ".mkv" or ".avi" or ".mov" or ".m4v" or ".webm" or ".wmv" or ".ts";
    }
}
