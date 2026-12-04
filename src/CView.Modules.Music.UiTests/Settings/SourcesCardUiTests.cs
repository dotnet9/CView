using Avalonia;
using Avalonia.Controls;
using System.Windows.Input;
using Avalonia.VisualTree;
using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Settings.Cards;
using CView.Shell.Views;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using ArcButton = TKCode.Arc.Button;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using ShellLang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Settings;

/// <summary>
/// 设置页「在线音源」卡的真实交互(原型:源行出「已连接」或「重拉」,一行一按钮「添加…」):
/// 点「添加…」原地展开表单,输入地址点「添加」真的入库出行;没过留在表单里说明原因;「取消」收起;
/// 类型芯片定源类型;删除要过确认弹窗;「重拉全部源」跑一遍落状态行。
/// </summary>
public sealed class SourcesCardUiTests : MusicUiTests
{
    private const string Unreachable = "http://127.0.0.1:9";

    [Fact]
    public Task OnlineSourcesShowConnected_FailedOnesShowRepull_AndDescriptionsCarryTheStationCount() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await AddAsync(app, "好台", LocalM3u(app, stations: 2)); // 本地清单拉得到 → 已连接、2 个站点
        await AddAsync(app, "坏台", Unreachable + "/broken.m3u"); // 不可达 → 上次拉取失败
        await app.OpenSettingsAsync();

        var card = Card(app);
        var window = app.Window;
        Assert.Equal(2, card.Rows.Count);
        Assert.Equal(1, Texts(window).Count(t => t == Tr.R(Lang.Sidebar.SourceConnected))); // 只有在线的那个源出「已连接」
        Assert.Contains(RadioDescription(stations: 2, failed: false), Texts(window));
        Assert.Contains(RadioDescription(stations: 0, failed: true), Texts(window));

        var dots = HeadlessUi.Visible<Ellipse>(window).Where(e => e.Classes.Contains("sourcedot")).ToList();
        Assert.Equal(2, dots.Count);
        Assert.DoesNotContain("off", dots[card.Rows.IndexOf(card.Rows.Single(r => r.Name == "好台"))].Classes); // 在线:品牌色点
        Assert.Contains("off", dots[card.Rows.IndexOf(card.Rows.Single(r => r.Name == "坏台"))].Classes); // 失败:灰点

