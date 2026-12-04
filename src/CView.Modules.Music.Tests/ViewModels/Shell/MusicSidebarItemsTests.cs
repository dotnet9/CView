using CView.Infrastructure.Music;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Shell;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;

namespace CView.Modules.Music.Tests.ViewModels.Shell;

/// <summary>侧栏结构对照原型:两个固定区的行与顺序、「收藏电台」区随收藏出现、库管理入口作次级行挂在「我的音乐」末尾。</summary>
public sealed class MusicSidebarItemsTests
{
    [Fact]
    public void WithoutFavorites_BuildsTwoFixedSections_InPrototypeOrder()
    {
        var items = MusicSidebarItems.Build([]);

        Assert.Equal(
        [
            Section(Lang.Sidebar.MusicSection), MusicSidebarItems.HomeAction, MusicSidebarItems.SearchAction,
            MusicSidebarItems.RecentAction, MusicSidebarItems.FavoritesAction,
            Section(Lang.Sidebar.LibrarySection), "music", MusicSidebarItems.PlaylistsAction, MusicSidebarItems.RadioAction,
            "addlibrary", MusicSidebarItems.AddSourceRow,
        ], items.Select(Key).ToList());
        Assert.Equal(2, items.Count(i => i.IsSection));
        Assert.Equal(2, items.Count(i => i.IsSub)); // 只有两条库管理入口是次级行
    }

    [Fact]
    public void WithFavorites_AddsFavoriteStationsSection_EachRowPlaysItsStation()
    {
        var items = MusicSidebarItems.Build(
        [
            new MusicStation(7, "夜车", "http://radio/a", "", 1),
            new MusicStation(9, "清晨咖啡馆", "http://radio/b", "", 1),
        ]);

        var tail = items.TakeLast(3).ToList();
        Assert.Equal(Section(Lang.Sidebar.FavoriteStations), Key(tail[0])); // 收藏电台区在最后
        Assert.Equal("action:playstation:7", tail[1].Module);
        Assert.Equal("action:playstation:9", tail[2].Module);
        Assert.Equal("夜车", tail[1].Label);
        Assert.All(tail.Skip(1), row => Assert.False(row.IsSub)); // 原型里收藏电台与导航行同级
    }

    // 单测里 Tr.R 返回资源键:分区标题按键名比对
    private static string Section(string labelKey) => "§" + labelKey;

    private static string Key(CView.Shell.ViewModels.ShellNavItem item) => item.IsSection ? "§" + item.Label : item.Module;

    [Fact]
    public void Rows_CarryIcons_SectionsDoNot()
    {
        var items = MusicSidebarItems.Build([]);

        Assert.All(items.Where(i => !i.IsSection), row => Assert.False(string.IsNullOrEmpty(row.Icon)));
        Assert.All(items.Where(i => i.IsSection), section => Assert.Equal(string.Empty, section.Icon));
    }

    // —— 当前页 → 侧栏哪一行亮(与底部 Tab 同一条规则,原型 .nav button.active 只认当前视图键) ——

    [Theory]
    [InlineData(MusicPageState.Home, MusicSidebarItems.HomeAction)]
    [InlineData(MusicPageState.Search, MusicSidebarItems.SearchAction)]
    [InlineData(MusicPageState.Recent, MusicSidebarItems.RecentAction)]
    [InlineData(MusicPageState.Favorites, MusicSidebarItems.FavoritesAction)]
    [InlineData(MusicPageState.Radio, MusicSidebarItems.RadioAction)]
    [InlineData(MusicPageState.Library, "music")] // 曲库页归「本地曲库」
    [InlineData(MusicPageState.Albums, "music")]
    [InlineData(MusicPageState.Artists, "music")]
    [InlineData(MusicPageState.MostPlayed, "music")]
    [InlineData(MusicPageState.Playlists, MusicSidebarItems.PlaylistsAction)]
    [InlineData("playlist:5", MusicSidebarItems.PlaylistsAction)] // 歌单详情归「我的歌单」
    [InlineData(MusicPageState.AlbumDetail, null)] // 详情页没有一行亮着
    [InlineData(MusicPageState.ArtistDetail, null)]
    [InlineData(null, null)]
    public void CurrentAction_MapsThePageToItsSidebarRow(string? category, string? expected)
    {
        Assert.Equal(expected, MusicSidebarItems.CurrentAction(category));
    }
}
