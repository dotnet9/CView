using System.Windows.Input;
using CView.Modules.Music.Domain.Search;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Pages.Search;
using ArcButton = TKCode.Arc.Button;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Pages;

/// <summary>搜歌页三行芯片的真实点击:来源芯片换范围重搜、历史芯片点词即搜并可清空、推荐歌手芯片换歌手并高亮。</summary>
public sealed class SearchPageUiTests : MusicUiTests
{
    [Fact]
    public Task SourceChips_ListScopeOptions_AndClickSwitchesScope() => Ui(async () =>
    {
        using var stub = new GdStub();
        using var ui = new MusicUiWindow();
        var source = stub.AddSource(ui.Library.Database);
        await ui.GoToAsync(MusicPageState.Search);
        await HeadlessUi.WaitUntilAsync(() => ui.Module.Search.HasSearchResults); // 开屏默认搜首位推荐歌手
        var search = ui.Module.Search;

        Assert.Equal(
            [Tr.R(Lang.Sidebar.AllStations), Tr.R(Lang.Category.LocalLibrary), source.Name],
            Row(ui, search.SelectSearchScopeCommand).Select(HeadlessUi.TextOf));
        Assert.True(IsCurrent(Row(ui, search.SelectSearchScopeCommand, Tr.R(Lang.Sidebar.AllStations))));

        await HeadlessUi.ClickAsync(ui.Window, Row(ui, search.SelectSearchScopeCommand, Tr.R(Lang.Category.LocalLibrary)));
        await HeadlessUi.WaitUntilAsync(() => !search.ShowSearchLoading && search.SearchResults.Count == 0);

        Assert.Equal("local", search.Sources.Scope);
        Assert.True(search.ShowSearchEmpty); // 本地曲库里没有「周杰伦」
        Assert.True(IsCurrent(Row(ui, search.SelectSearchScopeCommand, Tr.R(Lang.Category.LocalLibrary))));
        Assert.False(IsCurrent(Row(ui, search.SelectSearchScopeCommand, Tr.R(Lang.Sidebar.AllStations))));

        await HeadlessUi.ClickAsync(ui.Window, Row(ui, search.SelectSearchScopeCommand, source.Name));
        await HeadlessUi.WaitUntilAsync(() => search.HasSearchResults);

        Assert.Equal(source.Id.ToString(), search.Sources.Scope);
        Assert.Equal(2, search.SearchResults.Count); // 假源回的两首
        Assert.True(IsCurrent(Row(ui, search.SelectSearchScopeCommand, source.Name)));

        await HeadlessUi.ClickAsync(ui.Window, Row(ui, search.SelectSearchScopeCommand, Tr.R(Lang.Sidebar.AllStations)));
        await HeadlessUi.WaitUntilAsync(() => search.Sources.Scope is null && !search.ShowSearchLoading);

        Assert.Null(search.Sources.Scope);
        Assert.Equal(2, search.SearchResults.Count);
    });

    [Fact]
    public Task HistoryChip_ClickSearchesThatKeyword_AndClearHidesTheRow() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Search);
        var search = ui.Module.Search;
        Assert.Empty(ClearHistoryButton(ui));

        await ui.SearchAsync("歌"); // 本地命中:记入历史
        await ui.SearchAsync("没有这首歌"); // 没命中:不记,结果清空

        Assert.True(search.History.HasItems);
        Assert.Equal("没有这首歌", search.SearchQuery);
        Assert.Equal("没有这首歌", ui.SearchBox.Text);
        Assert.True(search.ShowSearchEmpty);
        Assert.Equal("歌", Assert.Single(Row(ui, search.SearchHistoryChipCommand).Select(HeadlessUi.TextOf)));

        await HeadlessUi.ClickAsync(ui.Window, Row(ui, search.SearchHistoryChipCommand, "歌"));
        await HeadlessUi.WaitUntilAsync(() => search.SearchQuery == "歌" && !search.ShowSearchLoading);

        Assert.Equal(3, search.SearchResults.Count); // 点历史词 = 按该词重搜
        Assert.Equal("歌", ui.SearchBox.Text); // 顶栏输入框同步成这个词

        await HeadlessUi.ClickAsync(ui.Window, Assert.Single(ClearHistoryButton(ui)));

        Assert.False(search.History.HasItems);
        Assert.Empty(ui.Library.Service<ISearchHistory>().Recent());
        Assert.Empty(Row(ui, search.SearchHistoryChipCommand)); // 历史行连同清空键一起收起
        Assert.Empty(ClearHistoryButton(ui));
        Assert.Equal(3, search.SearchResults.Count); // 清历史不动当前结果
    });

    [Fact]
    public Task RecommendChip_ClickSearchesThatArtist_SyncsTopBar_AndHighlights() => Ui(async () =>
    {
        using var stub = new GdStub();
        using var ui = new MusicUiWindow();
        stub.AddSource(ui.Library.Database);
        await ui.GoToAsync(MusicPageState.Search);
        await HeadlessUi.WaitUntilAsync(() => ui.Module.Search.HasSearchResults);
        var search = ui.Module.Search;
        Assert.Equal(
            RecommendArtistChips.Artists,
            Row(ui, search.ApplyRecommendCommand).Select(HeadlessUi.TextOf).ToList());
        Assert.True(IsCurrent(Row(ui, search.ApplyRecommendCommand, "周杰伦"))); // 开屏默认搜的歌手高亮

        await HeadlessUi.ClickAsync(ui.Window, Row(ui, search.ApplyRecommendCommand, "林俊杰"));
        await HeadlessUi.WaitUntilAsync(() => search.SearchQuery == "林俊杰" && !search.ShowSearchLoading);
        await HeadlessUi.SettleAsync(30);

        Assert.Equal("林俊杰", ui.SearchBox.Text);
        Assert.True(IsCurrent(Row(ui, search.ApplyRecommendCommand, "林俊杰")));
        Assert.False(IsCurrent(Row(ui, search.ApplyRecommendCommand, "周杰伦")));
    });

    /// <summary>某一行芯片(按行自己的点击命令认:来源行 / 历史行 / 推荐行)。</summary>
    private static List<ArcButton> Row(MusicUiWindow ui, ICommand rowCommand) =>
        HeadlessUi.Visible<ArcButton>(ui.Window)
            .Where(b => b.Classes.Contains("chip") && ReferenceEquals(b.Command, rowCommand))
            .ToList();

    private static ArcButton Row(MusicUiWindow ui, ICommand rowCommand, string text) =>
        Row(ui, rowCommand).Single(b => HeadlessUi.TextOf(b) == text);

    private static bool IsCurrent(ArcButton chip) => chip.Classes.Contains("chipcur");

    private static List<ArcButton> ClearHistoryButton(MusicUiWindow ui) =>
        HeadlessUi.Visible<ArcButton>(ui.Window)
            .Where(b => HeadlessUi.TextOf(b) == Tr.R(Lang.View.ClearHistory))
            .ToList();
}
