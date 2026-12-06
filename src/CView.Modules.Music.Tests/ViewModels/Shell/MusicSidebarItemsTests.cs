using CView.Infrastructure.Music;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Shell;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;

namespace CView.Modules.Music.Tests.ViewModels.Shell;

/// <summary>
/// 侧栏结构对照原型定稿:扁平四项——首页 / 最近播放 / 我的收藏 / 设置(⚙,标题栏齿轮已并入),
/// 「收藏电台」区随收藏出现;本地曲库 / 我的歌单 / 在线电台三入口已撤(入口在首页快捷卡与标题栏搜索)。
/// </summary>
public sealed class MusicSidebarItemsTests
{
    [Fact]
    public void WithoutFavorites_BuildsTheFlatFour_InPrototypeOrder()
    {
        var items = MusicSidebarItems.Build([]);

        Assert.Equal(
        [
            MusicSidebarItems.HomeAction,
            MusicSidebarItems.RecentAction,
            MusicSidebarItems.FavoritesAction,
            MusicSidebarItems.SettingsAction, // ⚙ 设置在「我的收藏」下侧
        ], items.Select(Key).ToList());
        Assert.All(items, i => Assert.False(i.IsSection)); // 无分组标签(「音乐」「我的音乐」已撤)
        Assert.All(items, i => Assert.False(string.IsNullOrEmpty(i.Icon))); // 每行带图标(设置 = ⚙)
        Assert.Equal("Settings", items[^1].Icon);
    }

    [Fact]
    public void RemovedEntries_AreGone_FromTheSidebar()
    {
        var items = MusicSidebarItems.Build([]);

        Assert.DoesNotContain(items, i => i.Module == MusicSidebarItems.SearchAction); // 在线搜歌入口已撤
        Assert.DoesNotContain(items, i => i.Module == "music"); // 本地曲库入口已撤
        Assert.DoesNotContain(items, i => i.Module == MusicSidebarItems.PlaylistsAction); // 我的歌单入口已撤
        Assert.DoesNotContain(items, i => i.Module == MusicSidebarItems.RadioAction); // 在线电台入口已撤
        Assert.DoesNotContain(items, i => i.Label == Tr(Lang.Sidebar.MusicSection)); // 分组标签已撤
        Assert.DoesNotContain(items, i => i.Label == Tr(Lang.Sidebar.LibrarySection));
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
        Assert.All(tail.Skip(1), row => Assert.False(row.IsSub));
    }

    // 单测里 Tr.R 返回资源键:分区标题按键名比对
    private static string Section(string labelKey) => "§" + labelKey;

    private static string Tr(string labelKey) => CView.Shell.Localization.Tr.R(labelKey);

    private static string Key(CView.Shell.ViewModels.ShellNavItem item) => item.IsSection ? "§" + item.Label : item.Module;

    // —— 当前页 → 侧栏哪一行亮(与底部 Tab 同一条规则,原型 .nav button.active 只认当前视图键) ——

    [Theory]
    [InlineData(MusicPageState.Home, MusicSidebarItems.HomeAction)]
    [InlineData(MusicPageState.Search, MusicSidebarItems.SearchAction)]
    [InlineData(MusicPageState.Recent, MusicSidebarItems.RecentAction)]
    [InlineData(MusicPageState.Favorites, MusicSidebarItems.FavoritesAction)]
    [InlineData(MusicPageState.Radio, MusicSidebarItems.RadioAction)]
    [InlineData(MusicPageState.Library, "music")] // 曲库页归「本地曲库」(行已撤:落在该页没有一行亮)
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

    [Fact]
    public void SettingsLabel_UsesTheShellNavResource()
    {
        var items = MusicSidebarItems.Build([]);

        Assert.Equal(CView.Shell.Localization.Tr.R(ShellLang.Nav.Settings), items[^1].Label); // ⚙ 设置(与原齿轮同一文案)
    }
}
