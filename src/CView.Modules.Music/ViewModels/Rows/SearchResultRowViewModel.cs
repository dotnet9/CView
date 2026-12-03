using System.Net.Http;
using Avalonia.Media.Imaging;
using CView.Infrastructure.Caching;
using CView.Infrastructure.Music;
using CView.Modules.Music.Domain.Search;
using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.ViewModels.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.Modules.Music.ViewModels.Rows;

/// <summary>
/// 统一搜歌结果行(原型搜索页 .track):本地曲库与各在线源的结果同列表呈现,
/// 来源列区分「本地曲库 / 源名」;本地行带时长,在线行起播时由播放中心解析直链。
/// </summary>
public sealed partial class SearchResultRowViewModel : ObservableObject
{
    private static readonly HttpClient CoverHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly SemaphoreSlim CoverGate = new(4, 4); // 封面并发上限,防上游限流

    private readonly Action<SearchResultRowViewModel> _play;
    private readonly Action<SearchResultRowViewModel>? _queueNext;

    public SearchResultRowViewModel(NowPlayingItem item, int index, string sourceLabel,
        Action<SearchResultRowViewModel> play,
        (MusicSourceConfig Config, OnlineSong Song)? online = null, long durationMs = 0,
        Action<SearchResultRowViewModel>? queueNext = null)
    {
        Item = item;
        _play = play;
        _queueNext = queueNext;
        SourceLabel = sourceLabel;
        Online = online;
        IsLocal = item.Kind == NowPlayingKinds.Local;
        Number = (index + 1).ToString("00");
        Title = item.Title;
        Artist = item.Artist;
        AlbumText = item.Album == MusicTrackRowViewModel.UnknownAlbum ? string.Empty : item.Album;
        Duration = IsLocal ? MusicTrackRowViewModel.FormatDuration(durationMs) : string.Empty;
        if (online is not null)
        {
            _ = LoadCoverAsync();
        }
    }

    public NowPlayingItem Item { get; }

    /// <summary>本地曲目行(可看专辑/歌手、加歌单;在线行为 false)。</summary>
    public bool IsLocal { get; }

    /// <summary>在线条目的源配置与歌曲引用(封面解析用;本地行 null)。</summary>
    public (MusicSourceConfig Config, OnlineSong Song)? Online { get; }

    /// <summary>本地曲目(本地行非 null;专辑/歌手/歌单动作用)。</summary>
    public MusicTrack? Track { get; init; }

    public string Number { get; }

    public string Title { get; }

    public string Artist { get; }

    public string AlbumText { get; }

    /// <summary>副行「歌手 · 专辑」。</summary>
    public string Subline => AlbumText.Length > 0 ? $"{Artist} · {AlbumText}" : Artist;

    /// <summary>来源列(本地曲库 / 在线源名)。</summary>
    public string SourceLabel { get; }

    /// <summary>时长(本地有;在线未知留空)。</summary>
    public string Duration { get; }

    /// <summary>本地封面缓存路径(在线行 null,封面走懒加载位图)。</summary>
    public string? CoverPath => Item.CoverPath;

    /// <summary>封面位图(在线行懒加载;本地行视图直接读 CoverPath)。</summary>
    [ObservableProperty]
    public partial Bitmap? CoverImage { get; private set; }

    /// <summary>实时过滤后的可见性(原型「输入即过滤」)。</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    /// <summary>正在播放的行(与曲库行同一套高亮)。</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>实时过滤匹配(标题/歌手/专辑,大小写不敏感;空词恒真)。</summary>
    public bool Matches(string keyword) => keyword.Length == 0
        || Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
        || Artist.Contains(keyword, StringComparison.OrdinalIgnoreCase)
        || AlbumText.Contains(keyword, StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private void Play() => _play(this);

    /// <summary>「下一首播放」:插到当前曲目之后,不打断播放。</summary>
    [RelayCommand]
    private void QueueNext() => _queueNext?.Invoke(this);

    private async Task LoadCoverAsync()
    {
        if (Online is not { } online)
        {
            return;
        }

        var (config, song) = online;
        try
        {
            await CoverGate.WaitAsync();
            try
            {
                // 直链与字节都走进程内缓存:同一首歌不重复请求 pic 接口、不重复下载图片。
                var songKey = MusicCacheKeys.CoverUrl(song.SourceId, song.SongId, song.PicId);
                var url = MemoryStore.Shared.Get<string>(songKey);
                if (string.IsNullOrWhiteSpace(url))
                {
                    var provider = MusicSourceProviders.Resolve(config.Kind);
                    url = provider is null ? null : await provider.FetchCoverUrlAsync(config, song, CancellationToken.None);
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

                var bitmap = new Bitmap(new MemoryStream(bytes));
                Avalonia.Threading.Dispatcher.UIThread.Post(() => CoverImage = bitmap);
            }
            finally
            {
                CoverGate.Release();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or TaskCanceledException or ArgumentException or MusicSourceException)
        {
            // 封面拉不到就走 ♪ 占位,不打扰。
        }
    }
}
