using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CView.App.ViewModels;
using TKCode.Arc;

namespace CView.App.Views;

public partial class MainWindow : ArcWindow
{
    private bool _rubberActive;
    private bool _rubberMoved;
    private bool _rubberAdditive;
    private Point _rubberStart;
    private IPointer? _capturedPointer;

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

        Opened += async (_, _) =>
        {
            Vm.LoadAppSettings();
            await Vm.OpenLastLibraryAsync();
            if (!Vm.HasLibrary)
            {
                ShowWelcome();
            }
        };

        KeyDown += (_, e) =>
        {
            // 输入框聚焦时不抢按键(搜索/相簿名/关键词)。
            var inTextBox = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;
            switch (e.Key)
            {
                case Key.A when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                    Vm.SelectAll();
                    e.Handled = true;
                    break;
                case Key.Delete when !inTextBox:
                    _ = Vm.DeleteSelectedAsync();
                    e.Handled = true;
                    break;
                case Key.Escape:
                    Vm.ClearSelection();
                    e.Handled = true;
                    break;
                case Key.Z when e.KeyModifiers.HasFlag(KeyModifiers.Control)
                    && !e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                    _ = Vm.UndoCommand.ExecuteAsync(null);
                    e.Handled = true;
                    break;
                case Key.Y when e.KeyModifiers.HasFlag(KeyModifiers.Control):
                case Key.Z when e.KeyModifiers.HasFlag(KeyModifiers.Control)
                    && e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                    _ = Vm.RedoCommand.ExecuteAsync(null);
                    e.Handled = true;
                    break;
                case Key.Left when !inTextBox:
                    Vm.MoveSelection(-1, 0, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                    e.Handled = true;
                    break;
                case Key.Right when !inTextBox:
                    Vm.MoveSelection(1, 0, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                    e.Handled = true;
                    break;
                case Key.Up when !inTextBox:
                    Vm.MoveSelection(0, -1, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                    e.Handled = true;
                    break;
                case Key.Down when !inTextBox:
                    Vm.MoveSelection(0, 1, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                    e.Handled = true;
                    break;
                case Key.Enter or Key.Space when !inTextBox:
                    _ = Vm.OpenSelectedAsync();
                    e.Handled = true;
                    break;
            }
        };

        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.ViewerReady += (_, viewer) => _ = new ViewerWindow(viewer).ShowDialog(this);
                viewModel.PlayerReady += (_, player) => _ = new PlayerWindow(player).ShowDialog(this)
                    .ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(
                        () => viewModel.CinemaModule?.RefreshProgress()));
                viewModel.RequestWelcome += (_, _) => ShowWelcome();
            }
        };
    }

    /// <summary>欢迎窗:模态;图库就绪(VM.LibraryOpened)后自动关闭。</summary>
    private async void ShowWelcome()
    {
        var welcome = new WelcomeWindow { DataContext = Vm };
        void ReadyHandler(object? s, EventArgs e)
        {
            if (s is MainWindowViewModel vm)
            {
                vm.LibraryOpened -= ReadyHandler;
            }

            welcome.Close();
        }

        Vm.LibraryOpened += ReadyHandler;
        await welcome.ShowDialog(this);
    }

    // —— 框选 ——

