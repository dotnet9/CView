using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using CView.App.ViewModels;
using TKCode.Arc;

namespace CView.App.Views;

public partial class MainWindow : ArcWindow
{
    private MainWindowViewModel Vm => (MainWindowViewModel)DataContext!;

    public MainWindow()
    {
        InitializeComponent();
        GridScroller.ScrollChanged += (_, _) =>
        {
            if (GridScroller.Extent.Height > 0 &&
                GridScroller.Offset.Y + GridScroller.Viewport.Height >=
                GridScroller.Extent.Height - GridScroller.Viewport.Height * 1.5)
            {
                Vm.LoadMore();
            }
        };
        Opened += async (_, _) => await Vm.OpenLastLibraryAsync();

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.A when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                    Vm.SelectAll();
                    e.Handled = true;
                    break;
                case Key.Delete:
                    _ = Vm.DeleteSelectedAsync();
                    e.Handled = true;
                    break;
                case Key.Escape:
                    Vm.ClearSelection();
                    e.Handled = true;
                    break;
            }
        };

        // DataContext 在构造之后由宿主注入,订阅挂在其变化上。
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.ViewerReady += (_, viewer) => _ = new ViewerWindow(viewer).ShowDialog(this);
                viewModel.PlayerReady += (_, player) => _ = new PlayerWindow(player).ShowDialog(this);
            }
        };
    }

    private async void OnChooseLibraryClicked(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择照片文件夹",
            AllowMultiple = false,
        });

        if (folders.Count > 0)
        {
            await Vm.OpenLibraryAsync(folders[0].Path.LocalPath);
        }
    }

    private async void OnRescanClicked(object? sender, RoutedEventArgs e) => await Vm.RescanAsync();

    private async void OnCycleSortClicked(object? sender, RoutedEventArgs e) => await Vm.CycleSortAsync();

    private async void OnCycleFilterClicked(object? sender, RoutedEventArgs e) => await Vm.CycleFilterAsync();

    private void OnOpenTVClicked(object? sender, RoutedEventArgs e)
    {
        var tv = Vm.TV;
        if (tv is null)
        {
            Vm.StatusLine = "先选择一个图库,电视列表跟随图库存放。";
            return;
        }

        var sessionFactory = ((App)Avalonia.Application.Current!).AppHost
            .Services.GetRequiredService<Func<CView.Playback.Engine.VideoPlayerSession>>();
        var window = new TVWindow(new TVViewModel(tv, sessionFactory));
        window.Show(this);
    }

    private void OnOpenCinemaClicked(object? sender, RoutedEventArgs e)
    {
        var cinema = Vm.Cinema;
        if (cinema is null)
        {
            Vm.StatusLine = "先选择一个图库,影院跟随图库存放。";
            return;
        }

        var sessionFactory = ((App)Avalonia.Application.Current!).AppHost
            .Services.GetRequiredService<Func<CView.Playback.Engine.VideoPlayerSession>>();
        var playback = ((App)Avalonia.Application.Current!).AppHost.Services
            .GetRequiredService<MainWindowViewModel>().Playback
            ?? throw new InvalidOperationException("图库未打开。");
        var window = new CinemaWindow(new CinemaViewModel(cinema, Vm.Settings, sessionFactory, playback));
        window.Show(this);
    }
}
