using CView.Infrastructure.Music;
using CView.Modules.Music.ViewModels.Pages;
using CView.Shell.ViewModels;
using MusicLang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using ShellTr = CView.Shell.Localization.Tr;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Shell;

/// <summary>
/// 卡带侧栏的结构(原型 .sidebar):「音乐」「我的音乐」两个固定区,有收藏才出现的「收藏电台」区。
/// 原型没有的两项库管理入口(添加本地音乐 / 添加在线源)作为次级行挂在「我的音乐」末尾;
/// 各音源的直达行不进侧栏——选源在电台页(来源芯片 + 我的电台源)。
/// 这里只决定有哪些行、什么顺序;点了做什么在外壳 VM 的 RunSidebarAction。
/// </summary>
public static class MusicSidebarItems
{
    /// <summary>音乐馆。</summary>
    public const string HomeAction = "action:cat:home";

    /// <summary>在线搜歌。</summary>
    public const string SearchAction = "action:opensearch";

    /// <summary>最近播放。</summary>
    public const string RecentAction = "action:cat:recent";

    /// <summary>我的收藏。</summary>
    public const string FavoritesAction = "action:cat:favorites";

    /// <summary>我的歌单。</summary>
    public const string PlaylistsAction = "action:cat:playlists";

    /// <summary>在线电台。</summary>
    public const string RadioAction = "action:cat:radio";

    /// <summary>「添加在线源」行(库操作子项,视图弹地址输入框)。</summary>
    public const string AddSourceRow = "addsource";

    /// <summary>收藏电台行的键(点击即播)。</summary>
    public static string PlayStationAction(long stationId) => $"action:playstation:{stationId}";

    /// <summary>
    /// 当前页对应侧栏哪一行(原型 .nav button.active 只认当前视图键):音乐馆 / 在线搜歌 / 最近播放 / 我的收藏 / 在线电台各是自己的行,
    /// 曲库页的四个 Tab 归「本地曲库」,歌单与歌单详情归「我的歌单」;专辑 / 歌手详情页与别的页面没有一行亮着。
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
            Section(Tr.R(MusicLang.Sidebar.MusicSection)),
            new(HomeAction, Tr.R(MusicLang.Home.Title), "Home"),
            new(SearchAction, Tr.R(MusicLang.Sidebar.OnlineSearch), "Globe"),
            new(RecentAction, Tr.R(MusicLang.Category.RecentlyPlayed), "History"),
            new(FavoritesAction, Tr.R(MusicLang.Category.Favorites), "Heart"),
            Section(Tr.R(MusicLang.Sidebar.LibrarySection)),
            new("music", Tr.R(MusicLang.Sidebar.LocalMusic), "LibraryBig"),
            new(PlaylistsAction, Tr.R(MusicLang.Category.Playlists), "ListMusic"),
            new(RadioAction, Tr.R(MusicLang.Category.Radio), "Radio"),
            new("addlibrary", Tr.R(MusicLang.Sidebar.AddLocalMusic), "FolderPlus", isSub: true),
            new(AddSourceRow, ShellTr.R(ShellLang.Sidebar.AddOnlineSource), "Plus", isSub: true),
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