        var failed = card.Rows.Single(r => r.Name == "坏台");
        Assert.True(failed.ShowRepull);
        Assert.NotNull(Key(window, Tr.R(Lang.Settings.Repull), failed.RepullCommand)); // 失败的源才在行里出「重拉」
        var online = card.Rows.Single(r => r.Name == "好台");
        Assert.False(online.ShowRepull);
        Assert.DoesNotContain(HeadlessUi.Visible<ArcButton>(window), b => ReferenceEquals(b.Command, online.RepullCommand));
    });

    [Fact]
    public Task AddKeyOpensTheForm_AndABadAddressIsKeptOnScreenWithTheReason() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        var card = Card(app);
        Assert.False(card.IsAdding);
        Assert.DoesNotContain(HeadlessUi.Visible<TextBox>(app.Window), b => b.PlaceholderText == AddressPlaceholder);

        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceButton)));

        Assert.True(card.IsAdding);
        await HeadlessUi.TypeIntoAsync(app.Window, AddressBox(app.Window), "abc");
        Assert.Equal("abc", card.Form.Url); // 输入真的进了表单
        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceConfirm)));

        Assert.True(card.IsAdding); // 没过:表单留着
        Assert.Equal(Tr.R(Lang.Status.SourceUrlInvalid), card.Form.Hint);
        Assert.Contains(Tr.R(Lang.Status.SourceUrlInvalid), Texts(app.Window)); // 原因就写在表单里
        Assert.Empty(card.Rows);
        Assert.Empty(app.App.Session!.Music.GetSources());
    });

    [Fact]
    public Task AddingAGoodAddress_PutsTheRowIn_AndFoldsTheFormAway() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        var card = Card(app);

        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceButton)));
        await HeadlessUi.TypeIntoAsync(app.Window, NameBox(app.Window), "新台");
        await HeadlessUi.TypeIntoAsync(app.Window, AddressBox(app.Window), Unreachable + "/new.m3u");
        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceConfirm)));
        await HeadlessUi.WaitUntilAsync(() => !card.IsAdding);

        Assert.False(card.IsAdding); // 成了就收起
        var row = Assert.Single(card.Rows);
        Assert.Equal("新台", row.Name);
        Assert.Equal(MusicSourceKinds.M3u, row.Source.Kind);
        Assert.Contains("新台", Texts(app.Window));
        Assert.Equal(string.Empty, card.Form.Name);
        Assert.Equal(string.Empty, card.Form.Url);
        Assert.DoesNotContain(HeadlessUi.Visible<TextBox>(app.Window), b => b.PlaceholderText == AddressPlaceholder);
        Assert.Equal("新台", Assert.Single(app.App.Session!.Music.GetSources()).Name);
    });

    [Fact]
    public Task CancelFoldsTheFormAway_AndForgetsWhatWasTyped() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        var card = Card(app);

        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceButton)));
        await HeadlessUi.TypeIntoAsync(app.Window, AddressBox(app.Window), Unreachable + "/x.m3u");
        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.View.Cancel)));

        Assert.False(card.IsAdding);
        Assert.Equal(string.Empty, card.Form.Url);
        Assert.Empty(card.Rows);

        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceButton))); // 再展开是干净的

        Assert.True(card.IsAdding);
        Assert.Equal(string.Empty, AddressBox(app.Window).Text);
    });

    [Fact]
    public Task PickingATypeChip_SetsTheKindOfTheSourceYouAdd() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await app.OpenSettingsAsync();
        var card = Card(app);

        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceButton)));
        var chip = HeadlessUi.Visible<ArcButton>(app.Window).Single(b => HeadlessUi.TextOf(b) == Tr.R(Lang.Sidebar.KindMusicApi));
        Assert.False(HeadlessUi.IsCurrentChip(chip));
        await HeadlessUi.ClickIntoViewAsync(app.Window, chip);

        Assert.True(HeadlessUi.IsCurrentChip(chip));
        Assert.Equal(MusicSourceKinds.MusicApi, card.Form.Kind);
        await HeadlessUi.TypeIntoAsync(app.Window, AddressBox(app.Window), Unreachable + "/api");
        await HeadlessUi.ClickIntoViewAsync(app.Window, Key(app.Window, Tr.R(Lang.Settings.AddSourceConfirm)));
        await HeadlessUi.WaitUntilAsync(() => !card.IsAdding);

        Assert.Equal(MusicSourceKinds.MusicApi, Assert.Single(card.Rows).Source.Kind);
    });

    [Fact]
    public Task RemovingASource_AsksFirst_AndOnlyRemovesAfterYouConfirm() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await AddAsync(app, "要删的", Unreachable + "/gone.m3u");
        await app.OpenSettingsAsync();
        var card = Card(app);
        Assert.Single(card.Rows);
        var remove = HeadlessUi.Visible<ArcButton>(app.Window).Single(b => HeadlessUi.TextOf(b) == Tr.R(Lang.Settings.RemoveSource));

        await HeadlessUi.ClickIntoViewAsync(app.Window, remove); // 先取消:源还在
        var dialog = await WaitForConfirmAsync(app);
        Assert.Equal(Tr.R(Lang.Status.RemoveSourceTitle), dialog.Title);
        await HeadlessUi.ClickIntoViewAsync(dialog, DialogKey(dialog, Tr.R(ShellLang.Confirm.Cancel)));
        await HeadlessUi.WaitUntilAsync(() => app.Window.OwnedWindows.OfType<ConfirmWindow>().Any() is false);
        Assert.Single(card.Rows);

        await HeadlessUi.ClickIntoViewAsync(app.Window, remove); // 再确认:删掉
        dialog = await WaitForConfirmAsync(app);
        await HeadlessUi.ClickIntoViewAsync(dialog, DialogKey(dialog, Tr.R(ShellLang.Confirm.Ok)));
        await HeadlessUi.WaitUntilAsync(() => card.Rows.Count == 0);

        Assert.Empty(card.Rows);
        Assert.Empty(app.App.Session!.Music.GetSources());
    });

    [Fact]
    public Task TheRepullAllKey_RunsThePull_AndReportsInTheStatusBar() => Ui(async () =>
    {
        using var app = new MusicTestApp();
        await app.OpenAsync();
        await AddAsync(app, "待重拉", Unreachable + "/list.m3u");
        await app.OpenSettingsAsync();
        var card = Card(app);
        var key = Key(app.Window, Tr.R(Lang.Settings.Repull), card.RefreshAllCommand);
        Assert.NotNull(key); // 行里的「重拉」绑的是那一行,这一颗才绑「重拉全部源」

        await HeadlessUi.ClickIntoViewAsync(app.Window, key);
        await HeadlessUi.WaitUntilAsync(() => app.App.MusicModule!.StatusLine == Tr.F(Lang.Status.PullDoneFormat, 0));

        Assert.False(card.IsBusy);
        Assert.Equal(MusicSourceStatus.Failed, Assert.Single(card.Rows).Status); // 仍不可达:还是失败态,键还在
        Assert.Contains(HeadlessUi.Visible<ArcButton>(app.Window), b => HeadlessUi.TextOf(b) == Tr.R(Lang.Settings.Repull)
            && !ReferenceEquals(b.Command, card.RefreshAllCommand));
    });

    private static SourcesCard Card(MusicTestApp app) => app.App.SettingsPage.Sources!;

    private static string AddressPlaceholder => Tr.R(Lang.Settings.SourceAddressPlaceholder);

    /// <summary>本地清单地址(零网络):几行就拉到几个站点。</summary>
    private static string LocalM3u(MusicTestApp app, int stations)
    {
        var path = Path.Combine(app.Root, "radio.m3u");
        File.WriteAllLines(path,
        [
            "#EXTM3U",
            .. Enumerable.Range(1, stations).Select(i => $"#EXTINF:-1,电台 {i}\nhttp://radio{i}.example/stream"),
        ]);
        return new Uri(path).ToString();
    }

    private static async Task AddAsync(MusicTestApp app, string name, string url, string kind = MusicSourceKinds.M3u) =>
        await app.App.MusicModule!.SourceList.AddConfiguredAsync(new MusicSourceConfig(name, kind, url));

    private static string RadioDescription(int stations, bool failed) =>
        string.Join(" · ", new[]
        {
            Tr.R(Lang.Sidebar.SourceCategoryRadio),
            Tr.R(Lang.Sidebar.SourceNoteM3u),
            stations > 0 ? Tr.F(Lang.Sidebar.SourceStationsFormat, stations) : null,
            failed ? Tr.R(Lang.Sidebar.SourceFailedLastPull) : null,
        }.Where(part => part is not null));

    private static string[] Texts(TopLevel window) =>
        [.. HeadlessUi.Visible<TextBlock>(window).Select(t => t.Text ?? string.Empty)];

    private static TextBox NameBox(TopLevel window) =>
        HeadlessUi.Visible<TextBox>(window).Single(b => b.PlaceholderText == Tr.R(Lang.View.SourceNamePlaceholder));

    private static TextBox AddressBox(TopLevel window) =>
        HeadlessUi.Visible<TextBox>(window).Single(b => b.PlaceholderText == AddressPlaceholder);

    /// <summary>按键面文字找键;给了命令就再按命令认(「重拉」在失败行与「重拉全部源」行各有一颗)。</summary>
    private static ArcButton Key(TopLevel window, string text, ICommand? command = null) =>
        HeadlessUi.Visible<ArcButton>(window).Single(b => HeadlessUi.TextOf(b) == text && (command is null || ReferenceEquals(b.Command, command)));

    private static ArcButton DialogKey(TopLevel dialog, string text) =>
        dialog.GetVisualDescendants().OfType<ArcButton>().Single(b => HeadlessUi.TextOf(b) == text);

    private static async Task<ConfirmWindow> WaitForConfirmAsync(MusicTestApp app)
    {
        await HeadlessUi.WaitUntilAsync(() => app.Window.OwnedWindows.OfType<ConfirmWindow>().Any());
        await HeadlessUi.SettleAsync(); // 窗口刚建出来模板还没套:等按钮画出来
        return app.Window.OwnedWindows.OfType<ConfirmWindow>().Single();
    }
}
