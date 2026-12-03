using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CView.Modules.Music.ViewModels.Pages;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Controls;

/// <summary>歌单墙末格「新建歌单」:点卡问名字,建单交给歌单页 VM(卡片在 ItemsControl 里,VM 从列表容器上取)。</summary>
public partial class MusicCreatePlaylistCard : UserControl
{
    public MusicCreatePlaylistCard()
    {
        InitializeComponent();
    }

    private async void OnCreatePlaylist(object? sender, RoutedEventArgs e)
    {
        if (this.FindAncestorOfType<ItemsControl>()?.DataContext is not MusicPlaylistViewModel playlists)
        {
            return;
        }

        var name = await CView.Shell.Views.PromptWindow.ShowAsync(
            Tr.R(Lang.View.NewPlaylistPlaceholder), string.Empty, this,
            okText: Tr.R(Lang.View.CreatePlaylist), cancelText: Tr.R(Lang.View.Cancel));
        if (name is null)
        {
            return;
        }

        await playlists.CreatePlaylistNamedAsync(name);
    }
}
