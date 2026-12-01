using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.Modules.Music.ViewModels;
using Tr = CView.Shell.Localization.Tr;
using Lang = CView.Modules.Music.Localization.Language;

namespace CView.Modules.Music.Views;

/// <summary>音乐面板:曲库/专辑/歌手/电台四视图 + 播放条;交互直达 MusicViewModel。</summary>
public partial class MusicView : UserControl
{
    private MusicViewModel? Vm => DataContext as MusicViewModel;

    public MusicView()
    {
        InitializeComponent();
    }

    /// <summary>归组芯片(SelectedCategory 走命令;专辑/歌手/电台直达)。</summary>
    private void OnCategoryClicked(object? sender, RoutedEventArgs e)
    {
        // 芯片走 SelectCategoryCommand;此处理未用(保留以兼容后续右键扩展)。
    }

    private void OnAlbumClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AlbumCardViewModel album } && Vm is { } vm)
        {
            _ = vm.OpenAlbumAsync(album);
        }
    }

    private void OnArtistClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ArtistCardViewModel artist } && Vm is { } vm)
        {
            _ = vm.OpenArtistAsync(artist);
        }
    }

    private void OnRemoveSourceClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MusicSourceRow row } && Vm is { } vm)
        {
            vm.RemoveSource(row);
        }
    }
    /// <summary>导出当前曲目列表为 M3U 歌单(M47;SaveFilePicker 先例对齐 TVView)。</summary>
    private async void OnExportPlaylistClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }

        if (Vm.Tracks.Count == 0)
        {
            Vm.StatusLine = Tr.R(Lang.Status.ExportEmpty);
            return;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "playlist.m3u",
            DefaultExtension = "m3u",
        });
        if (file is null)
        {
            return;
        }

        var content = CView.Infrastructure.Music.M3UWriter.Write(
            Vm.Tracks.Select(row => (row.Track.Title, row.Track.Artist, row.Track.DurationMs, row.Track.FilePath)).ToList());
        await using var stream = await file.OpenWriteAsync();
        using var writer = new System.IO.StreamWriter(stream);
        await writer.WriteAsync(content);
        Vm.StatusLine = Tr.F(Lang.Status.ExportDoneFormat, Vm.Tracks.Count);
    }
}

