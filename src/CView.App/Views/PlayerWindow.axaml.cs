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

        // 有续播点:进入 Playing 后跳一次(过早 Seek 会被解码器吞掉)。
        if (_vm.ResumeMs > 0)
        {
            void SeekHandler(object? s, EventArgs e)
            {
                ((MediaPlayer)s!).Time = _vm.ResumeMs;
                _vm.Session.Player.Playing -= SeekHandler;
            }

            _vm.Session.Player.Playing += SeekHandler;
        }

        _vm.RequestClose += (_, _) => Close();
        _vm.Session.Player.EndReached += (_, _) =>
            Dispatcher.UIThread.Post(() => _vm.Stop());
        Closed += (_, _) =>
        {
            _ticker.Stop();
            VideoHost.MediaPlayer = null;
            _vm.Persist?.Invoke(_vm.Session.Player.Time, _vm.Session.Player.Length);
            _vm.Stop();
        };

        _ticker = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background,
            (_, _) =>
            {
                _vm.RefreshFromPlayer();
                var player = _vm.Session.Player;
                if (player.IsPlaying && player.Length > 0)
                {
                    _vm.Persist?.Invoke(player.Time, player.Length);
                }
            });
        _ticker.Start();

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Space:
                    _vm.ToggleCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.Left:
                    _vm.SeekByCommand.Execute(-10);
                    e.Handled = true;
                    break;
                case Key.Right:
                    _vm.SeekByCommand.Execute(10);
                    e.Handled = true;
                    break;
                case Key.Up:
                    _vm.SeekByCommand.Execute(30);
                    e.Handled = true;
                    break;
                case Key.Down:
                    _vm.SeekByCommand.Execute(-30);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    Close();
                    break;
            }
        };
    }

    // 进度条拖跳:按下停写、松手落点跳转(滑条本身由 VM 的 SeekValue 驱动)。
    private void OnSeekPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _vm.BeginSeekCommand.Execute(null);
    }

    private void OnSeekPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _vm.EndSeekCommand.Execute(null);
    }
}
