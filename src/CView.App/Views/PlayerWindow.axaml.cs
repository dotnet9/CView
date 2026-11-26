using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CView.App.ViewModels;
using CView.Playback;
using CView.Playback.Arc;
using CView.Playback.Engine;

namespace CView.App.Views;

/// <summary>
/// 播放窗口:空格暂停、Esc 关闭;双宿主按会话内核切换
/// (vlc=LibVLCSharp VideoView 原生宿主,Arc=VideoSurface 合成器画面)。
/// Arc 起播早期失败自动换 libvlc 重开;关闭前解绑宿主、落进度并释放 Arc 会话。
/// </summary>
public partial class PlayerWindow : Window
{
    private readonly PlayerViewModel _vm;
    private readonly DispatcherTimer _ticker;
    private IPlaybackSession? _hooked;
    private long _resumePendingMs;

    public PlayerWindow(PlayerViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;
        _resumePendingMs = _vm.ResumeMs;

        // 先把会话绑到视频宿主,再起播,确保视频输出落在窗口内。
        HookSession(_vm.Session);
        _vm.Open(_vm.Source);
        _vm.RefreshFromPlayer();

        _vm.RequestClose += (_, _) => Close();
        _vm.SessionReplaced += (_, _) =>
        {
            HookSession(_vm.Session);
            _vm.Open(_vm.Source);
        };
        Closed += (_, _) =>
        {
            _ticker.Stop();
            VideoHost.MediaPlayer = null;
            ArcHost.Player = null;
            _vm.Persist?.Invoke(_vm.Session.TimeMs, _vm.Session.LengthMs);
            _vm.Stop();
            if (_hooked is ArcPlaybackSession)
            {
                // libvlc 会话是共享单例不能销毁;Arc 会话按次创建,用完即释。
                _hooked.Dispose();
            }
        };

        _ticker = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background,
            (_, _) =>
            {
                _vm.RefreshFromPlayer();
                TryResume();
                if (_vm.Session.IsPlaying && _vm.Session.LengthMs > 0)
                {
                    _vm.Persist?.Invoke(_vm.Session.TimeMs, _vm.Session.LengthMs);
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

    /// <summary>会话挂接:解绑旧会话事件,按内核类型切宿主并重订事件。</summary>
    private void HookSession(IPlaybackSession session)
    {
        if (_hooked is not null)
        {
            _hooked.Ended -= OnSessionEnded;
            _hooked.Failed -= OnSessionFailed;
            _hooked.SubtitleCueChanged -= OnSubtitleCue;
        }

        _hooked = session;
        session.Ended += OnSessionEnded;
        session.Failed += OnSessionFailed;
        session.SubtitleCueChanged += OnSubtitleCue;

        switch (session)
        {
            case VideoPlayerSession vlc:
                VideoHost.IsVisible = true;
                ArcHost.IsVisible = false;
                VideoHost.MediaPlayer = vlc.Player;
                break;
            case ArcPlaybackSession arc:
                VideoHost.IsVisible = false;
                ArcHost.IsVisible = true;
                ArcHost.Player = arc.Player;
                arc.AttachSurface(ArcHost);
                break;
        }
    }

    private void OnSessionEnded(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => _vm.Stop());

    private void OnSessionFailed(object? sender, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            // Arc 起播早期失败(进度 <2 秒的本地文件)→ 换 libvlc 重开,保留续播位置;
            // 播放中途的失败只记日志,不打断。
            if (_vm.Session is ArcPlaybackSession && _vm.CanFallbackToVlc && _vm.Session.TimeMs < 2000)
            {
                _resumePendingMs = Math.Max(_resumePendingMs, _vm.Session.TimeMs);
                _vm.ReplaceSessionWithVlc();
                return;
            }

            System.Diagnostics.Trace.WriteLine($"[CView] 播放失败({_vm.Session.EngineName}):{message}");
        });
    }

    private void OnSubtitleCue(object? sender, string? text) => _vm.SubtitleText = text ?? string.Empty;

    /// <summary>续播:时长就绪(可 Seek)后跳一次,过早 Seek 会被解码器吞掉。</summary>
    private void TryResume()
    {
        if (_resumePendingMs > 0 && _vm.Session.LengthMs > 0)
        {
            _vm.Session.TimeMs = _resumePendingMs;
            _resumePendingMs = 0;
        }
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
