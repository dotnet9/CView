using CView.Infrastructure.Music;
using CView.Infrastructure.Playback;
using CView.Infrastructure.Platform;
using CView.Modules.Music.ViewModels;

using Xunit;

namespace CView.Modules.Music.Tests;

/// <summary>电台源 VM 行为:源选中过滤站点、搜歌源视图切换、入库校验、删源回落、播种判据。</summary>
public sealed class MusicViewModelSourceTests : IDisposable
{
    private readonly string _dir;
    private readonly string _settingsPath;
    private readonly MusicDatabase _db;
    private readonly PlaybackProgressStore _playback;
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly MusicViewModel _vm;

    public MusicViewModelSourceTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"cview-musicvm-{Guid.NewGuid():N}");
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
            // 文件被占用(Windows 时序):留临时文件,不污染断言。
        }
    }

    private void SeedStationSources()
    {
        var a = _db.AddSource("源A", "http://a.example/list.m3u");
        var b = _db.AddSource("源B", "http://b.example/list.m3u");
        _db.UpsertStations([("Jazz FM", "http://jazz.example/stream", "jazz", a.Id)]);
        _db.UpsertStations([("Pop FM", "http://pop.example/stream", "pop", a.Id)]);
        _db.UpsertStations([("Rock FM", "http://rock.example/stream", "rock", b.Id)]);
    }

    [Fact]
    public void SelectSource_FiltersStationsAndHighlights()
    {
        SeedStationSources();
        _vm.Category = MusicViewModel.CategoryRadio;

        Assert.Equal(3, _vm.Stations.Count); // 未选源:全部站点
        _vm.SelectSource(_vm.Sources.Single(s => s.Name == "源A"));

        // SelectSource 触发重载,行对象按设计重建:按 id 断言选中与过滤。
        Assert.Equal("源A", _vm.SelectedSource!.Source.Name);
        Assert.Equal(2, _vm.Stations.Count); // 只剩源A的站点
        Assert.All(_vm.Stations, s => Assert.NotEqual("Rock FM", s.Name));
        Assert.True(_vm.Sources.Single(s => s.Name == "源A").IsSelected);
        Assert.False(_vm.Sources.Single(s => s.Name == "源B").IsSelected);
    }

    [Fact]
    public void SelectSearchSource_SwitchesToOnlineView()
    {
        _db.AddSource("GD音乐台", "http://gd.example/api.php", "gdmusic");
        _db.AddSource("iptv-org", "http://iptv.example/music.m3u");
        _vm.Category = MusicViewModel.CategoryRadio;

        Assert.False(_vm.IsSearchKindSource);
        Assert.True(_vm.ShowStationWall);

        _vm.SelectSource(_vm.Sources.Single(s => s.Name == "GD音乐台"));
        Assert.True(_vm.IsSearchKindSource);
        Assert.True(_vm.ShowOnlineSongs);
        Assert.False(_vm.ShowStationWall);
        Assert.True(_vm.ShowOnlineWelcome); // 还没搜过:欢迎态
        Assert.False(_vm.ShowOnlineEmpty);

        // 切回站点源:欢迎态随搜歌源消失。
        _vm.SelectSource(_vm.Sources.Single(s => s.Name == "iptv-org"));
        Assert.False(_vm.ShowOnlineWelcome);
    }

    [Fact]
    public async Task AddSource_InvalidUrl_ReportsAndKeepsTableEmpty()
    {
        _vm.NewSourceUrl = "not a url";
        await _vm.AddSourceAsync(null);

        Assert.Contains("SourceUrlInvalid", _vm.StatusLine);
        Assert.Empty(_db.GetSources());
    }

    [Fact]
    public async Task AddSource_SearchKind_NoStationPull_CountedAsAdded()
    {
        _vm.NewSourceName = "自建API";
        _vm.NewSourceUrl = "http://127.0.0.1:9"; // 不可达;搜歌源不拉站点,仍算添加成功
        await _vm.AddSourceAsync("musicapi");

        var source = Assert.Single(_db.GetSources());
        Assert.Equal("musicapi", source.Kind);
        Assert.Contains("SourceAddedFormat", _vm.StatusLine);
    }

    [Fact]
    public async Task AddSource_UnreachableStationUrl_PullFailedStatus()
    {
        _vm.NewSourceName = "坏源";
        _vm.NewSourceUrl = "http://127.0.0.1:9/broken.m3u";
        await _vm.AddSourceAsync(null); // m3u:连接拒绁走拉取失败分支

        Assert.Single(_db.GetSources());
        Assert.Contains("SourceAddedPullFailedFormat", _vm.StatusLine);
    }

    [Fact]
    public async Task SearchOnline_EmptyKeyword_ShortCircuits()
    {
        _db.AddSource("GD", "http://gd.example/api.php", "gdmusic");
        _vm.Category = MusicViewModel.CategoryRadio;
        _vm.SelectSource(_vm.Sources.Single());
        _vm.OnlineSearchText = "   ";

        await _vm.SearchOnlineAsync();

        Assert.Contains("OnlineKeywordRequired", _vm.StatusLine);
        Assert.False(_vm.HasSearchedOnline);
    }

    [Fact]
    public async Task SearchOnline_UnreachableSource_FailureStatus()
    {
        _db.AddSource("GD", "http://127.0.0.1:9/api.php", "gdmusic");
        _vm.Category = MusicViewModel.CategoryRadio;
        _vm.SelectSource(_vm.Sources.Single());
        _vm.OnlineSearchText = "周杰伦";

        await _vm.SearchOnlineAsync();

        Assert.Contains("OnlineSearchFailedFormat", _vm.StatusLine);
        Assert.Empty(_vm.OnlineSongs);
    }

    [Fact]
    public void SwitchSource_ClearsStaleOnlineResults()
    {
        _db.AddSource("GD", "http://gd.example/api.php", "gdmusic");
        _db.AddSource("iptv-org", "http://iptv.example/music.m3u");
        _vm.Category = MusicViewModel.CategoryRadio;
        _vm.SelectSource(_vm.Sources.Single(s => s.Name == "GD"));

        // 模拟上一源留下的搜索结果。
        _vm.OnlineSongs.Add(new MusicViewModel.OnlineSongRow(
            new CView.Modules.Music.Sources.OnlineSong("kuwo", "1", "1", "旧歌", "歌手"),
            _ => Task.CompletedTask, null, 1));
        Assert.Single(_vm.OnlineSongs);

        _vm.SelectSource(_vm.Sources.Single(s => s.Name == "iptv-org"));

        Assert.Empty(_vm.OnlineSongs); // 换源清空旧源结果
        Assert.False(_vm.IsSearchKindSource);
    }

    [Fact]
    public async Task Reload_RestoresSelectionHighlightAfterRowRebuild()
    {
        SeedStationSources();
        _vm.Category = MusicViewModel.CategoryRadio;
        _vm.SelectSource(_vm.Sources.Single(s => s.Name == "源A"));

        await _vm.ReloadAsync(); // 行对象全部重建

        Assert.NotNull(_vm.SelectedSource);
        Assert.Equal("源A", _vm.SelectedSource!.Source.Name); // 按 id 找回选中
        Assert.True(_vm.Sources.Single(s => s.Name == "源A").IsSelected); // 新行高亮恢复
        Assert.Equal(2, _vm.Stations.Count); // 过滤保持
    }

    [Fact]
    public void RemoveSelectedSource_FallsBackToAllSources()
    {
        SeedStationSources();
        _vm.Category = MusicViewModel.CategoryRadio;
        _vm.SelectSource(_vm.Sources.Single(s => s.Name == "源B"));
        var rowB = _vm.Sources.Single(s => s.Name == "源B"); // 选中重载后的当前行实例

        _vm.RemoveSource(rowB);

        Assert.Null(_vm.SelectedSource);
        Assert.Equal(2, _vm.Stations.Count); // 回落全部(源A两条)
        Assert.Single(_db.GetSources());
    }

    [Fact]
    public void HasAnySource_ReflectsDatabase()
    {
        Assert.False(_vm.HasAnySource);
        _db.AddSource("GD", "http://gd.example/api.php", "gdmusic");
        Assert.True(_vm.HasAnySource);
    }

    [Fact]
    public void HasSource_MatchesKindAndUrlOnly()
    {
        _db.AddSource("GD", "http://gd.example/api.php", "gdmusic");

        // 同 kind+url 视为已在场(kind 大小写不敏感);同址不同源/同源不同址都不算。
        Assert.True(_vm.HasSource("gdmusic", "http://gd.example/api.php"));
        Assert.True(_vm.HasSource("GDMUSIC", "http://gd.example/api.php"));
        Assert.False(_vm.HasSource("m3u", "http://gd.example/api.php"));
        Assert.False(_vm.HasSource("gdmusic", "http://other.example/api.php"));
        Assert.False(_vm.HasSource("gdmusic", "http://gd.example/api.php/"));
    }

    // —— 歌单(M55) ——

    private void SeedLibraryTracks()
    {
        _db.UpsertTracks(
        [
            new("a.mp3", "歌A", "歌手A", "专辑", "歌手A", "", null, null, 180_000, 1, 0),
            new("b.mp3", "歌B", "歌手B", "专辑", "歌手B", "", null, null, 200_000, 1, 0),
        ]);
    }

    [Fact]
    public async Task Playlist_CreateOpenAddRemoveDelete()
    {
        SeedLibraryTracks();
        var vm = _vm;

        // 建(经命名入口,即右键「新歌单」路径)
        var id = await vm.CreatePlaylistNamedAsync("夜跑");
        Assert.Contains(vm.CategoryChips, c => c.Key == MusicViewModel.CategoryPlaylists);

        // 进详情
        vm.Category = $"{MusicViewModel.PlaylistDetailPrefix}{id}";
        Assert.True(vm.IsInPlaylistDetail);
        Assert.Empty(vm.Tracks); // 新单为空

        // 加歌
        await vm.AddTrackToPlaylistAsync(id, "a.mp3");
        await vm.AddTrackToPlaylistAsync(id, "b.mp3");
        await vm.ReloadAsync();
        Assert.Equal(2, vm.Tracks.Count);

        // 移歌
        await vm.RemoveTrackFromPlaylistAsync("a.mp3");
        Assert.Single(vm.Tracks);
        Assert.Equal("b.mp3", vm.Tracks.Single().Track.FilePath);

        // 播放走播放中心(整单连播;行 ▶ 命令与 UI 同路)
        vm.Tracks.First().PlayCommand.Execute(null);
        Assert.Equal(1, _nowPlaying.Queue.Count); // 歌单详情整列入队(当前视图 = 歌单曲目)
        Assert.EndsWith("b.mp3", _nowPlaying.CurrentItem!.PlayTarget); // PlayTarget 存完整路径

        // 删单回落歌单墙
        vm.Category = $"{MusicViewModel.PlaylistDetailPrefix}{id}";
        await vm.DeleteCurrentPlaylistAsync();
        Assert.Equal(MusicViewModel.CategoryPlaylists, vm.Category);
        Assert.Empty(_db.GetPlaylists());
    }

    [Fact]
    public async Task Playlist_EmptyWallEmptyStateAndChipHighlight()
    {
        _vm.Category = MusicViewModel.CategoryPlaylists;
        Assert.True(_vm.IsPlaylistsEmpty);

        await _vm.CreatePlaylistNamedAsync("单");
        Assert.False(_vm.IsPlaylistsEmpty);

        _vm.Category = $"{MusicViewModel.PlaylistDetailPrefix}{1}";
        Assert.True(_vm.CategoryChips.Single(c => c.Key == MusicViewModel.CategoryPlaylists).IsCurrent); // 详情态芯片保持亮
    }

    // —— 侧栏源直达(M60/M61) ——

    [Fact]
    public void OpenSourceById_FromAllView_LandsRadioAndSelects()
    {
        SeedStationSources();
        _vm.Category = MusicViewModel.CategoryAll; // 默认曲库视图

        _vm.OpenSourceById(1);

        Assert.Equal(MusicViewModel.CategoryRadio, _vm.Category); // 跨组先切电台组
        Assert.Equal("源A", _vm.SelectedSource!.Source.Name);     // 重载后按 id 选中
        Assert.Equal(2, _vm.Stations.Count);                      // 右栏该源站点
    }

    [Fact]
    public async Task OpenSourceById_InRadioView_SelectsDirectly()
    {
        SeedStationSources();
        _vm.Category = MusicViewModel.CategoryRadio;
        await _vm.ReloadAsync();

        _vm.OpenSourceById(2);

        Assert.Equal("源B", _vm.SelectedSource!.Source.Name);
        Assert.Single(_vm.Stations);
    }

    [Fact]
    public void SourceRow_KindBadge_MapsByKind()
    {
        Assert.Equal("🌐", new MusicSourceRow(new MusicSource(1, "rb", "http://x", 0, "radio-browser"), _ => { }).KindBadge);
        Assert.Equal("🎵", new MusicSourceRow(new MusicSource(1, "gd", "http://x", 0, "gdmusic"), _ => { }).KindBadge);
        Assert.Equal("🔗", new MusicSourceRow(new MusicSource(1, "api", "http://x", 0, "musicapi"), _ => { }).KindBadge);
        Assert.Equal("📻", new MusicSourceRow(new MusicSource(1, "m3u", "http://x", 0, "m3u"), _ => { }).KindBadge);
        Assert.Equal("📻", new MusicSourceRow(new MusicSource(1, "未知", "http://x", 0, "future-kind"), _ => { }).KindBadge);
    }
}
