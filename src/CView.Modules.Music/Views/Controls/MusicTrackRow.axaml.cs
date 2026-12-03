using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia;
using CView.Modules.Music.ViewModels.Rows;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Controls;

/// <summary>
/// 曲目行控件:点行即播(QQ 音乐式);⋯ 键或右键弹菜单——下一首播放 / 查看专辑 / 查看歌手 / 添加到歌单,
/// 在歌单详情里再多出移出与上下移。菜单项全部走行 VM 的命令,这里只负责把它们摆出来。
/// </summary>
public partial class MusicTrackRow : UserControl
{
    public MusicTrackRow()
    {
        InitializeComponent();
    }

    private void OnRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Handled || DataContext is not MusicTrackRowViewModel row)
        {
            return;
        }

        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.RightButtonReleased)
        {
            if (row.HasActions)
            {
                OpenMenu(this);
            }

            return;
        }

        row.PlayCommand.Execute(null);
    }

    private void OnMenuClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control anchor)
        {
            OpenMenu(anchor);
        }
    }

    private void OpenMenu(Control anchor)
    {
        if (DataContext is not MusicTrackRowViewModel row)
        {
            return;
        }

        var menu = new ContextMenu { Placement = PlacementMode.Pointer };
        menu.Items.Add(Item(Lang.View.PlayNext, row.QueueNextCommand));
        menu.Items.Add(Item(Lang.View.ViewAlbum, row.ViewAlbumCommand));
        menu.Items.Add(Item(Lang.View.ViewArtist, row.ViewArtistCommand));
        if (row.CanEditPlaylist)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Lang.View.MoveUp, row.MoveUpCommand));
            menu.Items.Add(Item(Lang.View.MoveDown, row.MoveDownCommand));
            menu.Items.Add(Item(Lang.View.RemoveFromPlaylistRow, row.RemoveFromPlaylistCommand));
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = Tr.R(Lang.View.AddToPlaylist), IsEnabled = false });
        foreach (var playlist in row.PlaylistChoices)
        {
            menu.Items.Add(new MenuItem
            {
                Header = playlist.Name,
                Command = row.AddToPlaylistCommand,
                CommandParameter = playlist,
            });
        }

        menu.Items.Add(new MenuItem
        {
            Header = Tr.R(Lang.View.NewPlaylistItem),
            Command = new AsyncRelayCommand(() => CreatePlaylistAndAddAsync(row)),
        });
        // 菜单跟着指针弹出(Placement.Pointer):⋯ 键与右键同一套。
        menu.Open(anchor);
    }

    /// <summary>菜单「＋ 新歌单」:先问名字,再建单并把这行收进去。</summary>
    private async Task CreatePlaylistAndAddAsync(MusicTrackRowViewModel row)
    {
        var name = await CView.Shell.Views.PromptWindow.ShowAsync(
            Tr.R(Lang.View.NewPlaylistPlaceholder), string.Empty, this,
            okText: Tr.R(Lang.View.CreatePlaylist), cancelText: Tr.R(Lang.View.Cancel));
        if (name is null)
        {
            return;
        }

        await row.CreatePlaylistAndAddCommand.ExecuteAsync(name);
    }

    private static MenuItem Item(string key, ICommand command) => new()
    {
        Header = Tr.R(key),
        Command = command,
    };
}
