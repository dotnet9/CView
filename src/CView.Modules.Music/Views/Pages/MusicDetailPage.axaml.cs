using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.Modules.Music.ViewModels.Pages;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Pages;

/// <summary>详情页:视图只管对话框与文件选择,删除/重命名/收藏都在 <see cref="MusicDetailViewModel" />。</summary>
public partial class MusicDetailPage : UserControl
{
    public MusicDetailPage()
    {
        InitializeComponent();
    }

    /// <summary>「🗑 删除歌单」:二次确认后删(收录关系清理,音频文件不动)。</summary>
    private async void OnDeletePlaylist(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MusicDetailViewModel detail)
        {
            return;
        }

        var message = Tr.F(Lang.View.PlaylistDeleteConfirmFormat, detail.PlaylistName);
        if (await CView.Shell.Views.ConfirmWindow.ShowAsync(Tr.R(Lang.View.PlaylistDeleteTitle), message, this))
        {
            await detail.DeletePlaylistAsync();
        }
    }

    /// <summary>「✎ 重命名歌单」:输入新名,头图卡随重载跟随(M94)。</summary>
    private async void OnRenamePlaylist(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MusicDetailViewModel detail)
        {
            return;
        }

        var name = await CView.Shell.Views.PromptWindow.ShowAsync(
            Tr.R(Lang.View.RenamePlaylist), detail.PlaylistName, this,
            okText: Tr.R(Lang.View.CreatePlaylist), cancelText: Tr.R(Lang.View.Cancel));
        if (name is null)
        {
            return;
        }

        await detail.RenamePlaylistAsync(name);
    }

    /// <summary>「⬇ 导出 M3U」:当前歌单的曲目写成 M3U(M47;SaveFilePicker 先例对齐 TVView)。</summary>
    private async void OnExportPlaylist(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MusicDetailViewModel { Tracks.IsEmpty: false } detail
            || TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = detail.PlaylistName + ".m3u",
            DefaultExtension = "m3u",
        });
        if (file is null)
        {
            return;
        }

        var content = CView.Infrastructure.Music.M3UWriter.Write(
            detail.Tracks.Rows.Select(row => (row.Track.Title, row.Track.Artist, row.Track.DurationMs, row.Track.FilePath)).ToList());
        await using var stream = await file.OpenWriteAsync();
        using var writer = new System.IO.StreamWriter(stream);
        await writer.WriteAsync(content);
    }
}
