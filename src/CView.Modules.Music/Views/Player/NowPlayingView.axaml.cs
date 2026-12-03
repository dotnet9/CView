using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using CView.Modules.Music.ViewModels.Player;
using CView.Shell.ViewModels;

namespace CView.Modules.Music.Views.Player;

/// <summary>播放页:队列行点击跳播;歌词当前行滚动到内容区中部(行已生成按真实几何取中线)。</summary>
public partial class NowPlayingView : UserControl
{
    /// <summary>行容器还没生成时的估计行距(14px 字 + 17px 行距)。</summary>
    private const double EstimatedLinePitch = 36;

    private PlayerViewModel? _hookedSession;

    public NowPlayingView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is NowPlayingViewModel vm)
            {
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(NowPlayingViewModel.Session))
                    {
                        HookSession(vm.Session);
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

    /// <summary>当前歌词行滚到内容区中部;没有当前行回到顶部。</summary>
    private void CenterLyrics()
    {
        var index = Vm?.Session?.LyricCurrentIndex ?? -1;
        if (index < 0)
        {
            LyricsScroller.Offset = default;
            return;
        }

        var target = Math.Max(0, MiddleOfLine(index) - LyricsScroller.Bounds.Height / 2);
        LyricsScroller.Offset = new Vector(0, target);
    }

    /// <summary>当前行中线在滚动内容里的纵向位置:行容器已生成按真实几何取,没生成按估计行距估。</summary>
    private double MiddleOfLine(int index)
    {
        if (LyricsList.ContainerFromIndex(index) is { } line
            && line.TranslatePoint(new Point(0, line.Bounds.Height / 2), LyricsStack) is { } middle)
        {
            return middle.Y;
        }

        return index * EstimatedLinePitch + EstimatedLinePitch / 2;
    }

    /// <summary>队列行点击 = 跳播该条(行的 Tag 即队列行 VM;宿主按它在队列里的即时位次起播)。</summary>
    private void OnQueueRowClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Vm is { } vm && e.Source is Control { Tag: QueueRowViewModel row })
        {
            var index = vm.Queue.IndexOf(row);
            if (index >= 0 && index != vm.CurrentIndex)
            {
                _ = vm.PlayAtAsync(index);
            }
        }
    }
}
