using CView.Infrastructure.Music;
using CView.Infrastructure.Playback;
using CView.Infrastructure.Platform;
using CView.Modules.Music.ViewModels;

using Xunit;

namespace CView.Modules.Music.Tests;

/// <summary>音乐馆首页(M91)与电台源芯片:统计/最近在听/精选聚合,源芯片与 SelectedSource 同步。</summary>
public sealed class MusicHomeViewModelTests : IDisposable
{
    private readonly string _dir;
    private readonly string _settingsPath;
    private readonly MusicDatabase _db;
    private readonly PlaybackProgressStore _playback;
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly MusicViewModel _vm;

    public MusicHomeViewModelTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"cview-musichome-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
        _db = new MusicDatabase(Path.Combine(_dir, "library.db"));
        _playback = new PlaybackProgressStore(Path.Combine(_dir, "playback.db"));
        _settingsPath = Path.Combine(_dir, "settings.json");
        _nowPlaying = new NowPlayingViewModel((() => null!),
            new SettingsStore(_settingsPath), _playback);
        _vm = new MusicViewModel(_db, _dir, new SettingsStore(_settingsPath), _nowPlaying);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private void SeedTracks()
    {
        _db.UpsertTracks(
        [
            new("a.mp3", "歌A", "歌手一", "专辑一", "歌手一", "", null, null, 180_000, 100, 0),
            new("b.mp3", "歌B", "歌手一", "专辑一", "歌手一", "", null, null, 200_000, 200, 0),
            new("c.mp3", "歌C", "歌手二", "专辑二", "歌手二", "", null, null, 190_000, 300, 0),
        ]);
        _db.BumpPlay("a.mp3");
        _db.BumpPlay("c.mp3");
    }

    private void SeedStationSources()
    {
        var a = _db.AddSource("源A", "http://a.example/list.m3u");
        _db.AddSource("源B", "http://b.example/list.m3u");
        _db.UpsertStations([("Jazz FM", "http://jazz.example/stream", "jazz", a.Id)]);
    }

    [Fact]
    public void Constructor_LandsOnHome()
    {
        Assert.Equal(MusicViewModel.CategoryHome, _vm.Category);
        Assert.True(_vm.ShowHome);
    }

    [Fact]
    public async Task Home_FillsStatsRecentAndAlbums()
    {
        SeedTracks();

        _vm.Category = MusicViewModel.CategoryHome; // 默认即 home:同值赋值不触发重载
        await _vm.ReloadAsync();

        Assert.True(_vm.ShowHome);
        Assert.False(_vm.ShowHomeEmpty);
        Assert.Equal(3, _vm.HomeStats.Tracks);
        Assert.Equal(2, _vm.HomeStats.Albums);
        Assert.Equal(2, _vm.HomeStats.Artists);
        Assert.Equal(600, _vm.HomeStats.TotalBytes);
        Assert.Equal(2, _vm.HomeRecent.Count); // 只统计播过的(BumpPlay 过 a/c)
        Assert.Equal(2, _vm.HomeAlbums.Count); // 专辑一(2 首)在前
        Assert.Equal("专辑一", _vm.HomeAlbums[0].Album);
    }

    [Fact]
    public void Home_EmptyLibrary_ShowsEmptyState()
    {
        _vm.Category = MusicViewModel.CategoryHome;

        Assert.True(_vm.ShowHomeEmpty);
        Assert.Empty(_vm.HomeRecent);
    }

    [Fact]
    public void RecentEmpty_ShowsWhenNothingPlayed()
    {
        // 入库但未播放(SeedTracks 带 BumpPlay,最近播放会有记录,不能用它)
        _db.UpsertTracks(
        [
            new("a.mp3", "歌A", "歌手一", "专辑一", "歌手一", "", null, null, 180_000, 100, 0),
        ]);

        _vm.Category = MusicViewModel.CategoryRecent;

        Assert.True(_vm.ShowRecent);
        Assert.True(_vm.ShowRecentEmpty);
    }

    [Fact]
    public void SourceChips_FillOnRadio_AndStayInSyncWithSelectedSource()
    {
        SeedStationSources();

        _vm.Category = MusicViewModel.CategoryRadio;

        Assert.Equal(3, _vm.SourceChips.Count); // 全部电台 + 源A + 源B
        Assert.True(_vm.SourceChips.Single(c => c.Key == "all").IsCurrent);

        _vm.SelectSourceChipCommand.Execute(_vm.SourceChips.Single(c => c.Name == "源A").Key);

        Assert.Equal("源A", _vm.SelectedSource?.Source.Name);
        Assert.True(_vm.SourceChips.Single(c => c.Name == "源A").IsCurrent);
        Assert.False(_vm.SourceChips.Single(c => c.Key == "all").IsCurrent);

        _vm.SelectSourceChipCommand.Execute("all");

        Assert.Null(_vm.SelectedSource);
        Assert.True(_vm.SourceChips.Single(c => c.Key == "all").IsCurrent);
    }

    [Fact]
    public async Task RenamePlaylist_UpdatesDbAndHeader()
    {
        var created = _db.CreatePlaylist("旧名");
        _vm.Category = $"playlist:{created.Id}";

        Assert.Equal("旧名", _vm.ContextTitle);
        await _vm.RenameCurrentPlaylistAsync("新名");

        Assert.Equal("新名", _db.GetPlaylists()[0].Name);
        Assert.Equal("新名", _vm.ContextTitle); // 头图卡即时跟随
    }

