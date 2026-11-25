using System.Collections.ObjectModel;
using CView.Infrastructure.TV;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>电视直播面板:播放列表 → 频道 → 现在/接下来;播放交给查看器链路。</summary>
public partial class TVViewModel : ObservableObject
{
    private readonly TVDatabase _db;

    public TVViewModel(TVDatabase database, Func<VideoPlayerSession> playerFactory,
        Action<string, string> playFile)
    {
        _db = database;
        PlayerFactory = playerFactory;
        _playFile = playFile;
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
    public partial string StatusLine { get; set; } = "导入 M3U 文件或在线地址开始。";

    [ObservableProperty]
    public partial string ImportUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NowLine { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NextLine { get; set; } = string.Empty;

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
    }

    partial void OnSelectedChannelChanged(TVChannel? value) => RefreshNowNext();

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
            return;
        }

        var around = _db.GetAround(channel.Id, DateTimeOffset.Now.ToUnixTimeMilliseconds());
        NowLine = around.Count > 0 ? $"正在播:{around[0].Title}" : "现在:暂无节目单";
        NextLine = around.Count > 1
            ? $"接下来 {HHmm(around[1].StartMs)} {around[1].Title}"
            : string.Empty;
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
