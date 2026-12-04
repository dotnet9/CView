using CView.Infrastructure.Platform;
using CView.Modules.Music.Domain.Playback;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Settings;
using CView.Modules.Music.ViewModels.Shell;
using CodeWF.Toolkit.EventBus;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Settings;

/// <summary>
/// 设置页数据面:外壳级的卡随外壳就在;随库的卡挂库时建、换库换新;进设置页各卡重读状态;
/// 「← 返回」的目标是进设置前最后待过的模块。
/// 这里不走红外壳的真开库(它会初始化全局 i18n,污染同进程其它用例的文案断言);真开库链路由界面自动化覆盖。
/// </summary>
public sealed class MusicSettingsViewModelTests : IDisposable
{
    private readonly List<IDisposable> _owned = [];

    [Fact]
    public void BeforeAnyLibrary_OnlyTheShellLevelCardsExist()
    {
        var page = NewApp().SettingsPage;

        Assert.False(page.HasLibrary);
        Assert.Null(page.Library);
        Assert.Null(page.Sources);
        Assert.Null(page.Playback);
        Assert.NotNull(page.Appearance);
        Assert.Equal("CMusic · 卡带", page.About.ProductLine);
    }

    [Fact]
    public void AttachingALibrary_HangsTheLibraryCards()
    {
        var page = NewApp().SettingsPage;
        var library = NewLibrary();
        library.SeedThreeTracks();

        page.AttachLibrary(library.Module, library.MusicFolder, library.NowPlaying);

        Assert.True(page.HasLibrary);
        Assert.Contains(library.Library.Stats.TracksText, page.Library?.ScanSummary);
        Assert.Contains(library.Library.Stats.SizeText, page.Library?.ScanSummary);
        Assert.Equal(MusicPlayMode.Loop, page.Playback?.PlayMode.Value);
        Assert.Same(library.SourceList.Rows, page.Sources?.Rows); // 在线音源卡挂的是这一棵库的源清单
    }

    [Fact]
    public void EnteringSettings_RereadsTheLibraryStats()
    {
        var app = NewApp();
        var library = NewLibrary();
        Attach(app, library);
        library.Database.UpsertTracks(
        [
            TrackSeed.Create("a.mp3", "歌A", "歌手一", "专辑一"),
            TrackSeed.Create("b.mp3", "歌B", "歌手二", "专辑二"),
        ]); // 绕过统计直接写库:卡上的摘要还停在旧值
        Assert.Contains("0", app.SettingsPage.Library?.ScanSummary);

        app.CurrentModule = "settings";

        Assert.Contains("2", app.SettingsPage.Library?.ScanSummary);
    }

    [Fact]
    public void ReturnTarget_IsTheModuleYouCameFrom()
    {
        var app = NewApp();
        Assert.Equal("music", app.SettingsPage.ReturnTarget); // 没待过别处:音乐

        app.CurrentModule = "settings";
        Assert.Equal("music", app.SettingsPage.ReturnTarget);

        app.CurrentModule = "ai";
        app.CurrentModule = "settings";

        Assert.Equal("ai", app.SettingsPage.ReturnTarget); // 停在设置里不覆盖目标
    }

    [Fact]
    public void AttachingAnotherLibrary_ReplacesTheLibraryCards()
    {
        var page = NewApp().SettingsPage;
        var first = NewLibrary();
        Attach(page, first);
        var firstLibrary = page.Library;
        var firstPlayback = page.Playback;
        var firstSources = page.Sources;

        var second = NewLibrary();
        Attach(page, second);

        Assert.NotSame(firstLibrary, page.Library);
        Assert.NotSame(firstPlayback, page.Playback);
        Assert.NotSame(firstSources, page.Sources);
        Assert.Same(second.SourceList.Rows, page.Sources?.Rows); // 换库后看的是新库的源
        Assert.Contains(second.MusicFolder, page.Library?.ScanSummary);
    }

    private static void Attach(MusicAppViewModel app, MusicTestLibrary library) =>
        Attach(app.SettingsPage, library);

    private static void Attach(MusicSettingsViewModel page, MusicTestLibrary library) =>
        page.AttachLibrary(library.Module, library.MusicFolder, library.NowPlaying);

    private MusicAppViewModel NewApp()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cmusic-settings-vm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        _owned.Add(new DirectoryCleanup(dir));
        var app = new MusicAppViewModel(MusicTestProducts.CMusic, sessionFactory: null!, playerFactory: () => null!,
            new SettingsStore(Path.Combine(dir, "settings.json")), new EventBus());
        _owned.Add(app);
        return app;
    }

    private MusicTestLibrary NewLibrary()
    {
        var library = new MusicTestLibrary();
        _owned.Add(library);
        return library;
    }

    public void Dispose()
    {
        foreach (var owned in _owned)
        {
            owned.Dispose();
        }
    }

    /// <summary>退出用例时删临时目录(被占用就留着,不污染断言)。</summary>
    private sealed class DirectoryCleanup(string dir) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
