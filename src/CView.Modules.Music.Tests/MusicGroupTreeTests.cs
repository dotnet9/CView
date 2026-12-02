using CView.Infrastructure.Music;
using CView.Infrastructure.Playback;
using CView.Infrastructure.Platform;
using CView.Modules.Music.ViewModels;

using Xunit;

namespace CView.Modules.Music.Tests;

/// <summary>侧栏源导航与分组过滤:源扁平列表、右栏分组芯片(归一化组名)、点组过滤、标题三态。</summary>
public sealed class MusicGroupTreeTests : IDisposable
{
    private readonly string _dir;
    private readonly MusicDatabase _db;
    private readonly SettingsStore _settings;
    private readonly MusicViewModel _vm;

    public MusicGroupTreeTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"cview-grouptree-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
        _db = new MusicDatabase(Path.Combine(_dir, "library.db"));
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var source = _db.AddSource("iptv-org", "http://iptv.example/music.m3u");
        _db.UpsertStations(
        [
            ("台A1", "http://a1/stream", "Music", source.Id),
            ("台A2", "http://a2/stream", "Music", source.Id),
            ("台B1", "http://b1/stream", "Religious", source.Id),
        ]);
        _vm = new MusicViewModel(_db, _dir, _settings, new NowPlayingViewModel(
            () => null!, _settings, new PlaybackProgressStore(Path.Combine(_dir, "play.db"))));
        _vm.Category = MusicViewModel.CategoryRadio;
        _vm.ReloadAsync().GetAwaiter().GetResult(); // 与真实使用一致:电台组下 Sources/列表已装载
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
    public void OpenSourceGroup_FiltersRightPane()
    {
        _vm.GroupFilter = "Music";
        Assert.Equal("Music", _vm.GroupFilter); // 前置:纯 setter 往返在当前实例上有效
        _vm.GroupFilter = null;

        _vm.OpenSourceGroup(1, "Music");

        Assert.Equal("iptv-org", _vm.SelectedSource?.Source.Name);
        var rightAfter = _vm.GroupFilter;
        Assert.True(rightAfter == "Music",
            $"OpenSourceGroup 返回时 GroupFilter={rightAfter ?? "null"};stations={_vm.Stations.Count}");
        Assert.True(_vm.GroupFilter == "Music", $"groupFilter={_vm.GroupFilter ?? "null"}, title={_vm.RadioTitle}, stations={_vm.Stations.Count}, selected={_vm.SelectedSource?.Source.Name ?? "null"}");
        Assert.Equal(2, _vm.Stations.Count);
        Assert.All(_vm.Stations, st => Assert.Equal("Music", st.Group));
    }

    [Fact]
    public void OpenSourceById_ClearsGroupFilter()
    {
        _vm.OpenSourceGroup(1, "Music");
        _vm.OpenSourceById(1); // 点源本身(不带组):组过滤清除

        Assert.Null(_vm.GroupFilter);
        Assert.Equal(3, _vm.Stations.Count); // 回该源全部
    }

    [Fact]
    public void ClearSourceSelection_ResetsGroupAndShowsAll()
    {
        _vm.OpenSourceGroup(1, "Music");

        _vm.ClearSourceSelection();

        Assert.Null(_vm.SelectedSource);
        Assert.Null(_vm.GroupFilter);
        Assert.Equal(3, _vm.Stations.Count); // 全部电台聚合
        Assert.Equal("Localization.CView_Music.Sidebar.AllStations", _vm.RadioTitle);
    }

    [Fact]
    public void CrossGroupNavigation_PendsGroupUntilReload()
    {
        _vm.Category = MusicViewModel.CategoryAll; // 跨页
        _vm.OpenSourceGroup(1, "Religious");

        Assert.Equal(MusicViewModel.CategoryRadio, _vm.Category);
        Assert.Equal("iptv-org", _vm.SelectedSource?.Source.Name); // 源 1 被选中
        Assert.Single(_vm.Stations);
        Assert.Equal("Religious", _vm.GroupFilter); // 组过滤生效
    }

    [Fact]
    public void NormalizeGroupKey_TakesFirstSegmentOfCompoundTags()
    {
        // iptv-org 组名是分号串:过滤与芯片都按首段归一化。
        Assert.Equal("Entertainment", MusicViewModel.NormalizeGroupKey("Entertainment;Music"));
        Assert.Equal("Music", MusicViewModel.NormalizeGroupKey("Music"));
        Assert.Equal("未分组", MusicViewModel.NormalizeGroupKey(null));
        Assert.Equal("未分组", MusicViewModel.NormalizeGroupKey(" ; ;"));
    }

    [Fact]
    public async Task GroupChips_PopulateNormalized_OnSourceSelected_AndFilter()
    {
        var sourceId = _vm.Sources.First(s => s.Source.Name == "iptv-org").Source.Id;
        _vm.OpenSourceById(sourceId);

        Assert.True(_vm.HasGroupChips);
        var chips = _vm.GroupChips.Select(c => c.Key).ToList();
        Assert.Equal("all", chips[0]);
        Assert.Contains("Music", chips);
        Assert.Contains("Religious", chips);

        await _vm.ApplyGroupFilterCommand.ExecuteAsync("Religious");
        Assert.Equal("Religious", _vm.GroupFilter);
        Assert.Single(_vm.Stations);
        Assert.True(_vm.GroupChips.Single(c => c.Key == "Religious").IsCurrent);
        Assert.Contains("Religious", _vm.RadioTitle); // 标题三态:源名 · 分组

        await _vm.ApplyGroupFilterCommand.ExecuteAsync("all");
        Assert.Null(_vm.GroupFilter);
        Assert.Equal(3, _vm.Stations.Count);
        Assert.True(_vm.GroupChips.Single(c => c.Key == "all").IsCurrent);
    }

    [Fact]
    public async Task GroupChips_HiddenForAllStations_AndSearchKindSources()
    {
        _vm.ClearSourceSelection(); // 全部电台态
        Assert.False(_vm.HasGroupChips);
        Assert.Empty(_vm.GroupChips);

        var gd = _db.AddSource("GD", "http://gd.example/api.php", "gdmusic");
        await _vm.ReloadAsync();
        _vm.OpenSourceById(gd.Id); // 搜歌源:无分组芯片
        Assert.True(_vm.IsSearchKindSource);
        Assert.False(_vm.HasGroupChips);
    }
}
