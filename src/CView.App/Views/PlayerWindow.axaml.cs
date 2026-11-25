using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CView.App.ViewModels;
using LibVLCSharp.Shared;

namespace CView.App.Views;

/// <summary>播放窗口:空格暂停、Esc 关闭;关闭前解绑视频宿主并停止播放。</summary>
public partial class PlayerWindow : Window
{
    private readonly PlayerViewModel _vm;
    private readonly DispatcherTimer _ticker;

    public PlayerWindow(PlayerViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;

        // 先把 MediaPlayer 绑到原生视频宿主,再起播,确保视频输出落在窗口内。
        VideoHost.MediaPlayer = _vm.Session.Player;
        _vm.Open(_vm.Source);
        _vm.RefreshFromPlayer();

        _vm.RequestClose += (_, _) => Close();
        _vm.Session.Player.EndReached += (_, _) =>
            Dispatcher.UIThread.Post(() => _vm.Stop());
        Closed += (_, _) =>
        {
            _ticker.Stop();
            VideoHost.MediaPlayer = null;
            _vm.Stop();
        };

        _ticker = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background,
            (_, _) => _vm.RefreshFromPlayer());
        _ticker.Start();

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Space:
                    _vm.ToggleCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    Close();
                    break;
            }
        };
    }
}
