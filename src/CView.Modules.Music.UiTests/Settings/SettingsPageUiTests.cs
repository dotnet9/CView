using Avalonia;
using Avalonia.Controls;
using CView.Modules.Music.Domain.Playback;
using CView.Modules.Music.Infrastructure.Playback;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.Views.Settings.Controls;
using CView.Shell.Theming;
using CView.Shell.ViewModels;
using ArcButton = TKCode.Arc.Button;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Settings;

/// <summary>
/// 设置页(原型 #settingsView)的真实交互:页头「← 返回」回进设置前所在的模块;两列设置网格(窄窗落单列);
/// 各卡的单键循环键真的点击生效,且与标题栏月亮钮 / 播放条上的键同一状态源;没开库时随库的卡不出现、网格不留洞。
/// 跑在真外壳 + 真开库链路上。
/// </summary>
public sealed class SettingsPageUiTests : MusicUiTests
{
    [Fact]
    public Task BackButton_ReturnsToTheModuleYouCameFrom() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        Assert.True(app.App.ShowSettings);
        Assert.Contains(HeadlessUi.Visible<TextBlock>(app.Window), t => t.Text == Tr.R(Lang.Settings.Title));

        await HeadlessUi.ClickAsync(app.Window, BackButton(app));

        Assert.Equal("music", app.App.CurrentModule);
        Assert.False(app.App.ShowSettings);

        await app.App.NavigateToAsync("ai");
        await app.OpenSettingsAsync();
        await HeadlessUi.ClickAsync(app.Window, BackButton(app));

