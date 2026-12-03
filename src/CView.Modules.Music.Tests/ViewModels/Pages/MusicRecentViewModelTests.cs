using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Pages;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Pages;

/// <summary>最近播放页:排序档(策略)、近 7 天摘要、可展开的播放明细(M111)。</summary>
public sealed class MusicRecentViewModelTests : IDisposable
{
    private readonly MusicTestLibrary _lib = new();

    public MusicRecentViewModelTests() => _lib.SeedThreeTracks();

    public void Dispose() => _lib.Dispose();

    [Fact]
    public void RecentEmpty_WhenNothingPlayed()
    {
        using var silent = new MusicTestLibrary();
        silent.Database.UpsertTracks([TrackSeed.Create("a.mp3", "歌A", "歌手", "专辑")]);

        silent.Page.Category = MusicPageState.Recent;

        Assert.True(silent.Recent.Tracks.IsEmpty);
        Assert.Equal(string.Empty, silent.Recent.Summary);
    }

    [Fact]
    public void Load_ListsPlayedTracksWithSummary()
    {
        _lib.Page.Category = MusicPageState.Recent;

        Assert.True(_lib.Page.ShowRecent);
        Assert.Equal(2, _lib.Recent.TrackCount);
        Assert.Equal(["a.mp3", "c.mp3"], _lib.Recent.Tracks.Rows.Select(r => r.Track.FilePath).Order().ToList());
        Assert.StartsWith("Localization.CView_Music.Summary.RecentSummaryFormat", _lib.Recent.Summary);
    }

    [Fact]
    public void SortCycle_PublishesReload_AndReordersRows()
    {
        _lib.Page.Category = MusicPageState.Recent;
        Assert.StartsWith("Localization.CView_Music.Recent.SortByRecent", _lib.Recent.SortLabel);

        _lib.Database.BumpPlay("b.mp3");
        _lib.Database.BumpPlay("b.mp3");
        _lib.Recent.CycleSortCommand.Execute(null); // 1 = 按播放次数

        Assert.Equal(1, _lib.Recent.Sort);
        Assert.StartsWith("Localization.CView_Music.Recent.SortByPlays", _lib.Recent.SortLabel);
        Assert.Equal("b.mp3", _lib.Recent.Tracks.Rows[0].Track.FilePath);
        Assert.Equal(3, _lib.Recent.TrackCount);

        _lib.Recent.CycleSortCommand.Execute(null); // 2 = 按歌名
        Assert.Equal(["a.mp3", "b.mp3", "c.mp3"], _lib.Recent.Tracks.Rows.Select(r => r.Track.FilePath).ToList());

        _lib.Recent.CycleSortCommand.Execute(null); // 回到按最近播放
        Assert.Equal(0, _lib.Recent.Sort);
    }

    [Fact]
    public void HistoryDetails_Toggle_FillsFromHistoryNewestFirst()
    {
        _lib.Page.Category = MusicPageState.Recent;
        Assert.False(_lib.Recent.ShowHistoryDetails);

        _lib.Recent.ToggleHistoryDetailsCommand.Execute(null);

        Assert.True(_lib.Recent.ShowHistoryDetails);
        Assert.Equal(2, _lib.Recent.HistoryDetails.Count); // 两次播放两条明细
        Assert.Equal("歌C", _lib.Recent.HistoryDetails[0].Title); // 最新在前
        Assert.NotEqual(string.Empty, _lib.Recent.HistoryDetails[0].PlayedText);

        _lib.Recent.ToggleHistoryDetailsCommand.Execute(null);
        Assert.False(_lib.Recent.ShowHistoryDetails);
    }

    [Fact]
    public void HistoryDetails_UnknownTrack_FallsBackToFileName()
    {
        _lib.Page.Category = MusicPageState.Recent;
        _lib.Database.BumpPlay("moved-away.mp3");

        _lib.Recent.ToggleHistoryDetailsCommand.Execute(null);

        var row = Assert.Single(_lib.Recent.HistoryDetails, d => d.Title == "moved-away");
        Assert.Equal(string.Empty, row.Artist);
    }

    [Fact]
    public void LeavingAndReentering_CollapsesHistory()
    {
        _lib.Page.Category = MusicPageState.Recent;
        _lib.Recent.ToggleHistoryDetailsCommand.Execute(null);
        Assert.True(_lib.Recent.ShowHistoryDetails);

        _lib.Page.Category = MusicPageState.Library;
        _lib.Page.Category = MusicPageState.Recent;

        Assert.False(_lib.Recent.ShowHistoryDetails);
    }
}
