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
        if (Vm is null || sender is not Border { DataContext: WebDavEntry entry })
        {
            return;
        }

        await Vm.OpenEntryAsync(entry);
        e.Handled = true;
    }

    /// <summary>点选账号行。</summary>
    private void OnAccountClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null && sender is TKCode.Arc.Button { DataContext: CloudAccountItemViewModel item })
        {
            Vm.SelectAccount(item);
        }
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

    /// <summary>视频缓存完成后进播放窗口(与影院同一条链路,内核由路由选型)。</summary>
    private void OnPlayRequested(object? sender, (string Title, string LocalFile) request)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || Vm is null)
        {
            return;
        }

        _ = OpenPlayerAsync(request.Title, new Uri(request.LocalFile), window);
    }

    private async Task OpenPlayerAsync(string title, Uri source, Window window)
    {
        var player = await PlayerViewModel.CreateAsync(Vm!.PlayerFactory, title, source);
        _ = AppDialogs.ShowModalAsync(window, new PlayerWindow(player));
    }
}
