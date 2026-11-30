using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels;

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
}
