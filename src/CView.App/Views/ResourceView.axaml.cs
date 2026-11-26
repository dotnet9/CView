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

    /// <summary>分集播放:走共享播放器链路(m3u8/直链都交给 libvlc)。</summary>
    private void OnPlayRequested(object? sender, (string Title, Uri Url) request)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || Vm is null)
        {
            return;
        }

        var player = new PlayerViewModel(Vm.PlayerFactory(), request.Title, request.Url);
        _ = new PlayerWindow(player).ShowDialog(window);
    }
}
