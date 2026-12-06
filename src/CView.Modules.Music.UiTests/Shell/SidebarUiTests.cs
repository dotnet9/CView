using Avalonia.Controls;
using Avalonia.VisualTree;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Pages;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Shell;

/// <summary>
/// 侧栏(原型 .sidebar 定稿)在产品壳里的形态:扁平四项(首页 / 最近播放 / 我的收藏 / ⚙ 设置),
/// 本地曲库 / 我的歌单 / 在线电台入口已撤;点 ⚙ 设置行进设置页。
/// </summary>
public sealed class SidebarUiTests : MusicUiTests
{
    [Fact]
    public Task Sidebar_IsFlatFour_AndSettingsRow_OpensSettings() => Ui(async () =>
    {
        using var app = new MusicTestApp(productShell: true);
        await app.OpenAsync();

        var rows = HeadlessUi.Visible<Button>(app.Window)
            .Where(b => b.Classes.Contains("navrow")).ToList();
        var labels = rows.Select(HeadlessUi.TextOf).ToList();

        Assert.Equal(
        [
            Tr.R(Lang.Home.Title), // 首页
            Tr.R(Lang.Category.RecentlyPlayed), // 最近播放
            Tr.R(Lang.Category.Favorites), // 我的收藏
            Tr.R(ShellLang.Nav.Settings), // ⚙ 设置(标题栏齿轮已并入)
        ], labels);
        Assert.DoesNotContain(Tr.R(Lang.Sidebar.LocalMusic), labels); // 本地曲库入口已撤
        Assert.DoesNotContain(Tr.R(Lang.Sidebar.OnlineSearch), labels); // 在线搜歌入口已撤
        Assert.DoesNotContain(labels, l => l == Tr.R(Lang.Category.Radio)); // 在线电台入口已撤

        await HeadlessUi.ClickAsync(app.Window, rows[^1]); // ⚙ 设置行
        await HeadlessUi.SettleAsync();

        Assert.True(app.App.ShowSettings); // 进了设置页
    });

    [Fact]
    public Task SettingsRow_LightsUpWhileOnSettings_AndMusicRow_LightsUpOnHome() => Ui(async () =>
    {
        using var app = new MusicTestApp(productShell: true);
        await app.OpenAsync();

        var rows = HeadlessUi.Visible<Button>(app.Window)
            .Where(b => b.Classes.Contains("navrow")).ToList();
        Assert.True(rows[0].Classes.Contains("navcur")); // 开库落首页:首页行亮(产品高亮类 = 原型 .active 的 navcur)

        await HeadlessUi.ClickAsync(app.Window, rows[^1]); // ⚙ 设置
        await HeadlessUi.WaitUntilAsync(() => app.App.ShowSettings
            && rows[^1].Classes.Contains("navcur") // 设置行亮(产品高亮类 = 原型 .active 的 navcur)
            && !rows[0].Classes.Contains("navcur"));

        await HeadlessUi.ClickAsync(app.Window, rows[0]); // 回首页
        await HeadlessUi.WaitUntilAsync(() => !app.App.ShowSettings
            && rows[0].Classes.Contains("navcur")
            && !rows[^1].Classes.Contains("navcur"));
        Assert.Equal(MusicPageState.Home, app.App.MusicModule!.Page.Category);
    });
}
