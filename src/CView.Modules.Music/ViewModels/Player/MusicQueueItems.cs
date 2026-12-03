
using CView.Infrastructure.Music;

namespace CView.Modules.Music.ViewModels.Player;

/// <summary>库曲目 → 播放队列条目(本地条目的 PlayTarget 是完整路径;封面缺失转 null)。</summary>
public static class MusicQueueItems
{
    public static NowPlayingItem FromTrack(string musicRoot, MusicTrack track) =>
        new(track.Title, track.Artist, track.Album, NowPlayingKinds.Local,
            Path.IsPathRooted(track.FilePath) ? track.FilePath : Path.Combine(musicRoot, track.FilePath),
            CoverPath: NullIfEmpty(track.CoverPath));

    public static IReadOnlyList<NowPlayingItem> FromTracks(string musicRoot, IEnumerable<MusicTrack> tracks) =>
        tracks.Select(t => FromTrack(musicRoot, t)).ToList();

    /// <summary>空白串转 null(封面路径缺失的统一口径)。</summary>
    public static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
