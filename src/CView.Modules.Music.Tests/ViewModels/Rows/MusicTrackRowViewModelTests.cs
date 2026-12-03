using CView.Infrastructure.Music;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Rows;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Rows;

/// <summary>曲目行的纯展示逻辑:相对时间桶、时长格式、副行与收藏字形。</summary>
public sealed class MusicTrackRowViewModelTests
{
    private static MusicTrackRowViewModel NewRow(MusicTrack track) =>
        new(track, static _ => { }, static (_, _) => { });

    [Fact]
    public void FormatLastPlayed_RelativeBuckets()
    {
        var now = new DateTime(2026, 12, 3, 20, 0, 0);
        var offset = TimeZoneInfo.Local.GetUtcOffset(now.Date);
        static long Unix(DateTime local, TimeSpan offset) => new DateTimeOffset(local, offset).ToUnixTimeSeconds();

        Assert.StartsWith("Localization.CView_Music.Summary.LastToday",
            MusicTrackRowViewModel.FormatLastPlayed(Unix(now.Date.AddHours(14).AddMinutes(5), offset), now));
        Assert.StartsWith("Localization.CView_Music.Summary.LastYesterday",
            MusicTrackRowViewModel.FormatLastPlayed(Unix(now.Date.AddDays(-1).AddHours(23).AddMinutes(58), offset), now));
        Assert.StartsWith("Localization.CView_Music.Summary.LastDays",
            MusicTrackRowViewModel.FormatLastPlayed(Unix(now.Date.AddDays(-3).AddHours(9), offset), now));
        Assert.Equal(string.Empty, MusicTrackRowViewModel.FormatLastPlayed(0));
    }

    [Theory]
    [InlineData(0, "--:--")]
    [InlineData(-5, "--:--")]
    [InlineData(180_000, "03:00")]
    [InlineData(3_661_000, "61:01")]
    public void FormatDuration_CoversEmptyAndLongTracks(long ms, string expected)
    {
        Assert.Equal(expected, MusicTrackRowViewModel.FormatDuration(ms));
    }

    [Fact]
    public void Subline_JoinsArtistAndAlbum_HidingUnknownAlbum()
    {
        var known = NewRow(TrackSeed.Create("a.mp3", "歌A", "歌手", "专辑"));
        var unknown = NewRow(TrackSeed.Create("b.mp3", "歌B", "歌手", MusicTrackRowViewModel.UnknownAlbum));

        Assert.Equal("歌手 · 专辑", known.Subline);
        Assert.Equal("歌手", unknown.Subline);
        Assert.Equal(string.Empty, unknown.AlbumText);
        Assert.Equal("03:00", known.Duration);
        Assert.Equal("♡", known.FavoriteGlyph);
    }

    [Fact]
    public void Row_WithoutActions_HasNoLibraryMenu()
    {
        var row = NewRow(TrackSeed.Create("a.mp3", "歌A", "歌手", "专辑"));

        Assert.False(row.HasActions);
        Assert.False(row.CanEditPlaylist);
        Assert.Empty(row.PlaylistChoices);
    }
}
