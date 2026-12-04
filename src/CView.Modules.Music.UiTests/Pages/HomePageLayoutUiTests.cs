using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.Views.Controls;
using CView.Modules.Music.Views.Converters;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Pages;

/// <summary>
/// 音乐馆版式对照原型:Hero 大标题流式字号 clamp(32px, 3.4vw, 48px) 且行高跟着字号走、简介宽度、
/// 精选唱盘(真唱盘纹路 + 82px 封面含圈边)、专辑封面(渐变底 + 盒外投影不被裁)。
/// </summary>
public sealed class HomePageLayoutUiTests : MusicUiTests
{
    [Fact]
    public Task HeroTitle_SizeFollowsWindowWidth_AndLineHeightFollowsSize() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Home);
        var title = HeadlessUi.Visible<TextBlock>(ui.Window).Single(t => t.Name == "HeroTitle");

        Assert.Equal(ClampSizeConverter.Clamp(1360, 34, 0.04, 54), title.FontSize, 2); // clamp(34px, 4vw, 54px) → 54.4 封到 54
        Assert.Equal(title.FontSize * 1.08, title.LineHeight, 2);
        Assert.Equal(580, title.MaxWidth);
        Assert.Equal(-1.8, title.LetterSpacing);
        Assert.Equal(510, Tagline(ui).MaxWidth); // 原型 .hero-copy p 的 max-width

        ui.Window.Width = 800; // 窄窗:落到下限 34(4vw 在 ≤850px 都低于下限)
        await HeadlessUi.SettleAsync();
        Assert.Equal(34, title.FontSize, 2);
        Assert.Equal(34 * 1.08, title.LineHeight, 2);

        ui.Window.Width = 2400; // 宽窗:封顶
        await HeadlessUi.SettleAsync();
        Assert.Equal(54, title.FontSize, 2);
        Assert.Equal(54 * 1.08, title.LineHeight, 2);
    });

    [Fact]
    public Task FeatureArt_HasRealGrooves_AndCoverCountsItsRing() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Home);
        var art = HeadlessUi.Visible<Border>(ui.Window).Single(b => b.Name == "FeatureArt");
        var disc = art.GetVisualDescendants().OfType<Border>()
            .Single(b => ReferenceEquals(b.Background, VinylGrooveBrush.Feature));

        Assert.Equal(180, disc.Width);
        Assert.Equal(180, disc.Height);
        Assert.Equal(180, disc.CornerRadius.TopLeft);
        Assert.Equal("0 18 40 #88000000", disc.BoxShadow.ToString());
        Assert.True(VinylGrooveBrush.Feature.GradientStops.Count > 20); // 一圈圈铺出来的纹路,不是几圈假描边

        var cover = Assert.IsType<Border>(disc.Child); // 原型 .disc img:82px 含 5px 圈边(盒模型 border-box)
        Assert.Equal(82, cover.Width);
        Assert.Equal(5, cover.BorderThickness.Left);
        Assert.True(cover.ClipToBounds);
    });

    [Fact]
    public Task AlbumCover_HasGradientAndOuterShadow_PlaceholderGlyphIsSoftWhite() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Home);
        var cover = HeadlessUi.Visible<Border>(ui.Window).First(b => b.Classes.Contains("cardcover"));

        Assert.IsType<LinearGradientBrush>(cover.Background);
        Assert.False(cover.ClipToBounds); // 投影画在盒外,裁圆角的是里层
        Assert.NotNull(cover.BoxShadow);

        var glyph = cover.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "♫");
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(glyph.Foreground);
        Assert.Equal(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF), brush.Color);
        Assert.Equal(1, glyph.Opacity);
    });

    private static TextBlock Tagline(MusicUiWindow ui) =>
        HeadlessUi.Visible<TextBlock>(ui.Window).Single(t => t.Text == Tr.R(Lang.Home.HeroTagline));
}
