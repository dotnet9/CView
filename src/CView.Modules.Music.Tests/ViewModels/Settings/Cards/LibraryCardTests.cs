using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Settings.Cards;
using Xunit;

namespace CView.Modules.Music.Tests.ViewModels.Settings.Cards;

/// <summary>设置页「音乐库」卡:扫描摘要取自曲库统计,重扫走曲库页同一条管线,扫完摘要自己刷新。</summary>
public sealed class LibraryCardTests : IDisposable
{
    private readonly MusicTestLibrary _library = new();

    [Fact]
    public void ScanSummary_IsPathCountAndSize()
    {
        _library.SeedThreeTracks();
        var card = new LibraryCard(_library.Library.Stats, _library.MusicFolder, _library.Library);

        card.Refresh();

        Assert.Equal($"{_library.MusicFolder} · {_library.Library.Stats.TracksText} · {_library.Library.Stats.SizeText}", card.ScanSummary);
    }

    [Fact]
    public void Refresh_PicksUpTracksAddedSince()
    {
        var card = new LibraryCard(_library.Library.Stats, _library.MusicFolder, _library.Library);
        card.Refresh();
        Assert.Contains("0", card.ScanSummary);

        _library.SeedThreeTracks(); // 统计不会自己变
        card.Refresh();

        Assert.Contains(_library.Library.Stats.TracksText, card.ScanSummary);
        Assert.Contains("3", card.ScanSummary);
    }

    [Fact]
    public async Task TheSummaryFollowsAFinishedRescan_OnTheLibraryPipeline()
    {
        var music = Path.Combine(_library.Root, "music");
        Directory.CreateDirectory(music);
        WavFile.Write(Path.Combine(music, "听风的歌.wav"));
        var library = new MusicTestLibrary(music);
        try
        {
            var card = new LibraryCard(library.Library.Stats, library.MusicFolder, library.Library);
            card.Refresh();
            Assert.Contains("0", card.ScanSummary);

            await library.Library.RescanAsync(); // 扫描入口在曲库页:卡片摘要跟同一条管线刷新

            Assert.False(card.IsBusy);
            Assert.Contains("1", card.ScanSummary); // 扫完(IsBusy 落回)摘要已重取
        }
        finally
        {
            library.Dispose();
        }
    }

    [Fact]
    public void GoRescanCommand_InvokesTheInjectedNavigation()
    {
        // 扫描入口归一(与原型一致):设置页不再自带「重新扫描」,改「去扫描」跳本地曲库页,导航由设置页注入
        var gone = 0;
        var card = new LibraryCard(_library.Library.Stats, _library.MusicFolder, _library.Library, goRescan: () => gone++);

        card.GoRescanCommand.Execute(null);
        card.GoRescanCommand.Execute(null);

        Assert.Equal(2, gone);

        var noWiring = new LibraryCard(_library.Library.Stats, _library.MusicFolder, _library.Library);
        noWiring.GoRescanCommand.Execute(null); // 没注入导航回调:点了也不炸(空操作)
    }

    [Fact]
    public void Refresh_RaisesTheSummaryChange()
    {
        var card = new LibraryCard(_library.Library.Stats, _library.MusicFolder, _library.Library);
        var raised = new List<string?>();
        ((System.ComponentModel.INotifyPropertyChanged)card).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        card.Refresh();

        Assert.Contains(nameof(LibraryCard.ScanSummary), raised);
    }

    public void Dispose() => _library.Dispose();
}
