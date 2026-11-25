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

    private async void OnCycleMonthClicked(object? sender, RoutedEventArgs e) => await Vm.CycleMonthAsync();

    private async void OnCycleGridModeClicked(object? sender, RoutedEventArgs e) => await Vm.CycleGridModeAsync();

    private async void OnNavGalleryClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("gallery");

    private async void OnOpenAllAlbumsClicked(object? sender, RoutedEventArgs e) =>
        await Vm.OpenAlbumAsync(null);

    private async void OnNavTVClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("tv");

    private async void OnNavCinemaClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("cinema");
}
