using Avalonia.Controls;
using CView.Modules.Music.Domain.Search;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Pages;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Pages;

/// <summary>内容顶栏搜索框的真实交互:逐字输入即过滤当前结果,回车才真正搜索并记入历史。</summary>
public sealed class TopBarSearchUiTests : MusicUiTests
{
    [Fact]
    public Task Enter_RunsSearch_AndRecordsHistory() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Search);

        await HeadlessUi.TypeIntoAsync(ui.Window, SearchBox(ui), "歌");
        await HeadlessUi.PressEnterAsync(ui.Window);
        await HeadlessUi.WaitUntilAsync(() => ui.Module.Search.HasSearchResults);

        Assert.Equal("歌", ui.Module.Search.SearchQuery);
        Assert.Equal(3, ui.Module.Search.SearchResults.Count); // 本地三首命中
        Assert.Equal("歌", Assert.Single(ui.Library.Service<ISearchHistory>().Recent()));
        Assert.Equal(Tr.R(Lang.Sidebar.OnlineSearch), ui.Page.Crumb);
    });

    [Fact]
    public Task Typing_FiltersCurrentResults_WithoutSearchingAgain() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Search);
        var box = SearchBox(ui);
        await HeadlessUi.TypeIntoAsync(ui.Window, box, "歌");
        await HeadlessUi.PressEnterAsync(ui.Window);
        await HeadlessUi.WaitUntilAsync(() => ui.Module.Search.HasSearchResults);

        await HeadlessUi.TypeIntoAsync(ui.Window, box, "B"); // 接着输入:只过滤,不发请求

        Assert.Equal("歌B", ui.Module.Search.SearchBoxText);
        Assert.Equal(1, ui.Module.Search.VisibleSearchCount);
        Assert.Equal("歌B", ui.Module.Search.SearchResults.Single(r => r.IsVisible).Title);
        Assert.Equal("歌", ui.Module.Search.SearchQuery); // 已执行的搜索词不变
        Assert.Equal("歌", Assert.Single(ui.Library.Service<ISearchHistory>().Recent())); // 没有为「歌B」再搜一次
    });

    private static TextBox SearchBox(MusicUiWindow ui) =>
        HeadlessUi.Visible<TextBox>(ui.Window).Single(b => b.PlaceholderText == Tr.R(Lang.View.SearchPlaceholder));
}
