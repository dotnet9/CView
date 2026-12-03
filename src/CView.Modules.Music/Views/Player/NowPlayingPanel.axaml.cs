using Avalonia.Controls;
using Avalonia.Threading;
using CView.Modules.Music.ViewModels.Player;
using CView.Shell.ViewModels;

namespace CView.Modules.Music.Views.Player;

/// <summary>播放页:队列单击跳播(选中态即当前曲目,连播换歌选中跟随);歌词当前行滚动居中。</summary>
public partial class NowPlayingPanel : UserControl
{
    private PlayerViewModel? _hookedSession;

    public NowPlayingPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is NowPlayingViewModel vm)
            {
                vm.PropertyChanged += (_, e) =>
                {
                    switch (e.PropertyName)
                    {
                        case nameof(NowPlayingViewModel.CurrentIndex)
                            when vm.CurrentIndex >= 0 && QueueList.SelectedIndex != vm.CurrentIndex:
                            QueueList.SelectedIndex = vm.CurrentIndex;
                            break;
                        case nameof(NowPlayingViewModel.Session):
                            HookSession(vm.Session);
                            break;
                    }
                };
                HookSession(vm.Session);
            }
        };
    }

    private NowPlayingViewModel? Vm => DataContext as NowPlayingViewModel;

    /// <summary>会话随连播整体替换:退订旧的,订阅新会话的歌词高亮推进。</summary>
    private void HookSession(PlayerViewModel? session)
    {
        if (ReferenceEquals(_hookedSession, session))
        {
            return;
        }

        if (_hookedSession is { } old)
        {
            old.PropertyChanged -= OnSessionPropertyChanged;
        }

        _hookedSession = session;
        if (session is not null)
        {
            session.PropertyChanged += OnSessionPropertyChanged;
            Dispatcher.UIThread.Post(CenterLyrics);
        }
    }

    private void OnSessionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.LyricCurrentIndex))
        {
            Dispatcher.UIThread.Post(CenterLyrics);
        }
    }

    /// <summary>当前歌词行滚到面板中部(行高约 30px;对齐 PlayerWindow 的滚动策略)。</summary>
    private void CenterLyrics()
    {
        if (Vm?.Session is not { } session)
        {
            return;
        }

        var index = session.LyricCurrentIndex;
        if (index < 0)
        {
            LyricsScroller.Offset = new Avalonia.Vector(0, 0);
            return;
        }

        var viewport = LyricsScroller.Bounds.Height;
        var target = Math.Max(0, index * 30 + 15 - viewport / 2);
        LyricsScroller.Offset = new Avalonia.Vector(0, target);
    }

    private void OnQueueSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var index = QueueList.SelectedIndex;
        if (Vm is not { } vm || index < 0 || index >= vm.Queue.Count)
        {
            return;
        }

        // 用户点选队列行跳播;选中同步回来的(index == CurrentIndex)不重复触发。
        if (index != vm.CurrentIndex)
        {
            _ = vm.PlayAtAsync(index);
        }
    }
}
