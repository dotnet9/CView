using CView.Infrastructure.Music;
using CView.Modules.Music.Application.Search;
using CView.Modules.Music.Domain.Library;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Pages.Search;
using CView.Modules.Music.ViewModels.Player;
using CView.Modules.Music.ViewModels.Rows;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Pages.Search;

/// <summary>搜歌结果 → 结果行:本地行在前(带时长、带曲目),其后按源顺序接在线行;失败 / 超时的源没有行。</summary>
public sealed class SearchResultRowsTests : IDisposable
{
    private readonly MusicTestLibrary _lib = new();

    public SearchResultRowsTests() => _lib.SeedThreeTracks();

    public void Dispose() => _lib.Dispose();

    private static readonly MusicSource Unreachable =
        new(7, "GD", "http://127.0.0.1:9/api.php", 0, "gdmusic");

    [Fact]
    public void Build_PutsLocalRowsFirst_ThenOnlineRowsPerSource_SkippingFailedSources()
    {
        var local = _lib.Service<ITrackLibrary>().Search("歌", 50);
        var failed = new MusicSource(8, "API", "http://127.0.0.1:9", 0, "musicapi");
        var outcome = new SongSearchResult(local,
        [
            new SourceAnswer(Unreachable, [new OnlineSong("netease", "1", "1u", "晴天", "周杰伦", "叶惠美")], string.Empty),
            new SourceAnswer(failed, null, "连接超时"),
        ]);

        var rows = SearchResultRows.Build(outcome, _lib.Service<MusicLibraryRoot>(), _ => { }, _ => { }).ToList();

        Assert.Equal(4, rows.Count);
        Assert.Equal(["01", "02", "03", "04"], rows.Select(r => r.Number).ToList());
        Assert.All(rows.Take(3), row =>
        {
            Assert.True(row.IsLocal);
            Assert.NotNull(row.Track);
            Assert.Null(row.Online);
            Assert.NotEqual(string.Empty, row.Duration);
            Assert.Equal(Tr.R(Lang.Category.LocalLibrary), row.SourceLabel);
        });

        var online = rows[3];
        Assert.False(online.IsLocal);
        Assert.Null(online.Track);
        Assert.Equal("GD", online.SourceLabel);
        Assert.Equal("晴天", online.Title);
        Assert.Equal("周杰伦 · 叶惠美", online.Subline);
        Assert.Equal(NowPlayingKinds.Online, online.Item.Kind);
        Assert.Equal("http://127.0.0.1:9/api.php", online.Online!.Value.Config.Url);
        Assert.Equal("1", online.Online.Value.Song.SongId);
    }

    [Fact]
    public void Build_WiresPlayAndQueueNextBackToTheRow()
    {
        var played = new List<SearchResultRowViewModel>();
        var queued = new List<SearchResultRowViewModel>();
        var outcome = new SongSearchResult([], [new SourceAnswer(Unreachable,
            [new OnlineSong("netease", "1", "1u", "晴天", "周杰伦", "叶惠美")], string.Empty)]);

        var row = Assert.Single(SearchResultRows.Build(outcome, _lib.Service<MusicLibraryRoot>(), played.Add, queued.Add));

        row.PlayCommand.Execute(null);
        row.QueueNextCommand.Execute(null);

        Assert.Equal([row], played);
        Assert.Equal([row], queued);
    }
}
