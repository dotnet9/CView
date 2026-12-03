using CView.Infrastructure.Music;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Radio;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Radio;

/// <summary>音乐源清单:加源校验、拉取失败态、删源、设置页加源、源行类型说明;变更经总线通知门面与宿主。</summary>
public sealed class MusicSourceListViewModelTests : IDisposable
{
    private readonly MusicTestLibrary _lib = new();
    private readonly List<MusicSourcesChangedEvent> _changes = [];

    public MusicSourceListViewModelTests() => _lib.Bus.Subscribe<MusicSourcesChangedEvent>(Capture);

    public void Dispose()
    {
        _lib.Bus.Unsubscribe<MusicSourcesChangedEvent>(Capture);
        _lib.Dispose();
    }

    private void Capture(MusicSourcesChangedEvent e) => _changes.Add(e);

    [Fact]
    public async Task AddSource_InvalidUrl_ReportsAndKeepsTableEmpty()
    {
        _lib.SourceList.NewSourceUrl = "not a url";

        await _lib.SourceList.AddSourceAsync(null);

        Assert.Contains("SourceUrlInvalid", _lib.Module.StatusLine);
        Assert.Empty(_lib.Database.GetSources());
        Assert.False(_lib.SourceList.HasAny);
    }

    [Fact]
    public async Task AddSource_EmptyUrl_ReportsRequired()
    {
        await _lib.SourceList.AddSourceAsync(null);

        Assert.Contains("SourceUrlRequired", _lib.Module.StatusLine);
    }

    [Fact]
    public async Task AddSource_SearchKind_NoStationPull_CountedAsAdded()
    {
        _lib.SourceList.NewSourceName = "自建API";
        _lib.SourceList.NewSourceUrl = "http://127.0.0.1:9"; // 不可达;搜歌源不拉站点,仍算添加成功

        await _lib.SourceList.AddSourceAsync("musicapi");

        var source = Assert.Single(_lib.Database.GetSources());
        Assert.Equal("musicapi", source.Kind);
        Assert.Contains("SourceAddedFormat", _lib.Module.StatusLine);
        Assert.True(_lib.SourceList.HasAny);
        Assert.Single(_changes); // 宿主据此重建侧栏
        Assert.Equal(string.Empty, _lib.SourceList.NewSourceUrl); // 表单清空
    }

    [Fact]
    public async Task AddSource_UnreachableStationUrl_PullFailedStatus()
    {
        _lib.SourceList.NewSourceName = "坏源";
        _lib.SourceList.NewSourceUrl = "http://127.0.0.1:9/broken.m3u";

        await _lib.SourceList.AddSourceAsync(null); // m3u:连接拒绝走拉取失败分支

        Assert.Single(_lib.Database.GetSources());
        Assert.Contains("SourceAddedPullFailedFormat", _lib.Module.StatusLine);
        Assert.Equal(MusicSourceStatus.Failed, _lib.SourceList.StatusOf(_lib.Database.GetSources()[0].Id));
    }

    [Fact]
    public async Task AddOnlineSourceAsync_TakesNameFromHost()
    {
        await _lib.SourceList.AddOnlineSourceAsync("http://127.0.0.1:9/list.m3u");

        Assert.Equal("127.0.0.1", Assert.Single(_lib.Database.GetSources()).Name);
    }

    [Fact]
    public void Remove_DropsSource_AndNotifies()
    {
        var source = _lib.Database.AddSource("源", "http://x.example/list.m3u");
        _lib.SourceList.ReloadRows();

        _lib.SourceList.Remove(source.Id);

        Assert.Empty(_lib.Database.GetSources());
        Assert.Single(_changes);
        Assert.StartsWith("Localization.CView_Music.Status.SourceRemovedFormat", _lib.Module.StatusLine);
    }

    [Fact]
    public void HasSource_MatchesKindAndUrlOnly()
    {
        _lib.Database.AddSource("GD", "http://gd.example/api.php", "gdmusic");

        Assert.True(_lib.SourceList.HasSource("gdmusic", "http://gd.example/api.php"));
        Assert.True(_lib.SourceList.HasSource("GDMUSIC", "http://gd.example/api.php"));
        Assert.False(_lib.SourceList.HasSource("m3u", "http://gd.example/api.php"));
        Assert.False(_lib.SourceList.HasSource("gdmusic", "http://other.example/api.php"));
    }

    [Fact]
    public async Task AddFromSettings_ValidationAndRoundTrip()
    {
        Assert.NotEqual(string.Empty, await _lib.SourceList.AddFromSettingsAsync("坏地址", "not-a-url", "m3u"));
        Assert.Empty(_lib.Database.GetSources());

        var error = await _lib.SourceList.AddFromSettingsAsync("快照源", "http://127.0.0.1:9/snap.m3u", "m3u");

        Assert.Equal(string.Empty, error);
        var added = Assert.Single(_lib.Database.GetSources());
        Assert.Equal("快照源", added.Name);
        _lib.SourceList.Remove(added.Id);
        Assert.Empty(_lib.Database.GetSources());
    }

    [Fact]
    public void ReloadRows_SplitsStationAndSearchRows_WithStationCounts()
    {
        _lib.SeedTwoStationSources();
        _lib.Database.AddSource("GD", "http://gd.example/api.php", "gdmusic");

        _lib.SourceList.ReloadRows();

        Assert.Equal(3, _lib.SourceList.Rows.Count);
        Assert.Equal(2, _lib.SourceList.StationRows.Count);
        Assert.Equal(2, _lib.SourceList.StationRows.Single(r => r.Source.Name == "源A").StationCount);
        Assert.True(_lib.SourceList.Rows.Single(r => r.Source.Name == "GD").IsSearchKind);
        Assert.StartsWith("Localization.CView_Music.Sidebar.SourceStationsFormat",
            _lib.SourceList.StationRows.Single(r => r.Source.Name == "源A").Description);
    }

    [Theory]
    [InlineData("radio-browser", "KindRadioBrowser")]
    [InlineData("gdmusic", "KindGdMusic")]
    [InlineData("musicapi", "KindMusicApi")]
    [InlineData("m3u", "KindM3u")]
    [InlineData("future-kind", "KindM3u")]
    public void SourceRow_KindLabel_MapsByKind(string kind, string key)
    {
        var row = new MusicSourceRowViewModel(new MusicSource(1, "源", "http://x", 0, kind));

        Assert.Equal("Localization.CView_Music.Sidebar." + key, row.KindLabel);
    }
}
