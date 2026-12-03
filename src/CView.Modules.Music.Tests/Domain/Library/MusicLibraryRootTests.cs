using CView.Modules.Music.Domain.Library;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Player;
using Xunit;

namespace CView.Modules.Music.Tests.Domain.Library;

/// <summary>曲库根值对象:相对/完整路径互转,库曲目映射为播放队列条目。</summary>
public sealed class MusicLibraryRootTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "cview-root-test");

    [Fact]
    public void FullPathOf_CombinesRelativeAndKeepsAbsolute()
    {
        var root = new MusicLibraryRoot(Root);

        Assert.Equal(Path.Combine(Root, "a.mp3"), root.FullPathOf("a.mp3"));

        var absolute = Path.Combine(Path.GetTempPath(), "elsewhere.mp3");
        Assert.Equal(absolute, root.FullPathOf(absolute));
    }

    [Fact]
    public void RelativePathOf_OnlyRelativizesPathsUnderRoot()
    {
        var root = new MusicLibraryRoot(Root);

        Assert.Equal(Path.Combine("sub", "a.mp3"), root.RelativePathOf(Path.Combine(Root, "sub", "a.mp3")));

        var outside = Path.GetPathRoot(Path.GetTempPath()) is { } drive ? Path.Combine(drive, "outside.mp3") : "/outside.mp3";
        Assert.Equal(outside, root.RelativePathOf(outside));
    }

    [Fact]
    public void ItemOf_MapsLocalTrackWithFullPath()
    {
        var root = new MusicLibraryRoot(Root);
        var track = TestSupport.TrackSeed.Create("a.mp3", "歌A", "歌手", "专辑", 180_000);

        var item = root.ItemOf(track);

        Assert.Equal("歌A", item.Title);
        Assert.Equal(NowPlayingKinds.Local, item.Kind);
        Assert.Equal(Path.Combine(Root, "a.mp3"), item.PlayTarget);
        Assert.Equal(2, root.ItemsOf([track, track with { FilePath = "b.mp3" }]).Count);
    }
}
