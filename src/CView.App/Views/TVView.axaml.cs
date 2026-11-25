using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CView.App.ViewModels;
using CView.Infrastructure.TV;

namespace CView.App.Views;

/// <summary>电视直播面板:导入列表、选频道看节目单、双击起播。</summary>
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
    }

    private void Play(TVChannel channel)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || DataContext is not TVViewModel vm)
        {
            return;
        }

        var session = vm.PlayerFactory();
        var player = new PlayerViewModel(session, channel.Name, new Uri(channel.Url));
        _ = new PlayerWindow(player).ShowDialog(window);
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

    private void OnChannelDoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TVViewModel { SelectedChannel: { } channel })
        {
            Play(channel);
            e.Handled = true;
        }
    }

    private void OnRefreshNowNextClicked(object? sender, RoutedEventArgs e) =>
        (DataContext as TVViewModel)?.RefreshNowNext();
}
