using CView.Infrastructure.Music;

using Xunit;

namespace CView.Infrastructure.Tests;

/// <summary>歌单 CRUD:建/删/重命名、加歌幂等与顺序、移歌、级联清理、封面聚合。</summary>
public sealed class MusicPlaylistTests : IDisposable
{
    private readonly string _path;
    private readonly MusicDatabase _db;

    public MusicPlaylistTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"cview-playlist-{Guid.NewGuid():N}.db");
        _db = new MusicDatabase(_path);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
        catch (IOException)
        {
        }
    }

    private void SeedTracks()
    {
        _db.UpsertTracks(
        [
            new("a.mp3", "歌A", "歌手", "专辑", "歌手", "", null, null, 180_000, 1, 0),
            new("b.mp3", "歌B", "歌手", "专辑", "歌手", "", null, null, 180_000, 1, 0),
            new("c.mp3", "歌C", "歌手", "专辑", "歌手", "", null, null, 180_000, 1, 0, CoverPath: @"E:\c\cc.jpg"),
        ]);
    }

    [Fact]
    public void Create_Rename_Delete_RoundTrip()
    {
        var created = _db.CreatePlaylist("我的最爱");
        Assert.Equal("我的最爱", created.Name);

        _db.RenamePlaylist(created.Id, "改名后");
        var renamed = _db.GetPlaylists().Single();
        Assert.Equal("改名后", renamed.Name);

        Assert.Equal(1, _db.DeletePlaylist(created.Id));
        Assert.Empty(_db.GetPlaylists());
    }

    [Fact]
    public void AddTracks_IdempotentAndOrdered()
    {
        SeedTracks();
        var playlist = _db.CreatePlaylist("顺序单");
        _db.AddTracksToPlaylist(playlist.Id, ["b.mp3", "a.mp3"]);
        _db.AddTracksToPlaylist(playlist.Id, ["a.mp3"]); // 重复加入:幂等不重复

        Assert.Equal(2, _db.GetPlaylistTracks(playlist.Id).Count);
        Assert.Equal(["b.mp3", "a.mp3"], _db.GetPlaylistTracks(playlist.Id).Select(t => t.FilePath));

        _db.AddTracksToPlaylist(playlist.Id, ["c.mp3"]); // 追加到尾部
        Assert.Equal("c.mp3", _db.GetPlaylistTracks(playlist.Id).Last().FilePath);
    }

    [Fact]
    public void RemoveTrack_FromPlaylist()
    {
        SeedTracks();
        var playlist = _db.CreatePlaylist("单");
        _db.AddTracksToPlaylist(playlist.Id, ["a.mp3", "b.mp3"]);

        _db.RemoveTrackFromPlaylist(playlist.Id, "a.mp3");
        Assert.Equal(["b.mp3"], _db.GetPlaylistTracks(playlist.Id).Select(t => t.FilePath));
    }

    [Fact]
    public void DeletePlaylist_CascadesMembership()
    {
        SeedTracks();
        var playlist = _db.CreatePlaylist("将删");
        _db.AddTracksToPlaylist(playlist.Id, ["a.mp3"]);

        _db.DeletePlaylist(playlist.Id);
        Assert.Empty(_db.GetPlaylists());
        // 新建同 id 不会复活旧收录(AUTOINCREMENT 不复用 id;即便复用,关联已物理删除)。
        var fresh = _db.CreatePlaylist("新单");
        Assert.Empty(_db.GetPlaylistTracks(fresh.Id));
    }

    [Fact]
    public void GetPlaylists_AggregatesCountAndCover()
    {
        SeedTracks();
        var withCover = _db.CreatePlaylist("有封面");
        _db.AddTracksToPlaylist(withCover.Id, ["a.mp3", "c.mp3"]);
        var empty = _db.CreatePlaylist("空歌单");

        var playlists = _db.GetPlaylists();
        Assert.Equal(2, playlists.Count);
        Assert.Equal(2, playlists.Single(p => p.Id == withCover.Id).TrackCount);
        Assert.EndsWith("cc.jpg", playlists.Single(p => p.Id == withCover.Id).CoverPath);
        Assert.Equal(0, playlists.Single(p => p.Id == empty.Id).TrackCount);
        Assert.Equal(string.Empty, playlists.Single(p => p.Id == empty.Id).CoverPath);
    }
}