    private void OnGalleryPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // 按在卡片上时单击交给卡片的 Tapped;拖过阈值升级成框选。
        _rubberActive = true;
        _rubberMoved = false;
        _rubberAdditive = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        _rubberStart = e.GetPosition(RubberCanvas);
        _capturedPointer = e.Pointer;
        e.Pointer.Capture(RubberCanvas);
        e.Handled = false;
    }

    private void OnGalleryPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_rubberActive || !e.GetCurrentPoint(RubberCanvas).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var now = e.GetPosition(RubberCanvas);
        if (!_rubberMoved && Math.Abs(now.X - _rubberStart.X) < 4 && Math.Abs(now.Y - _rubberStart.Y) < 4)
        {
            return; // 位移过小当点击,不画框不清选区。
        }

        _rubberMoved = true;
        if (!_rubberAdditive)
        {
            Vm.ClearSelection();
        }

        var rect = new Rect(
            Math.Min(_rubberStart.X, now.X), Math.Min(_rubberStart.Y, now.Y),
            Math.Abs(now.X - _rubberStart.X), Math.Abs(now.Y - _rubberStart.Y));
        Canvas.SetLeft(RubberRect, rect.X);
        Canvas.SetTop(RubberRect, rect.Y);
        RubberRect.Width = rect.Width;
        RubberRect.Height = rect.Height;
        RubberRect.IsVisible = true;

        foreach (var cell in GridScroller.GetVisualDescendants().OfType<PhotoCell>())
        {
            if (cell.ViewModel is { } vm && CellRectInCanvas(cell) is { } cellRect)
            {
                vm.IsSelected = rect.Intersects(cellRect);
            }
        }

        e.Handled = true;
    }

    private void OnGalleryPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_rubberActive)
        {
            return;
        }

        _rubberActive = false;
        RubberRect.IsVisible = false;
        _capturedPointer?.Capture(null);
        _capturedPointer = null;
        e.Handled = _rubberMoved; // 真框选吃掉释放,避免触发卡片单击。
    }

    /// <summary>卡片在框选画布坐标系里的矩形;未连接的(虚拟化回收中)返回 null。</summary>
    private Rect? CellRectInCanvas(PhotoCell cell)
    {
        try
        {
            if (cell.TransformToVisual(RubberCanvas) is not { } matrix)
            {
                return null;
            }

            var topLeft = matrix.Transform(new Point(0, 0));
            return new Rect(topLeft, cell.Bounds.Size);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // —— 拖拽导入 ——

    private void OnGalleryDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnGalleryDrop(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File))
        {
            return;
        }

        var files = e.DataTransfer.TryGetFiles()?
            .Select(f => f.TryGetLocalPath())
            .OfType<string>()
            .ToList();
        if (files is { Count: > 0 })
        {
            await Vm.ImportFilesAsync(files);
        }

        e.Handled = true;
    }

    // —— 工具条与右键 ——

    private void OnFavoriteSelectedClicked(object? sender, RoutedEventArgs e) => Vm.ToggleFavoriteSelected();

    private void OnKeywordSelectedClicked(object? sender, RoutedEventArgs e) => Vm.ToggleKeywordSelected();

    private void OnRestoreSelectedClicked(object? sender, RoutedEventArgs e) => _ = Vm.RestoreSelectedAsync();

    private void OnMenuOpenClicked(object? sender, RoutedEventArgs e) => _ = Vm.OpenSelectedAsync();

    private void OnMenuFavoriteClicked(object? sender, RoutedEventArgs e) => Vm.ToggleFavoriteSelected();

    private void OnMenuKeywordClicked(object? sender, RoutedEventArgs e) => Vm.ToggleKeywordSelected();

    private void OnMenuRestoreClicked(object? sender, RoutedEventArgs e) => _ = Vm.RestoreSelectedAsync();

    private void OnMenuDeleteClicked(object? sender, RoutedEventArgs e) => _ = Vm.DeleteSelectedAsync();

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

    private async void OnHealthScanClicked(object? sender, RoutedEventArgs e) => await Vm.RunHealthScanCommand.ExecuteAsync(null);

    private async void OnExitHealthClicked(object? sender, RoutedEventArgs e) => await Vm.OpenHealthGroupAsync(null);

    /// <summary>打开人物覆盖层(或刷新分组)。</summary>
    private async void OnPeopleClicked(object? sender, RoutedEventArgs e) => await Vm.OpenPeopleCommand.ExecuteAsync(null);

    /// <summary>打开场景·时段覆盖层。</summary>
    private async void OnScenesClicked(object? sender, RoutedEventArgs e) => await Vm.OpenScenesCommand.ExecuteAsync(null);

    private void OnCloseScenesClicked(object? sender, RoutedEventArgs e) => Vm.CloseScenes();

    /// <summary>点场景组:按该标签进关键词墙。</summary>
    private void OnSceneGroupClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Button { DataContext: SceneGroupViewModel group })
        {
            Vm.OpenSceneGroup(group.Tag);
        }
    }

    private void OnExitPeopleClicked(object? sender, RoutedEventArgs e) => Vm.ExitPeople();

    /// <summary>点脸小图:进对应照片的查看器。</summary>
    private void OnFaceClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Button button
            && button.DataContext is CView.App.ViewModels.FaceCropItemViewModel face)
        {
            face.Open();
        }
    }

    private async void OnNavGalleryClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("gallery");

    private async void OnOpenAllAlbumsClicked(object? sender, RoutedEventArgs e) =>
        await Vm.OpenAlbumAsync(null);

    private async void OnNavTVClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("tv");

    private async void OnNavCloudClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("cloud");

    private async void OnNavResourceClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("resources");

    private async void OnNavCinemaClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("cinema");

    private async void OnNavSettingsClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("settings");

    private async void OnNavAiClicked(object? sender, RoutedEventArgs e) =>
        await Vm.NavigateToAsync("ai");
}
