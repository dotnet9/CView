using Avalonia.Controls;
using Avalonia.VisualTree;
using CView.Modules.Music.UiTests.Support;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Rows.Cards;
using CView.Modules.Music.Views.Controls;
using Xunit;
using ArcButton = TKCode.Arc.Button;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.UiTests.Pages;

/// <summary>
/// 详情页(原型 #detailView)的动作行:每颗键是「字形 + 文字」,按详情类型出哪些键——
/// 专辑 = ▶ 播放全部 + ♡ 收藏;歌手 = 只有播放全部;歌单 = 再加 ✎ 重命名歌单 + ⬇ 导出 M3U + 🗑 删除歌单。
/// </summary>
public sealed class DetailPageUiTests : MusicUiTests
{
    [Fact]
    public Task AlbumDetail_OffersPlayAllAndFavorite_WithThePrototypeGlyphs() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Albums);
        await HeadlessUi.ClickAsync(ui.Window, HeadlessUi.Visible<Button>(ui.Window).First(b => b.CommandParameter is AlbumCardViewModel));

        Assert.Equal(MusicPageState.AlbumDetail, ui.Page.Category);
        Assert.Equal(["▶ " + Tr.R(Lang.View.PlayAll), "♡ " + Tr.R(Lang.Detail.Favorite)], ActionLabels(ui));
    });

    [Fact]
    public Task ArtistDetail_OffersPlayAllOnly() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        await ui.GoToAsync(MusicPageState.Artists);
        await HeadlessUi.ClickAsync(ui.Window, HeadlessUi.Visible<Button>(ui.Window).First(b => b.CommandParameter is ArtistCardViewModel));

        Assert.Equal(MusicPageState.ArtistDetail, ui.Page.Category);
        Assert.Equal(["▶ " + Tr.R(Lang.View.PlayAll)], ActionLabels(ui));
    });

    [Fact]
    public Task PlaylistDetail_OffersRenameExportAndDelete_BesidesPlayAllAndFavorite() => Ui(async () =>
    {
        using var ui = new MusicUiWindow();
        var playlist = ui.Library.Database.CreatePlaylist("夜听");
        ui.Page.Category = $"{MusicPageState.PlaylistDetailPrefix}{playlist.Id}";
        await HeadlessUi.SettleAsync();

        Assert.Equal(
        [
            "▶ " + Tr.R(Lang.View.PlayAll),
            "♡ " + Tr.R(Lang.Detail.Favorite),
            "✎ " + Tr.R(Lang.View.RenamePlaylist),
            "⬇ " + Tr.R(Lang.View.ExportPlaylist),
            "🗑 " + Tr.R(Lang.View.DeletePlaylist),
        ], ActionLabels(ui));
    });

    /// <summary>动作行每颗键的键面(键里的文字自左至右拼起来:「字形 文字」)。</summary>
    private static List<string> ActionLabels(MusicUiWindow ui) =>
        HeadlessUi.Visible<ArcButton>(ui.Window)
            .Where(b => b.Content is MusicGlyphLabel)
            .Select(b => string.Join(" ", b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)))
            .ToList();
}