        Assert.Equal("ai", app.App.CurrentModule);
    });

    [Fact]
    public Task ThemeKey_Cycles_AndFollowsTheTitleBarButton() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        var appearance = app.App.Appearance;
        var wasDark = appearance.IsDark;
        try
        {
            var key = RowKey(app.Window, Tr.R(wasDark ? Lang.Settings.ThemeDark : Lang.Settings.ThemeLight));
            await HeadlessUi.ClickAsync(app.Window, key);

            Assert.Equal(!wasDark, appearance.IsDark);
            Assert.Equal(Tr.R(wasDark ? Lang.Settings.ThemeLight : Lang.Settings.ThemeDark), HeadlessUi.TextOf(key));

            appearance.Set(ShellAppearance.Name(wasDark)); // 标题栏月亮钮走的就是这条路
            await HeadlessUi.SettleAsync(30);

            Assert.Equal(Tr.R(wasDark ? Lang.Settings.ThemeDark : Lang.Settings.ThemeLight), HeadlessUi.TextOf(key));
        }
        finally
        {
            appearance.Set(ShellAppearance.Name(wasDark)); // 全局主题还原,别的用例仍在产品默认的深色下跑
        }
    });

    [Fact]
    public Task PlayModeKey_SharesItsStateWithThePlayerBar() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        var player = app.App.NowPlaying!;
        player.Mode = MusicPlayMode.Loop;
        await app.OpenSettingsAsync();

        var key = RowKey(app.Window, Tr.R(Lang.Player.ModeLoop));
        await HeadlessUi.ClickAsync(app.Window, key);

        Assert.Equal(MusicPlayMode.OneLoop, player.Mode);
        Assert.Equal(Tr.R(Lang.Player.ModeOneLoop), HeadlessUi.TextOf(key));
        Assert.Equal(MusicPlayMode.OneLoop, new PlaybackSettingsStore(app.App.Settings).Load().Mode); // 落盘

        player.CycleModeCommand.Execute(null); // 播放条上那颗模式键
        await HeadlessUi.SettleAsync(30);

        Assert.Equal(Tr.R(Lang.Player.ModeShuffle), HeadlessUi.TextOf(key)); // 设置页键面跟上
    });

    [Fact]
    public Task DeskLyricsKeys_ToggleTheSameSwitchesAsTheBar() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        var player = app.App.NowPlaying!;
        player.ShowDeskLyrics = false;
        await app.OpenSettingsAsync();

        var lyricsKey = RowKey(app.Window, Tr.R(Lang.Settings.DeskLyricsOff));
        await HeadlessUi.ClickAsync(app.Window, lyricsKey);

        Assert.True(player.ShowDeskLyrics);
        Assert.Equal(Tr.R(Lang.Settings.DeskLyricsOn), HeadlessUi.TextOf(lyricsKey));

        player.ToggleDeskLyricsCommand.Execute(null); // 播放条上的「词」键
        await HeadlessUi.SettleAsync(30);

        Assert.Equal(Tr.R(Lang.Settings.DeskLyricsOff), HeadlessUi.TextOf(lyricsKey));

        var sizeKey = RowKey(app.Window, Tr.R(Lang.Settings.SizeMedium)); // 缺省中号
        await HeadlessUi.ClickAsync(app.Window, sizeKey);

        Assert.Equal(22, player.DeskLyricsFontSize);
        Assert.Equal(Tr.R(Lang.Settings.SizeLarge), HeadlessUi.TextOf(sizeKey));
    });

    [Fact]
    public Task LibraryCard_ShowsTheScanSummary_AndGoRescanJumpsToTheLibraryPage() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        var card = app.App.SettingsPage.Library!;
        var stats = app.App.MusicModule!.Library.Stats;
        Assert.StartsWith(app.MusicFolder, card.ScanSummary);
        Assert.Contains(stats.TracksText, card.ScanSummary);
        Assert.Contains(stats.SizeText, card.ScanSummary);

        // 扫描入口归一(与原型一致):设置页只剩「去扫描」跳转,扫描键本体在本地曲库页
        await HeadlessUi.ClickAsync(app.Window, RowKey(app.Window, Tr.R(Lang.Settings.GoRescan)));
        await HeadlessUi.SettleAsync();
        Assert.Equal("music", app.App.CurrentModule);
        Assert.Equal(MusicPageState.Library, app.App.MusicModule!.Page.Category);
    });

    [Fact]
    public Task Grid_IsTwoColumnsOnWideWindows_AndOneColumnOnNarrowOnes() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();

        var appearance = Card(app.Window, Tr.R(Lang.Settings.AppearanceSection));
        var library = Card(app.Window, Tr.R(Lang.Settings.LibrarySection));
        var sources = Card(app.Window, Tr.R(Lang.Settings.SourcesSection));
        var playback = Card(app.Window, Tr.R(Lang.Settings.PlaybackSection));

        // 宽窗(原型 > 1050px):外观 | 音乐库 同一行;在线音源 | 播放 落在下一行(原型卡序)
        Assert.Equal(TopLeft(appearance, app.Window).Y, TopLeft(library, app.Window).Y, 1);
        Assert.True(TopLeft(library, app.Window).X > TopLeft(appearance, app.Window).X);
        Assert.Equal(TopLeft(appearance, app.Window).X, TopLeft(sources, app.Window).X, 1);
        Assert.Equal(TopLeft(sources, app.Window).Y, TopLeft(playback, app.Window).Y, 1);
        Assert.True(TopLeft(sources, app.Window).Y > TopLeft(appearance, app.Window).Y);
        Assert.Equal(TopLeft(library, app.Window).X, TopLeft(playback, app.Window).X, 1);

        // 每一行只按该行最高的卡取高(原型 CSS Grid):小卡贴着内容,不被别行的高卡撑开;同一行的卡等高
        Assert.True(appearance.Bounds.Height < 200, $"外观卡应贴着内容,实际高 {appearance.Bounds.Height}");
        Assert.Equal(appearance.Bounds.Height, library.Bounds.Height, 1);
        Assert.Equal(sources.Bounds.Height, playback.Bounds.Height, 1);
        Assert.True(TopLeft(sources, app.Window).Y < TopLeft(appearance, app.Window).Y + appearance.Bounds.Height + 20);

        app.Window.Width = 1000; // 窄窗(原型 ≤ 1050px):落成单列
        await HeadlessUi.SettleAsync();

        Assert.Equal(TopLeft(appearance, app.Window).X, TopLeft(library, app.Window).X, 1);
        Assert.True(TopLeft(library, app.Window).Y > TopLeft(appearance, app.Window).Y);
        Assert.True(TopLeft(sources, app.Window).Y > TopLeft(library, app.Window).Y);
        Assert.True(TopLeft(playback, app.Window).Y > TopLeft(sources, app.Window).Y);
    });

    [Fact]
    public Task EveryRowIsOnlyAsTallAsItsTallestCard() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        var cards = HeadlessUi.Visible<SettingsCard>(app.Window).ToList();

        // 两列八张卡(外观 | 音乐库 / 在线音源 | 播放 / AI 助理 | 关于 / 本地语言模型 | MCP):四行各自的高度 = 该行最高的一张
        Assert.Equal(8, cards.Count);
        for (var row = 0; row < cards.Count; row += 2)
        {
            Assert.Equal(TopLeft(cards[row], app.Window).Y, TopLeft(cards[row + 1], app.Window).Y, 1);
            Assert.Equal(cards[row].Bounds.Height, cards[row + 1].Bounds.Height, 1);
            if (row >= 2)
            {
                Assert.True(TopLeft(cards[row], app.Window).Y >= BottomOf(cards[row - 2], app.Window) + 13); // 行间距 14
            }

        }

        Assert.True(cards[0].Bounds.Height < cards[4].Bounds.Height); // AI 助理卡那一行明显比外观那一行高
        Assert.True(cards[2].Bounds.Height < cards[4].Bounds.Height);

        static double BottomOf(Control card, TopLevel window) =>
            new Point(0, card.Bounds.Height).Transform(card.TransformToVisual(window) ?? Matrix.Identity).Y;
    });

    [Fact]
    public Task WithoutALibrary_TheLibraryCardsAreAbsent_AndTheGridHasNoHoles() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenSettingsAsync();

        var cards = HeadlessUi.Visible<SettingsCard>(app.Window).ToList();
        Assert.Equal(
        [
            Tr.R(Lang.Settings.AppearanceSection),
            Tr.R(Lang.Settings.AiSection),
            Tr.R(Lang.Settings.AboutSection),
            Tr.R(ShellLang.Settings.LocalLlmTitle),
            Tr.R(ShellLang.Settings.McpTitle),
        ], cards.Select(c => c.Title));
        Assert.Equal(TopLeft(cards[0], app.Window).Y, TopLeft(cards[1], app.Window).Y, 1); // 外观 | AI 助理 紧挨着排,不留洞
        Assert.True(TopLeft(cards[1], app.Window).X > TopLeft(cards[0], app.Window).X);
    });

    /// <summary>页头「← 返回」键(按它绑的命令认,不靠文案)。</summary>
    private static ArcButton BackButton(MusicTestApp app) =>
        HeadlessUi.Visible<ArcButton>(app.Window).Single(b => ReferenceEquals(b.Command, app.App.SettingsPage.BackCommand));

    /// <summary>按键面文字找设置行右侧的单键。</summary>
    private static ArcButton RowKey(TopLevel window, string text) =>
        HeadlessUi.Visible<ArcButton>(window).Single(b => b.Classes.Contains("setbtn") && HeadlessUi.TextOf(b) == text);

    private static SettingsCard Card(TopLevel window, string title) =>
        HeadlessUi.Visible<SettingsCard>(window).Single(c => c.Title == title);

    /// <summary>控件左上角在窗口里的位置(不同父级下的卡片之间也能比)。</summary>
    private static Point TopLeft(Control control, TopLevel window) =>
        new Point(0, 0).Transform(control.TransformToVisual(window) ?? Matrix.Identity);
}
