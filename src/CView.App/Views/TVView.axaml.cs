using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CView.App.ViewModels;
using CView.Infrastructure.TV;

namespace CView.App.Views;

/// <summary>电视直播面板:导入列表、分组频道墙、数字键切台、回看与录制。</summary>
public partial class TVView : UserControl
{
    private DispatcherTimer? _ticker;

    public TVView()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            _ticker = new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background,
                (_, _) => (DataContext as TVViewModel)?.RefreshNowNext());
            _ticker.Start();
        };
        Unloaded += (_, _) => _ticker?.Stop();
        DataContextChanged += (_, _) =>
        {
            if (_boundVm is not null)
            {
                _boundVm.PropertyChanged -= OnVmPropertyChanged;
                _boundVm.PlayRequestedEvent -= OnVmPlayRequested;
            }

            _boundVm = DataContext as TVViewModel;
            if (_boundVm is not null)
            {
                _boundVm.PropertyChanged += OnVmPropertyChanged;
                _boundVm.PlayRequestedEvent += OnVmPlayRequested;
            }

            BindMultiviewVideos();
        };
    }

    private TVViewModel? _boundVm;

    /// <summary>时间轴回看的播放请求(非直播语境:catchup URL 交给路由)。</summary>
    private void OnVmPlayRequested(object? sender, (string Title, Uri Url) request)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || _boundVm is null)
        {
            return;
        }

        _ = OpenCatchupAsync(_boundVm, request.Title, request.Url, window);
    }

    private async Task OpenCatchupAsync(TVViewModel vm, string title, Uri url, Window window)
    {
        var player = await PlayerViewModel.CreateAsync(vm.PlayerFactory, title, url);
        _ = AppDialogs.ShowModalAsync(window, new PlayerWindow(player));
    }

    /// <summary>槽位或开关变化时重绑四路 VideoView(VideoView 靠代码后置挂 MediaPlayer)。</summary>
    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TVViewModel.Slots) or nameof(TVViewModel.IsMultiview))
        {
            BindMultiviewVideos();
        }
    }

    private void BindMultiviewVideos()
    {
        if (DataContext is not TVViewModel vm)
        {
            return;
        }

        var slots = vm.Slots;
        MultiVideo0.MediaPlayer = slots[0]?.Session.Player;
        MultiVideo1.MediaPlayer = slots[1]?.Session.Player;
        MultiVideo2.MediaPlayer = slots[2]?.Session.Player;
        MultiVideo3.MediaPlayer = slots[3]?.Session.Player;
    }

    private void OnCloseCell(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TVViewModel vm
            || sender is not Avalonia.Controls.Button { Tag: int index })
        {
            return;
        }

        if (vm.Slots[index] is { } cell)
        {
            vm.CloseMultiviewCell(cell);
        }
    }

    private void OnPromoteCell(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TVViewModel vm
            || sender is not Avalonia.Controls.Button { Tag: int index })
        {
            return;
        }

        if (vm.Slots[index] is { } cell)
        {
            vm.PromoteMultiviewCell(cell);
        }
    }

    private void Play(TVChannel channel)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || DataContext is not TVViewModel vm)
        {
            return;
        }

        vm.TouchRecent(channel);
        // 直播固定 libvlc(MF 不接 HLS;时移/多画面都在 libvlc 上)。
        _ = OpenPlayerAsync(vm, channel, window);
    }

    private async Task OpenPlayerAsync(TVViewModel vm, TVChannel channel, Window window)
    {
        var player = await PlayerViewModel.CreateAsync(
            vm.PlayerFactory, channel.Name, new Uri(channel.Url), isLive: true);
        _ = AppDialogs.ShowModalAsync(window, new PlayerWindow(player));
    }

    /// <summary>点时间轴条目:过去的回看、未来的设提醒(口径在 VM)。</summary>
    private void OnTimelineClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TVViewModel vm
            && sender is Avalonia.Controls.Button { DataContext: TVViewModel.TVTimelineItem item })
        {
            vm.TimelineItemClicked(item);
        }
    }

    /// <summary>数字键切台、↑↓ 换台、回车开播;输入框聚焦时不拦。</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not TVViewModel vm
            || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox)
        {
            return;
        }

        var digit = e.Key switch
        {
            Key.D0 or Key.NumPad0 => '0',
            Key.D1 or Key.NumPad1 => '1',
            Key.D2 or Key.NumPad2 => '2',
            Key.D3 or Key.NumPad3 => '3',
            Key.D4 or Key.NumPad4 => '4',
            Key.D5 or Key.NumPad5 => '5',
            Key.D6 or Key.NumPad6 => '6',
            Key.D7 or Key.NumPad7 => '7',
            Key.D8 or Key.NumPad8 => '8',
            Key.D9 or Key.NumPad9 => '9',
            _ => default(char?),
        };

        if (digit is { } d)
        {
            vm.AppendDigit(d);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            vm.CycleChannelCommand.Execute(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            vm.CycleChannelCommand.Execute(1);
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space)
        {
            vm.PlayCommand.Execute(null);
            e.Handled = true;
        }
    }

    private async void OnImportFileClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || DataContext is not TVViewModel vm)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 M3U 播放列表",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("M3U 播放列表") { Patterns = ["*.m3u", "*.m3u8", "*.txt"] },
            ],
        });

        if (files.Count > 0)
        {
            await vm.ImportFromFileAsync(files[0].Path.LocalPath);
        }
    }

    private async void OnSourcesImportClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || DataContext is not TVViewModel vm)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择资源清单 JSON",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("资源清单") { Patterns = ["*.json"] }],
        });

        if (files.Count > 0)
        {
            await vm.ImportSourcesFileAsync(files[0].Path.LocalPath);
        }
    }

    private async void OnSourcesExportClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || DataContext is not TVViewModel vm)
        {
            return;
        }

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出电视源清单 JSON",
            SuggestedFileName = "cview-television.sources.json",
            FileTypeChoices = [new FilePickerFileType("资源清单") { Patterns = ["*.json"] }],
        });

        if (file?.Path.LocalPath is { } path)
        {
            await vm.ExportSourcesFileAsync(path);
        }
    }

    private void OnChannelDoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TVViewModel vm && sender is Border { DataContext: TVChannelItemViewModel item })
        {
            vm.SelectedItem = item;
            Play(item.Channel);
            e.Handled = true;
        }
    }

    /// <summary>点选播放列表行。</summary>
    private void OnPlaylistClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TVViewModel vm && sender is TKCode.Arc.Button { DataContext: CView.Infrastructure.TV.TVPlaylist playlist })
        {
            vm.SelectedPlaylist = playlist;
        }
    }
}
