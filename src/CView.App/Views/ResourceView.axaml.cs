using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.App.ViewModels;
using CView.Content.Resources;

namespace CView.App.Views;

/// <summary>网络资源面板:站点海报墙、详情分集与播放。</summary>
public partial class ResourceView : UserControl
{
    private ResourceViewModel? Vm => DataContext as ResourceViewModel;

    public ResourceView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (Vm is not null)
            {
                Vm.PlayRequested -= OnPlayRequested;
                Vm.PlayRequested += OnPlayRequested;
            }
        };
    }

    private void OnEpisodeClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not Control { DataContext: ResourceEpisode episode })
        {
            return;
        }

        Vm.PlayEpisode(episode);
    }

    /// <summary>点选资源站点行。</summary>
    private void OnSourceClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null && sender is TKCode.Arc.Button { DataContext: CView.Infrastructure.Resources.ResourceSource source })
        {
            Vm.SelectedSource = source;
        }
    }

    /// <summary>
    /// 分集播放:走共享播放器链路;m3u8 与不可直读的直链由路由落 libvlc,
    /// mp4/mov 等直链在本机 Media Foundation 可解时走 Arc 直读。
    /// </summary>
    private void OnPlayRequested(object? sender, (string Title, Uri Url) request)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || Vm is null)
        {
            return;
        }

        _ = OpenPlayerAsync(request.Title, request.Url, window);
    }

    private async Task OpenPlayerAsync(string title, Uri source, Window window)
    {
        var player = await PlayerViewModel.CreateAsync(Vm!.PlayerFactory, title, source);
        _ = new PlayerWindow(player).ShowDialog(window);
    }
}
