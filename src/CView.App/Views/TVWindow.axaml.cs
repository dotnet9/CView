using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CView.App.ViewModels;
using CView.Infrastructure.TV;
using TKCode.Arc;

namespace CView.App.Views;

/// <summary>电视直播窗口:导入列表、选频道看节目单、双击起播。</summary>
public partial class TVWindow : ArcWindow
{
    private readonly TVViewModel _vm;

    public TVWindow(TVViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;
        _vm.PlayRequested += (_, channel) => Play(channel);

        // 节目随时间翻页:每分钟对一次表。
        var ticker = new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background,
            (_, _) => _vm.RefreshNowNext());
        ticker.Start();
    }

    private void Play(TVChannel channel)
    {
        var session = _vm.PlayerFactory();
        var player = new PlayerViewModel(session, channel.Name, new Uri(channel.Url));
        _ = new PlayerWindow(player).ShowDialog(this);
    }

    private async void OnImportFileClicked(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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
            await _vm.ImportFromFileAsync(files[0].Path.LocalPath);
        }
    }

    private void OnChannelDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_vm.SelectedChannel is { } channel)
        {
            Play(channel);
        }
    }

    private void OnRefreshNowNextClicked(object? sender, RoutedEventArgs e) => _vm.RefreshNowNext();
}
