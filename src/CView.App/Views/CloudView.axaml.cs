using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CView.App.ViewModels;
using CView.Content.Cloud;

namespace CView.App.Views;

/// <summary>网络存储面板:账号管理与目录浏览;双击进目录,双击视频缓存后播放。</summary>
public partial class CloudView : UserControl
{
    public CloudView()
    {
        InitializeComponent();
    }

    private CloudViewModel? Vm => DataContext as CloudViewModel;

    private async void OnEntryDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Vm is null || sender is not ListBox list || list.SelectedItem is not WebDavEntry entry)
        {
            return;
        }

        await Vm.OpenEntryAsync(entry);
        e.Handled = true;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Vm is not null)
        {
            Vm.PlayRequested -= OnPlayRequested;
            Vm.PlayRequested += OnPlayRequested;
        }
    }

    /// <summary>视频缓存完成后进播放窗口(与影院同一条链路)。</summary>
    private void OnPlayRequested(object? sender, (string Title, string LocalFile) request)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || Vm is null)
        {
            return;
        }

        var player = new PlayerViewModel(Vm.PlayerFactory(), request.Title, new Uri(request.LocalFile));
        _ = new PlayerWindow(player).ShowDialog(window);
    }
}
