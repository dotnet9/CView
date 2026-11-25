using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Content.Iptv;
using CView.Infrastructure.TV;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>电视直播面板:播放列表 → 频道 → 现在/接下来;播放交给查看器链路。</summary>
public partial class TVViewModel : ObservableObject
{
    private readonly TVDatabase _db;
    private readonly CView.Infrastructure.TV.TvLogoCache _logoCache;
    private readonly System.Net.Http.HttpClient _logoHttp = new();
    private readonly SemaphoreSlim _logoGate = new(4, 4);

    public TVViewModel(TVDatabase database, Func<VideoPlayerSession> playerFactory,
        Action<string, string> playFile)
    {
        _db = database;
        PlayerFactory = playerFactory;
        _playFile = playFile;
        _logoCache = new CView.Infrastructure.TV.TvLogoCache(
            Path.Combine(Path.GetDirectoryName(database.DbPath) ?? ".", "Logos"));
        ReloadPlaylists();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; }

    private readonly Action<string, string> _playFile;

    public ObservableCollection<TVPlaylist> Playlists { get; } = new();

    public ObservableCollection<TVChannel> Channels { get; } = new();

    [ObservableProperty]
    public partial TVPlaylist? SelectedPlaylist { get; set; }

    [ObservableProperty]
    public partial TVChannel? SelectedChannel { get; set; }

    [ObservableProperty]
    public partial IImage? SelectedLogo { get; private set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "导入 M3U 文件或在线地址开始。";

    [ObservableProperty]
    public partial string ImportUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NowLine { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NextLine { get; set; } = string.Empty;

    [ObservableProperty]
    public partial TVProgram? NowProgram { get; set; }

    [ObservableProperty]
    public partial TVProgram? NextProgram { get; set; }

    /// <summary>双击频道请求播放;由视图转成播放会话。</summary>
    public event EventHandler<TVChannel>? PlayRequested;

    partial void OnSelectedPlaylistChanged(TVPlaylist? value)
    {
        Channels.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var channel in _db.GetChannels(value.Id))
        {
            Channels.Add(channel);
        }

        StatusLine = $"{value.Name}:{value.ChannelCount} 个频道";
        SelectedChannel = Channels.FirstOrDefault();
    }

    partial void OnSelectedChannelChanged(TVChannel? value)
    {
        RefreshNowNext();
        SelectedLogo = null;
        if (value?.LogoUrl is { Length: > 0 } url)
        {
            _ = LoadLogoAsync(url);
        }
    }

    /// <summary>台标懒加载:缓存命中读盘,未命中网络取后落缓存;失败静默。</summary>
    public async Task LoadLogoAsync(string url)
    {
        try
        {
            byte[] bytes;
            if (_logoCache.TryGetCached(url, out var cached))
            {
                bytes = await File.ReadAllBytesAsync(cached);
            }
            else
            {
                bytes = await _logoHttp.GetByteArrayAsync(url);
                _logoCache.Write(url, bytes);
            }

            var bitmap = new Bitmap(new MemoryStream(bytes));
            Dispatcher.UIThread.Post(() => SelectedLogo = bitmap);
        }
        catch
        {
            // 台标失败静默,不影响频道功能。
        }
    }

    public async Task ImportFromFileAsync(string path)
    {
        var text = await File.ReadAllTextAsync(path);
        _db.ImportPlaylist(Path.GetFileNameWithoutExtension(path), path, text);
        ReloadPlaylists();
        StatusLine = $"已导入 {Path.GetFileName(path)}";
    }

    [RelayCommand]
    private async Task ImportFromUrlAsync()
    {
        var url = ImportUrl.Trim();
        if (url.Length == 0)
        {
            return;
        }

        StatusLine = "正在下载播放列表…";
        try
        {
            using var http = new HttpClient();
            var text = await http.GetStringAsync(url);
            var name = new Uri(url).Segments[^1].TrimEnd('/');
            _db.ImportPlaylist(name.Length > 0 ? name : url, url, text);
            ReloadPlaylists();
            StatusLine = $"已导入 {name}";
        }
        catch (Exception ex)
        {
            StatusLine = $"导入失败:{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RefreshEpgAsync()
    {
        var playlist = SelectedPlaylist;
        if (playlist?.EpgUrl is not { Length: > 0 } epgUrl)
        {
            StatusLine = "该播放列表没有声明 EPG 地址。";
            return;
        }

        StatusLine = "正在下载节目单…";
        try
        {
            using var http = new HttpClient();
            var xml = await http.GetStreamAsync(epgUrl);
            var channels = _db.GetChannels(playlist.Id);
            var matched = _db.ImportEpg(xml, channels);
            StatusLine = $"节目单挂上 {matched} / {channels.Count} 个频道";
            RefreshNowNext();
        }
        catch (Exception ex)
        {
            StatusLine = $"EPG 失败:{ex.Message}";
        }
    }

    [RelayCommand]
    private void DeletePlaylist()
    {
        if (SelectedPlaylist is null)
        {
            return;
        }

        _db.DeletePlaylist(SelectedPlaylist.Id);
        Channels.Clear();
        ReloadPlaylists();
        StatusLine = "已删除播放列表。";
    }

    [RelayCommand]
    private void Play()
    {
        if (SelectedChannel is { } channel)
        {
            PlayRequested?.Invoke(this, channel);
            _playFile(channel.Name, channel.Url);
        }
    }

    public void RefreshNowNext()
    {
        var channel = SelectedChannel;
        if (channel is null)
        {
            NowLine = string.Empty;
            NextLine = string.Empty;
            NowProgram = null;
            NextProgram = null;
            return;
        }

        var around = _db.GetAround(channel.Id, DateTimeOffset.Now.ToUnixTimeMilliseconds());
        NowProgram = around.Count > 0 ? around[0] : null;
        NextProgram = around.Count > 1 ? around[1] : null;
        NowLine = NowProgram is null
            ? "现在:暂无节目单"
            : $"正在播:{NowProgram.Title} {HHmm(NowProgram.StartMs)}-{HHmm(NowProgram.EndMs)}";
        NextLine = NextProgram is null
            ? string.Empty
            : $"接下来 {HHmm(NextProgram.StartMs)} {NextProgram.Title}";
    }

    /// <summary>回看指定档节目:频道带 catchup-source 模板才可用。</summary>
    [RelayCommand]
    public async Task PlayCatchupNowAsync()
    {
        await PlayCatchupAsync(NowProgram, "回看:正在播档");
    }

    [RelayCommand]
    public async Task PlayCatchupNextAsync()
    {
        await PlayCatchupAsync(NextProgram, "回看:下一档");
    }

    private async Task PlayCatchupAsync(TVProgram? program, string label)
    {
        var channel = SelectedChannel;
        if (channel is null || program is null)
        {
            return;
        }

        var template = channel.CatchUpSource;
        if (string.IsNullOrWhiteSpace(template))
        {
            StatusLine = "该频道未声明回看模板。";
            return;
        }

        var url = CatchupBuilder.Build(template, channel.Url, new CatchupWindow(program.StartMs, program.EndMs));
        if (url is null)
        {
            StatusLine = "回看地址构建失败。";
            return;
        }

        _playFile($"{label} {program.Title}", url);
        StatusLine = $"{label}:{program.Title}";
        await Task.CompletedTask;
    }

    private static string HHmm(long ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("HH:mm");

    private void ReloadPlaylists()
    {
        Playlists.Clear();
        foreach (var playlist in _db.GetPlaylists())
        {
            Playlists.Add(playlist);
        }

        SelectedPlaylist = Playlists.FirstOrDefault();
    }
}
