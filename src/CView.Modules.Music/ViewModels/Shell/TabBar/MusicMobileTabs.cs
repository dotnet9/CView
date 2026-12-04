using CView.Modules.Music.ViewModels.Pages;
using Lang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Shell.TabBar;

/// <summary>
/// 底部五 Tab 的结构(原型 .mobile-tabs:⌂ 音乐馆 / ⌕ 搜歌 / ▤ 曲库 / ◉ 电台 / ⚙ 设置)。
/// 这里只定有哪些、各去哪个页面、当前页对应哪一枚;点了怎么导航在外壳(与侧栏同一套导航管线)。
/// 原型的高亮是「视图键精确相等」:最近播放 / 收藏 / 歌单 / 详情 / 播放中心页没有一枚亮着。
/// </summary>
public static class MusicMobileTabs
{
    public const string Home = "home";

    public const string Search = "search";

    public const string Library = "library";

    public const string Radio = "radio";

    public const string Settings = "settings";

    public static IReadOnlyList<MusicTabItem> Build() =>
    [
        new(Home, "Home", () => Tr.R(Lang.Home.Title)),
        new(Search, "Search", () => Tr.R(Lang.View.SearchOnline)),
        new(Library, "LibraryBig", () => Tr.R(Lang.Tab.Library)),
        new(Radio, "Radio", () => Tr.R(Lang.Tab.Radio)),
        new(Settings, "Settings", () => Tr.R(ShellLang.Nav.Settings)),
    ];

    /// <summary>点了某枚 Tab 之后音乐页面该落在哪个分类(设置不是音乐页面,返回 null)。</summary>
    public static string? CategoryOf(string key) => key switch
    {
        Home => MusicPageState.Home,
        Search => MusicPageState.Search,
        Library => MusicPageState.Library,
        Radio => MusicPageState.Radio,
        _ => null,
    };

    /// <summary>当前页对应哪一枚;没有一枚对应返回 null(音乐页面没在台上,或放的是别的分类)。</summary>
    public static string? CurrentKey(string? category, bool musicPageShown, bool settingsShown)
    {
        if (settingsShown)
        {
            return Settings;
        }

        if (!musicPageShown || category is null)
        {
            return null;
        }

        // 曲库页的四个 Tab(歌曲 / 专辑 / 歌手 / 最常听)在原型里是同一个 library 视图。
        if (MusicPageState.IsLibraryTab(category))
        {
            return Library;
        }

        return category is Home or Search or Radio ? category : null;
    }
}
