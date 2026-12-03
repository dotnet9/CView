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

    /// <summary>整行点击即播(QQ 音乐式):点行体任意处立即起播,不必精准点行尾小按钮。
    /// 行内 ▶/⋯/♡ 等按钮自己吃掉 PointerReleased(e.Handled),不会冒泡到行处理器。</summary>
    private void OnTrackRowReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (!e.Handled && sender is Border { DataContext: MusicTrackRowViewModel row } && !RecentReplay(row))
        {
            row.PlayCommand.Execute(null);
        }
    }

    /// <summary>在线结果行整行点击即播。</summary>
    private void OnOnlineRowReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (!e.Handled && sender is Border { DataContext: MusicViewModel.OnlineSongRow row }
            && Vm is { } vm && !RecentReplay(row))
        {
            _ = vm.PlayOnline(row);
        }
    }

    /// <summary>电台站点行整行点击即播。</summary>
    private void OnStationRowReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (!e.Handled && sender is Border { DataContext: MusicStationRowViewModel row } && !RecentReplay(row))
        {
            row.PlayCommand.Execute(null);
        }
    }

    private object? _lastPlayedRow;
    private DateTime _lastPlayedAt;

    /// <summary>连击防抖:同一行 400ms 内的第二次释放(双击的第二下)不再触发起播。</summary>
    private bool RecentReplay(object row)
    {
        var now = DateTime.UtcNow;
        if (ReferenceEquals(_lastPlayedRow, row) && (now - _lastPlayedAt).TotalMilliseconds < 400)
        {
            return true;
        }

        _lastPlayedRow = row;
        _lastPlayedAt = now;
        return false;
    }

    private void OnAlbumClicked(object? sender, RoutedEventArgs e)
    {
        // 芯片走 SelectCategoryCommand;此处理未用(保留以兼容后续右键扩展)。
    }

    /// <summary>专辑卡点击 → 进详情(Border 卡;悬停播放钮自己吃掉点击不会冒泡到这)。</summary>
    private void OnAlbumCardReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (!e.Handled && sender is Border { DataContext: AlbumCardViewModel album } && Vm is { } vm)
        {
            _ = vm.OpenAlbumAsync(album);
        }
    }

    /// <summary>歌手卡点击 → 进歌手曲目列表。</summary>
    private void OnArtistCardReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (!e.Handled && sender is Border { DataContext: ArtistCardViewModel artist } && Vm is { } vm)
        {
            _ = vm.OpenArtistAsync(artist);
        }
    }

    /// <summary>歌单卡点击 → 进详情。</summary>
    private void OnPlaylistCardReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (!e.Handled && sender is Border { DataContext: MusicViewModel.PlaylistCardViewModel card } && Vm is { } vm)
        {
            _ = vm.OpenPlaylistAsync(card);
        }
    }

    private async void OnRemoveSourceClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MusicSourceRow row } && Vm is { } vm)
        {
            // 删源连带清站点且不可逆(单独删掉的内置源不会复活):二次确认。
            var message = Tr.F(Lang.Status.RemoveSourceConfirmFormat, row.Source.Name);
            if (await CView.Shell.Views.ConfirmWindow.ShowAsync(
                    Tr.R(Lang.Status.RemoveSourceTitle), message, this))
            {
                vm.RemoveSource(row);
            }
        }
    }

    // —— 歌单(M55) ——

    /// <summary>详情页「删除歌单」:二次确认后删(收录关系清理,音频文件不动)。</summary>
    private async void OnDeletePlaylistClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || vm.CurrentPlaylistId is null)
        {
            return;
        }

        var name = vm.Playlists.FirstOrDefault(p => p.Id == vm.CurrentPlaylistId)?.Name
            ?? vm.StatusLine; // 详情态 Reload 后 StatusLine 已含歌单名,兜底取不到时仍可确认。
        var message = Tr.F(Lang.View.PlaylistDeleteConfirmFormat, name);
        if (await CView.Shell.Views.ConfirmWindow.ShowAsync(
                Tr.R(Lang.View.PlaylistDeleteTitle), message, this))
        {
            await vm.DeleteCurrentPlaylistAsync();
        }
    }

    /// <summary>歌单详情行「✕」:移出歌单。</summary>
    private void OnRemoveFromPlaylistClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MusicTrackRowViewModel row } && Vm is { } vm)
        {
            _ = vm.RemoveTrackFromPlaylistAsync(row.Track.FilePath);
        }
    }

    /// <summary>曲库行「⋯」:动态弹出 QQ 音乐式菜单(下一首播放/查看专辑/查看歌手/添加到歌单/新歌单)。</summary>
    private void OnTrackMenuClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MusicTrackRowViewModel row } || Vm is not { } vm)
        {
            return;
        }

        // Avalonia MenuItem 无 Click 事件:动作经最小 ICommand 包装。
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem
        {
            Header = Tr.R(Lang.View.PlayNext),
            Command = new ActionCommand(() => vm.QueueTrackNext(row)),
        });
        menu.Items.Add(new MenuItem
        {
            Header = Tr.R(Lang.View.ViewAlbum),
            Command = new ActionCommand(() => _ = vm.ViewAlbumOfTrack(row)),
        });
        menu.Items.Add(new MenuItem
        {
            Header = Tr.R(Lang.View.ViewArtist),
            Command = new ActionCommand(() => _ = vm.ViewArtistOfTrack(row)),
        });
        // 歌单详情态:排序(上移/下移,M100)置顶插入,优先于跨歌单收歌。
        if (vm.IsInPlaylistDetail)
        {
            menu.Items.Add(new MenuItem
            {
                Header = Tr.R(Lang.View.MoveUp),
                Command = new ActionCommand(() => _ = vm.MovePlaylistTrackAsync(row.Track.FilePath, -1)),
            });
            menu.Items.Add(new MenuItem
            {
                Header = Tr.R(Lang.View.MoveDown),
                Command = new ActionCommand(() => _ = vm.MovePlaylistTrackAsync(row.Track.FilePath, +1)),
            });
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(new Separator());
        foreach (var playlist in vm.Playlists)
        {
            var id = playlist.Id;
            menu.Items.Add(new MenuItem
            {
                Header = playlist.Name,
                Command = new ActionCommand(() => _ = vm.AddTrackToPlaylistAsync(id, row.Track.FilePath)),
            });
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem
        {
            Header = Tr.R(Lang.View.NewPlaylistItem),
            Command = new ActionCommand(() => _ = CreatePlaylistAndAddAsync(vm, row.Track.FilePath)),
        });
        menu.Open(sender as Button);
    }

    /// <summary>在线行「⋯」:下一首播放(在线条目带 OnlineRef+Source,轮到即解析)。</summary>
    private void OnOnlineMenuClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MusicViewModel.OnlineSongRow row } || Vm is not { } vm)
        {
            return;
        }

        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem
        {
            Header = Tr.R(Lang.View.PlayNext),
            Command = new ActionCommand(() => vm.QueueOnlineNext(row)),
        });
        menu.Open(sender as Button);
    }

    /// <summary>近 7 天明细开关(M111):展开/收起并同步按钮文案。</summary>
    private void OnToggleHistoryClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MusicViewModel vm)
        {
            return;
        }

        vm.ToggleHistoryDetailsCommand.Execute(null);
        if (sender is TKCode.Arc.Button button)
        {
            button.Content = vm.ShowHistoryDetails ? "收起 ▴" : "明细 ▾";
        }
    }

    /// <summary>歌单墙「导入 M3U」(M108):选文件 → 解析 → 只收库内文件入新歌单。</summary>
    private async void OnImportM3UClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MusicViewModel vm || TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr.R(Lang.View.ImportM3U),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("M3U") { Patterns = ["*.m3u", "*.m3u8"] }],
        });
        if (files.Count == 0)
        {
            return;
        }

        await using var stream = await files[0].OpenReadAsync();
        using var reader = new StreamReader(stream);
        var text = await reader.ReadToEndAsync();
        var entries = CView.Content.Iptv.M3UPlaylist.Parse(text);
        var defaultName = System.IO.Path.GetFileNameWithoutExtension(files[0].Name);
        var name = await CView.Shell.Views.PromptWindow.ShowAsync(
            Tr.R(Lang.View.ImportM3U), defaultName, this,
            okText: Tr.R(Lang.View.CreatePlaylist), cancelText: Tr.R(Lang.View.Cancel));
        if (name is null)
        {
            return;
        }

        vm.StatusLine = await vm.ImportPlaylistFromM3UAsync(name, entries.Select(en => en.Url));
        vm.Category = CView.Modules.Music.ViewModels.MusicViewModel.CategoryPlaylists;
    }

    /// <summary>详情页 ✎ 重命名歌单:输入名 → 改 → 头图卡跟随(M94)。</summary>
    private async void OnRenamePlaylistClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MusicViewModel vm || vm.CurrentPlaylistId is null)
        {
            return;
        }

        var name = await CView.Shell.Views.PromptWindow.ShowAsync(
            Tr.R(Lang.View.RenamePlaylist), vm.ContextTitle, this,
            okText: Tr.R(Lang.View.CreatePlaylist), cancelText: Tr.R(Lang.View.Cancel));
        if (name is null)
        {
            return;
        }

        await vm.RenameCurrentPlaylistAsync(name);
    }

    /// <summary>右键「新歌单」:输入名 → 建 → 加入该曲目。</summary>
    private async Task CreatePlaylistAndAddAsync(MusicViewModel vm, string filePath)
    {
        var name = await CView.Shell.Views.PromptWindow.ShowAsync(
            Tr.R(Lang.View.NewPlaylistPlaceholder), string.Empty, this,
            okText: Tr.R(Lang.View.CreatePlaylist), cancelText: Tr.R(Lang.View.Cancel));
        if (name is null)
        {
            return;
        }

        var id = await vm.CreatePlaylistNamedAsync(name);
        await vm.AddTrackToPlaylistAsync(id, filePath);
    }

    /// <summary>最小命令包装(动态菜单项用;项目无现成 DelegateCommand)。</summary>
    private sealed class ActionCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }



    /// <summary>在线搜歌框:回车提交搜索。</summary>
    private void OnOnlineSearchKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Enter && Vm is { } vm)
        {
            e.Handled = true;
            _ = vm.SearchOnlineCommand.ExecuteAsync(null);
        }
    }

    /// <summary>搜索历史浮层:代码装填芯片(Popup 跨视觉树边界,与「⋯」菜单同法不经绑定)。</summary>
    private void OnHistoryClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm)
        {
            return;
        }

        HistoryChips.Items.Clear();
        foreach (var keyword in vm.GetSearchHistory())
        {
            var captured = keyword;
            HistoryChips.Items.Add(new TKCode.Arc.Button
            {
                Content = captured,
                Variant = TKCode.Arc.ButtonVariant.Secondary,
                Height = 28,
                Margin = new Avalonia.Thickness(0, 0, 6, 6),
                Command = new ActionCommand(() => _ = ApplyHistoryKeywordAsync(vm, captured)),
            });
        }

        HistoryPopup.IsOpen = HistoryChips.Items.Count > 0;
    }

    /// <summary>点历史词:收浮层并直接搜。</summary>
    private async Task ApplyHistoryKeywordAsync(MusicViewModel vm, string keyword)
    {
        HistoryPopup.IsOpen = false;
        await vm.ApplyOnlineSearchAsync(keyword);
    }

    /// <summary>清空搜索历史:落库清空并收浮层。</summary>
    private void OnClearHistoryClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm)
        {
            return;
        }

        vm.ClearSearchHistory();
        HistoryChips.Items.Clear();
        HistoryPopup.IsOpen = false;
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

