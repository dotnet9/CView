using Avalonia.Controls;
using CView.Modules.Music.ViewModels;

namespace CView.Modules.Music.Views;

/// <summary>播放页:队列单击跳播(选中态即当前曲目);连播换歌时选中跟随。</summary>
public partial class NowPlayingPanel : UserControl
{
    public NowPlayingPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is NowPlayingViewModel vm)
            {
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(NowPlayingViewModel.CurrentIndex)
                        && vm.CurrentIndex >= 0
                        && QueueList.SelectedIndex != vm.CurrentIndex)
                    {
                        QueueList.SelectedIndex = vm.CurrentIndex;
                    }
                };
            }
        };
    }

    private NowPlayingViewModel? Vm => DataContext as NowPlayingViewModel;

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
