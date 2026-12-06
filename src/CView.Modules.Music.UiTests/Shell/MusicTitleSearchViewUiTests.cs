using Avalonia.Controls;
using Avalonia.VisualTree;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Shell;
using CView.Modules.Music.Views.Shell;
using TKCode.Arc;
using Xunit;
using ArcButton = TKCode.Arc.Button;
using ArcInput = TKCode.Arc.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Shell;

/// <summary>
/// 标题栏居中搜索簇(原型 .titlebar-search/.search-pop)的界面行为:点击输入框弹联想层
/// (曲库源行 + 最近词),输入即联想(点行直接播放),切电台档收起曲库源行、占位切换。
/// </summary>
public sealed class MusicTitleSearchViewUiTests : MusicUiTests
{
    /// <summary>把搜索簇装进真窗口:模块 VM 用真库(种子三首),提交回调只记词(导航是宿主的事)。</summary>
    private static async Task<(MusicUiWindow Ui, TitleSearchViewModel Vm, List<string> MusicSubmitted)> HostAsync()
    {
        var ui = new MusicUiWindow();
        var musicSubmitted = new List<string>();
        var vm = new TitleSearchViewModel(ui.Module.Search, ui.Module.Radio,
            q => { musicSubmitted.Add(q); return Task.CompletedTask; }, _ => { });
        var view = new MusicTitleSearchView { DataContext = vm };
        ui.Window.Content = view;
        await HeadlessUi.SettleAsync();
        return (ui, vm, musicSubmitted);
    }

    private static ArcInput InputOf(MusicUiWindow ui) =>
        ui.Window.GetVisualDescendants().OfType<ArcInput>().First(b => b.Name == "QueryInput");

    private static Border PopupOf(MusicUiWindow ui) =>
        ui.Window.GetVisualDescendants().OfType<Border>().Single(c => c.Classes.Contains("searchpop"));

    private static List<ComboBox> SourceBoxes(MusicUiWindow ui) =>
        ui.Window.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEffectivelyVisible).ToList();

    private static RadioButton RadioScopeOf(MusicUiWindow ui) =>
        ui.Window.GetVisualDescendants().OfType<RadioButton>()
            .First(c => c.Classes.Contains("scopeopt") && c.Content?.ToString() == Tr.R(Lang.Search.ScopeRadio));

    [Fact]
    public Task ClickInput_OpensPopup_WithCatalogSourceRow_AndRecentWords() => Ui(async () =>
    {
        var (ui, vm, _) = await HostAsync();
        await ui.Module.Search.RunSearchAsync("歌A"); // 记一条历史

        await HeadlessUi.ClickAsync(ui.Window, InputOf(ui));
        await HeadlessUi.SettleAsync();

        Assert.True(vm.PopupOpen);
        Assert.True(PopupOf(ui).IsVisible);
        Assert.Single(SourceBoxes(ui)); // 音乐档:曲库源下拉可见(默认 QQ 音乐)
        Assert.Equal("tencent", SourceBoxes(ui)[0].SelectedValue);
        Assert.Single(HeadlessUi.Visible<TextBlock>(ui.Window).Where(t => t.Text == "歌A")); // 最近词行(ToolTip 承载全词)
    });

    [Fact]
    public Task Typing_ProducesSuggestions_ClickPlaysDirectly() => Ui(async () =>
    {
        var (ui, vm, musicSubmitted) = await HostAsync();
        MusicPlayRequestedEvent? played = null;
        ui.Library.Bus.Subscribe<MusicPlayRequestedEvent>(e => played = e);
        await ui.Module.Search.RunSearchAsync("歌"); // 结果三行入页

        var input = InputOf(ui);
        await HeadlessUi.ClickAsync(ui.Window, input);
        await HeadlessUi.TypeIntoAsync(ui.Window, input, "歌A");
        await HeadlessUi.SettleAsync();

        Assert.Equal("歌A", vm.Text);
        var row = Assert.Single(vm.Suggestions);
        Assert.Equal("歌A", ((ViewModels.Rows.SearchResultRowViewModel)row).Title);

        var playKey = HeadlessUi.Visible<ArcButton>(ui.Window)
            .First(b => b.DataContext == row); // 联想行本体(点行即播)
        await HeadlessUi.ClickAsync(ui.Window, playKey);
        await HeadlessUi.SettleAsync();

        Assert.False(vm.PopupOpen);
        Assert.NotNull(played); // 直接播放:走总线到播放中心
        Assert.Equal(3, played!.Items.Count); // 整结果列入队
        Assert.Equal(0, played.StartIndex); // 从点中的那行(第 0 位)起播
        Assert.Empty(musicSubmitted); // 点结果不是提交
    });

    [Fact]
    public Task RadioScope_HidesCatalogSourceRow_AndSwitchesPlaceholder() => Ui(async () =>
    {
        var (ui, vm, _) = await HostAsync();
        await HeadlessUi.ClickAsync(ui.Window, InputOf(ui));
        await HeadlessUi.SettleAsync();
        Assert.Single(SourceBoxes(ui)); // 音乐档:曲库源行在

        await HeadlessUi.ClickAsync(ui.Window, RadioScopeOf(ui));
        await HeadlessUi.SettleAsync();

        Assert.Equal(TitleSearchViewModel.ScopeRadio, vm.Scope);
        Assert.True(vm.IsRadioScope);
        Assert.Empty(SourceBoxes(ui)); // 电台档:曲库源行收起
        Assert.Equal(Tr.R(Lang.Search.TitlebarRadioPlaceholder), InputOf(ui).PlaceholderText); // 占位随档切换
        Assert.True(PopupOf(ui).IsVisible); // 切档弹层仍在,内容按新档重算
    });
}
