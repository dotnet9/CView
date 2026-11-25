using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Content.Cinema;
using CView.Infrastructure.Cinema;
using CView.Infrastructure.Platform;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>影院面板:扫描本地影片 → TMDB 补全 → 海报墙浏览与播放。</summary>
public partial class CinemaViewModel : ObservableObject
{
    private readonly CinemaDatabase _db;
    private readonly SettingsStore _settings;
    private readonly CView.Infrastructure.Playback.PlaybackProgressStore _playback;
    private readonly HttpClient _http = new();
    private readonly SemaphoreSlim _posterGate = new(4, 4);
    private readonly Action<string, string> _playFile;

    public CinemaViewModel(CinemaDatabase database, SettingsStore settings,
        Func<VideoPlayerSession> playerFactory,
        CView.Infrastructure.Playback.PlaybackProgressStore playback,
        Action<string, string> playFile)
    {
        _db = database;
        _settings = settings;
        _playback = playback;
        PlayerFactory = playerFactory;
        _playFile = playFile;
        Reload();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; }

    public CView.Infrastructure.Playback.PlaybackProgressStore Playback => _playback;

    public ObservableCollection<CinemaMovie> Movies { get; } = new();

    [ObservableProperty]
    public partial CinemaMovie? Selected { get; set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "选择影片文件夹建立影院。";

    [ObservableProperty]
    public partial string TmdbApiKey { get; set; } = string.Empty;

    /// <summary>双击请求播放;由窗口转成播放会话。</summary>
    public event EventHandler<CinemaMovie>? PlayRequested;

    /// <summary>扫描根目录;外壳「重新扫描影院」复用。</summary>
    public string? MoviesRoot { get; private set; }

    public async Task ScanFolderAsync(string folder)
    {
        MoviesRoot = folder;
        StatusLine = "扫描影片中…";
        var count = await Task.Run(() => _db.ImportFolder(folder));
        Reload();
        StatusLine = $"新入库 {count} 部,共 {_db.GetAll().Count} 部";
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
        StatusLine = $"刮削中:待补 {pending.Count} 部…";
        var hit = 0;
        foreach (var movie in pending)
        {
            StatusLine = $"刮削中:{movie.Title}";
            try
            {
                var results = await client.SearchMovieAsync(movie.Title, movie.Year);
                var best = results.FirstOrDefault();
                if (best is null)
                {
                    continue;
                }

                var detail = await client.GetMovieAsync(best.Id);
                if (detail is not null)
                {
                    _db.SaveMatch(movie.FilePath, detail, best.Id);
                    hit++;
                }
            }
            catch (Exception)
            {
                // 单部失败不中断整轮;状态行最后统一汇报。
            }
        }

        Reload();
        StatusLine = $"刮削完成:命中 {hit} / {pending.Count} 部";
    }

    [RelayCommand]
    private void Play()
    {
        if (Selected is { } movie)
        {
            PlayRequested?.Invoke(this, movie);
            _playFile(movie.Title, movie.FilePath);
        }
    }

    /// <summary>海报懒加载:网络拉取 → 位图回 UI 线程。</summary>
    public void LoadPosterAsync(CinemaMovie movie, Action<Bitmap?> done)
    {
        var url = movie.PosterPath;
        if (string.IsNullOrEmpty(url))
        {
            done(null);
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
                    return (Bitmap?)new Bitmap(new MemoryStream(bytes));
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
            if (bitmap is not null)
            {
                Dispatcher.UIThread.Post(() => done(bitmap));
            }
        });
    }

    public void Reload()
    {
        Movies.Clear();
        foreach (var movie in _db.GetAll())
        {
            Movies.Add(movie);
        }

        TmdbApiKey = _settings.Load().TmdbApiKey ?? string.Empty;
    }
}