    [Fact]
    public void FormatLastPlayed_RelativeBuckets()
    {
        var now = new DateTime(2026, 12, 3, 20, 0, 0);
        var offset = TimeZoneInfo.Local.GetUtcOffset(now.Date);
        static long Unix(DateTime local, TimeSpan offset) =>
            new DateTimeOffset(local, offset).ToUnixTimeSeconds();

        // 方法归属行 VM(MusicTrackRowViewModel):副行由行渲染。
        var sameDay = MusicTrackRowViewModel.FormatLastPlayed(Unix(now.Date.AddHours(14).AddMinutes(5), offset), now);
        Assert.StartsWith("Localization.CView_Music.Summary.LastToday", sameDay); // 测试态返回键名前缀

        var yesterday = MusicTrackRowViewModel.FormatLastPlayed(
            Unix(now.Date.AddDays(-1).AddHours(23).AddMinutes(58), offset), now);
        Assert.StartsWith("Localization.CView_Music.Summary.LastYesterday", yesterday);

        var older = MusicTrackRowViewModel.FormatLastPlayed(
            Unix(now.Date.AddDays(-3).AddHours(9), offset), now);
        Assert.StartsWith("Localization.CView_Music.Summary.LastDays", older);

        Assert.Equal(string.Empty, MusicTrackRowViewModel.FormatLastPlayed(0));
    }

    [Fact]
    public void FirstSearchKind_FindsSearchKindSource_OrEmpty()
    {
        Assert.Null(_vm.FirstSearchKindSourceId()); // 只有站点源

        _db.AddSource("GD", "http://gd.example/api.php", "gdmusic");

        Assert.NotNull(_vm.FirstSearchKindSourceId());
    }
}

/// <summary>歌单导入 M3U(M108):只收库内文件,总条目照报。</summary>
public sealed class PlaylistImportTests : IDisposable
{
    private readonly string _dir;
    private readonly MusicDatabase _db;
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly MusicViewModel _vm;

    public PlaylistImportTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"cview-m3uimport-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
        _db = new MusicDatabase(Path.Combine(_dir, "library.db"));
        _db.UpsertTracks(
        [
            new("a.mp3", "歌A", "歌手", "专辑", "歌手", "", null, null, 180_000, 1, 0),
            new("b.mp3", "歌B", "歌手", "专辑", "歌手", "", null, null, 200_000, 1, 0),
            new("c.mp3", "歌C", "歌手", "专辑", "歌手", "", null, null, 190_000, 1, 0),
        ]);
        _nowPlaying = new NowPlayingViewModel((() => null!),
            new SettingsStore(Path.Combine(_dir, "settings.json")),
            new PlaybackProgressStore(Path.Combine(_dir, "playback.db")));
        _vm = new MusicViewModel(_db, _dir,
            new SettingsStore(Path.Combine(_dir, "settings.json")), _nowPlaying);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }
    [Fact]
    public async Task Import_KeepsLibraryTracksOnly_AndReportsTotal()
    {
        // 曲目已在构造函数种子入库(类自持 harness,不再继承)

        var message = await _vm.ImportPlaylistFromM3UAsync("导入歌单",
            ["a.mp3", "E:/outside/x.mp3", "http://stream.example/live"]);

        Assert.StartsWith("Localization.CView_Music.Status.ImportDoneFormat", message); // 状态行由视图层落(被 Reload 覆盖是正常链路)
        Assert.Contains("Localization", message); // 测试态键名前缀
        var playlist = _db.GetPlaylists().Single(p => p.Name == "导入歌单");
        Assert.Equal(["a.mp3"], _db.GetPlaylistTracks(playlist.Id).Select(t => t.FilePath).ToList());
    }

    [Fact]
    public async Task Import_EmptyName_GivesHint()
    {
        var message = await _vm.ImportPlaylistFromM3UAsync("  ", ["a.mp3"]);
        Assert.NotEqual(string.Empty, message);
        Assert.Empty(_db.GetPlaylists());
    }
}

/// <summary>近 7 天明细展开(M111):取数映射行,开关往返。</summary>
public sealed class HistoryDetailTests : IDisposable
{
    private readonly string _dir;
    private readonly MusicDatabase _db;
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly MusicViewModel _vm;

    public HistoryDetailTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"cview-hdetail-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
        _db = new MusicDatabase(Path.Combine(_dir, "library.db"));
        _db.UpsertTracks(
        [
            new("a.mp3", "歌A", "歌手一", "专辑一", "歌手一", "", null, null, 180_000, 1, 0),
            new("c.mp3", "歌C", "歌手二", "专辑二", "歌手二", "", null, null, 190_000, 1, 0),
        ]);
        _nowPlaying = new NowPlayingViewModel((() => null!),
            new SettingsStore(Path.Combine(_dir, "settings.json")),
            new PlaybackProgressStore(Path.Combine(_dir, "playback.db")));
        _vm = new MusicViewModel(_db, _dir,
            new SettingsStore(Path.Combine(_dir, "settings.json")), _nowPlaying);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Toggle_FillsDetailsFromHistory()
    {
        _db.BumpPlay("a.mp3");
        _db.BumpPlay("c.mp3");
        _vm.Category = MusicViewModel.CategoryRecent;
        await _vm.ReloadAsync();

        Assert.True(_vm.ShowHistoryDetails == false);
        _vm.ToggleHistoryDetailsCommand.Execute(null);

        Assert.True(_vm.ShowHistoryDetails);
        Assert.Equal(2, _vm.HistoryDetails.Count); // 两次播放两条明细
        Assert.Equal("歌C", _vm.HistoryDetails[0].Title); // 最新在前
        Assert.NotEqual(string.Empty, _vm.HistoryDetails[0].PlayedText);

        _vm.ToggleHistoryDetailsCommand.Execute(null);
        Assert.False(_vm.ShowHistoryDetails);
    }
}
