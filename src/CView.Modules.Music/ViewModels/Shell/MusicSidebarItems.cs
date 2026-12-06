using CView.Infrastructure.Music;
using CView.Modules.Music.ViewModels.Pages;
using CView.Shell.ViewModels;
using MusicLang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Shell;

/// <summary>
/// 卡带侧栏的结构(原型定稿):扁平四项——首页 / 最近播放 / 我的收藏 / 设置(⚙,标题栏齿轮已并入),
/// 有收藏才出现的「收藏电台」区。本地曲库 / 我的歌单 / 在线电台页保留(入口在首页快捷卡与标题栏搜索),不再占侧栏。
/// 这里只决定有哪些行、什么顺序;点了做什么在外壳 VM 的 RunSidebarAction。
/// </summary>
public static class MusicSidebarItems
{
    /// <summary>首页。</summary>
    public const string HomeAction = "action:cat:home";

    /// <summary>在线搜歌结果页(首页「探索更多」等仍指向它;入口以标题栏搜索为主)。</summary>
    public const string SearchAction = "action:opensearch";

    /// <summary>最近播放。</summary>
    public const string RecentAction = "action:cat:recent";

    /// <summary>我的收藏。</summary>
    public const string FavoritesAction = "action:cat:favorites";

    /// <summary>我的歌单(页面保留;入口在首页快捷卡)。</summary>
    public const string PlaylistsAction = "action:cat:playlists";

    /// <summary>在线电台(页面保留;入口在首页快捷卡与标题栏电台搜索)。</summary>
    public const string RadioAction = "action:cat:radio";

    /// <summary>设置(壳层标签页,⚙;原型定稿:侧栏「我的收藏」下侧,标题栏齿轮已移除)。</summary>
    public const string SettingsAction = "action:shell:settings";

    /// <summary>收藏电台行的键(点击即播)。</summary>
    public static string PlayStationAction(long stationId) => $"action:playstation:{stationId}";

    /// <summary>
    /// 当前页对应侧栏哪一行(原型 .nav button.active 只认当前视图键):首页 / 最近播放 / 我的收藏 / 设置各是自己的行,
    /// 曲库页的四个 Tab 归「本地曲库」、歌单页归「我的歌单」、电台页归「在线电台」——这三行已不在侧栏,落在这些页就没有一行亮着。
    /// </summary>
    public static string? CurrentAction(string? category)
    {
        if (category is null)
        {
            return null;
        }

        if (MusicPageState.IsLibraryTab(category))
        {
            return "music"; // 「本地曲库」行的模块键
        }

        if (category == MusicPageState.Playlists || MusicPageState.IsPlaylistDetail(category))
        {
            return PlaylistsAction;
        }

        return category switch
        {
            MusicPageState.Home => HomeAction,
            MusicPageState.Search => SearchAction,
            MusicPageState.Recent => RecentAction,
            MusicPageState.Favorites => FavoritesAction,
            MusicPageState.Radio => RadioAction,
            _ => null,
        };
    }

    public static List<ShellNavItem> Build(IReadOnlyList<MusicStation> favoriteStations)
    {
        var items = new List<ShellNavItem>
        {
            new(HomeAction, Tr.R(MusicLang.Home.Title), "Home"),
            new(RecentAction, Tr.R(MusicLang.Category.RecentlyPlayed), "History"),
            new(FavoritesAction, Tr.R(MusicLang.Category.Favorites), "Heart"),
            new(SettingsAction, Tr.R(ShellLang.Nav.Settings), "Settings"), // ⚙ 壳层设置(原型:侧栏「我的收藏」下侧)
        };

        // 收藏电台:动态分区,点击即播(收藏是日常听电台的入口)。
        if (favoriteStations.Count > 0)
        {
            items.Add(Section(Tr.R(MusicLang.Sidebar.FavoriteStations)));
            items.AddRange(favoriteStations.Select(station =>
                new ShellNavItem(PlayStationAction(station.Id), station.Name, "Heart")));
        }

        return items;
    }

    private static ShellNavItem Section(string label) => new("", label, "", isSection: true);
}
