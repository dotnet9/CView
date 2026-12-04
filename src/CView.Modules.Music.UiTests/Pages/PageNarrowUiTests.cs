using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.Views.Controls;
using CView.Modules.Music.Views.Pages;
using Xunit;
using ArcButton = TKCode.Arc.Button;

namespace CView.Modules.Music.UiTests.Pages;

/// <summary>
/// 页面窄档版面(原型 .hero 单列与 .radio-toolbar 折行):窄档首页 hero 收单列(文案在上、唱盘垫底,唱盘最小高 180),
/// 电台过滤条收单列(搜索键垫底);档位沿页面区上的 MusicTiers 级联,测试直接在页上设附加属性。
/// </summary>
public sealed class PageNarrowUiTests : MusicUiTests
{
    [Fact]
    public Task NarrowTier_StacksTheHero_AndWrapsTheRadioFilter() => Ui(async () =>
    {
        var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Home);
        var page = ui.Window.GetVisualDescendants().OfType<MusicHomePage>().Single();

        // 宽档基线:两栏,唱盘列在文案右侧
        var hero = page.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "HeroGrid");
        var copy = page.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "HeroCopy");
        var art = page.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FeatureArt");
        var copyPos = copy.TranslatePoint(new Point(0, 0), ui.Window)!.Value;
        Assert.True(copyPos.X < art.Bounds.Width, "宽档:文案列在左");

        MusicTiers.SetIsNarrow(page, true);
        await HeadlessUi.SettleAsync(200);

        // 窄档:文案在上、唱盘垫底,唱盘最小高 180
        var copyTop = copy.TranslatePoint(new Point(0, 0), ui.Window)!.Value.Y;
        var artTop = art.TranslatePoint(new Point(0, 0), ui.Window)!.Value.Y;
        Assert.True(artTop >= copyPos.Y + copy.Bounds.Height, "窄档:唱盘垫在文案下面");
        Assert.Equal(180.0, art.MinHeight);

        // 电台过滤条:窄档搜索键垫底
        await ui.GoToAsync(MusicPageState.Radio);
        var radioPage = ui.Window.GetVisualDescendants().OfType<MusicRadioPage>().Single();
        MusicTiers.SetIsNarrow(radioPage, true);
        await HeadlessUi.SettleAsync(200);
        var bar = radioPage.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "FilterBar");
        var input = bar.GetVisualDescendants().OfType<TextBox>().First();
        var search = bar.GetVisualDescendants().OfType<ArcButton>().First(b => b.Classes.Contains("primarybtn"));
        var inputBottom = input.TranslatePoint(new Point(0, input.Bounds.Height), ui.Window)!.Value.Y;
        var searchTop = search.TranslatePoint(new Point(0, 0), ui.Window)!.Value.Y;
        Assert.True(searchTop >= inputBottom, "窄档:搜索键垫在输入框下面");
    });
}
