using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CView.Modules.Gallery.ViewModels;
using CView.Shell.Views;
using TKCode.Arc;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;
namespace CView.Modules.Gallery.Views;

/// <summary>
/// 图库面板:网格与工具条、键盘操作、框选、拖拽导入、人物/场景覆盖层。
/// 壳层导航之外的图库交互全在这里;查看器/命名对话框经 VM 事件弹出。
/// </summary>
public partial class GalleryView : UserControl
{
    private bool _rubberActive;
    private bool _rubberMoved;
    private bool _rubberAdditive;
    private Point _rubberStart;
    private IPointer? _capturedPointer;

    private GalleryAppViewModel Vm => (GalleryAppViewModel)DataContext!;

    public GalleryView()
    {
        InitializeComponent();

        _selectionTicker = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background,
            OnSelectionTickerTick);
        Loaded += (_, _) => _selectionTicker.Start();
        Unloaded += (_, _) => _selectionTicker.Stop();

        GridScroller.ScrollChanged += (_, _) =>
        {
            if (GridScroller.Extent.Height > 0 &&
                GridScroller.Offset.Y + GridScroller.Viewport.Height >=
                GridScroller.Extent.Height - GridScroller.Viewport.Height * 1.5)
            {
                Vm.LoadMore();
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
                case Key.D0 or Key.NumPad0 when !inTextBox:
                    Vm.SetRatingSelected(0);
                    e.Handled = true;
                    break;
                case Key.D1 or Key.NumPad1 when !inTextBox:
                    Vm.SetRatingSelected(1);
                    e.Handled = true;
                    break;
                case Key.D2 or Key.NumPad2 when !inTextBox:
                    Vm.SetRatingSelected(2);
                    e.Handled = true;
                    break;
                case Key.D3 or Key.NumPad3 when !inTextBox:
                    Vm.SetRatingSelected(3);
                    e.Handled = true;
                    break;
                case Key.D4 or Key.NumPad4 when !inTextBox:
                    Vm.SetRatingSelected(4);
                    e.Handled = true;
                    break;
                case Key.D5 or Key.NumPad5 when !inTextBox:
                    Vm.SetRatingSelected(5);
                    e.Handled = true;
                    break;
                case Key.F when !inTextBox && !e.KeyModifiers.HasFlag(KeyModifiers.Control):
                    Vm.ToggleFlagSelected();
                    e.Handled = true;
                    break;
            }
        };

        DataContextChanged += (_, _) =>
        {
            if (DataContext is GalleryAppViewModel viewModel)
            {
                viewModel.ViewerReady += (_, viewer) =>
                {
                    var window = new ViewerWindow(viewer);
                    // 查看器「AI 分析」:关查看器,AI 面板预填提问就位(对齐原型交互)。
                    viewer.AiAnalysisRequested += (_, prompt) =>
                    {
                        window.Close();
                        viewModel.AiModule?.Input = prompt;
                        viewModel.OpenAiDockCommand.Execute(null);
                    };
                    _ = AppDialogs.ShowModalAsync(this, window);
                };
                // 收纳菜单触发的命名对话框:新建相簿 / 存为智能相簿。
                viewModel.AlbumCreateRequested += async (_, _) =>
                    await PromptNameAsync(Tr.R(Lang.Dialog.NewAlbumTitle), Tr.R(Lang.Dialog.NewAlbumLabel), viewModel.ConfirmCreateAlbumAsync);
                viewModel.SmartAlbumSaveRequested += async (_, _) =>
                    await PromptNameAsync(Tr.R(Lang.Dialog.SmartAlbumTitle), Tr.R(Lang.Dialog.SmartAlbumLabel),
                        viewModel.ConfirmSaveSmartAlbumAsync);
                // 回收站「永久删除」:先确认再执行(删原文件不可撤销)。
                viewModel.PurgeRequested += OnPurgeRequested;
            }
        };
    }

    /// <summary>名字输入对话框:确定后回调;取消/关闭不动。</summary>
    private async Task PromptNameAsync(string title, string label, Func<string, Task> confirm)
    {
        var input = new Input
        {
            PlaceholderText = label,
            MinWidth = 260,
        };
        var result = await TKCode.Arc.Dialog.ShowAsync(this, title, content: input, actions:
        [
            new DialogAction(Tr.R(Lang.Dialog.Cancel), null, ButtonVariant.Ghost),
            new DialogAction(Tr.R(Lang.Dialog.Ok), true, ButtonVariant.Primary),
        ]);
        if (result is true && !string.IsNullOrWhiteSpace(input.Text))
        {
            await confirm(input.Text.Trim());
        }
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

    private void OnHideSelectedClicked(object? sender, RoutedEventArgs e) => _ = Vm.HideSelectedAsync();

    private void OnUnhideSelectedClicked(object? sender, RoutedEventArgs e) => _ = Vm.UnhideSelectedAsync();

    /// <summary>筛选芯片(全部/照片/视频/收藏/旗标):Tag 携带筛选键。</summary>
    private void OnFilterChipClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Button { Tag: string filter })
        {
            _ = Vm.ApplyQuickFilterAsync(filter);
        }
    }

    /// <summary>时间轴卡片下钻:Tag 形如 "year:2024"/"month:2024-05"/"day:2024-05-12"。</summary>
    private void OnTimelineCardTapped(object? sender, RoutedEventArgs e)
    {
        if (sender is Border { Tag: string tapKey })
        {
            _ = Vm.OpenTimelineCardAsync(tapKey);
        }
    }

    /// <summary>排序菜单:CommandParameter 携带 PhotoSort。</summary>
    private void OnSortMenuClicked(object? sender, MenuEntryClickedEventArgs e)
    {
        if (e.Entry.CommandParameter is CView.Infrastructure.Data.PhotoSort sort)
        {
            _ = Vm.SetSortAsync(sort);
        }
    }

    /// <summary>筛选菜单:CommandParameter = all/image/video/favorite/trash + 评分/旗标/色标。</summary>
    private void OnFilterMenuClicked(object? sender, MenuEntryClickedEventArgs e)
    {
        _ = e.Entry.CommandParameter switch
        {
            "image" => Vm.SetFilterAsync(CView.Core.Media.AssetKind.Image, null, trash: false),
            "video" => Vm.SetFilterAsync(CView.Core.Media.AssetKind.Video, null, trash: false),
            "favorite" => Vm.SetFilterAsync(null, true, trash: false),
            "trash" => Vm.SetFilterAsync(null, null, trash: true),
            "hidden" => Vm.SetFilterAsync(null, null, trash: false, hidden: true),
            "rating3" => Vm.SetFilterAsync(null, null, trash: false, ratingMin: 3),
            "rating4" => Vm.SetFilterAsync(null, null, trash: false, ratingMin: 4),
            "flag" => Vm.SetFilterAsync(null, null, trash: false, flag: 1),
            "label-red" => Vm.SetFilterAsync(null, null, trash: false, label: "red"),
            "label-orange" => Vm.SetFilterAsync(null, null, trash: false, label: "orange"),
            "label-green" => Vm.SetFilterAsync(null, null, trash: false, label: "green"),
            "label-blue" => Vm.SetFilterAsync(null, null, trash: false, label: "blue"),
            _ => Vm.SetFilterAsync(null, null, trash: false),
        };
    }

    /// <summary>视图菜单统一路由:网格/排序/筛选/月度条/密度。</summary>
    private async void OnViewMenuClicked(object? sender, MenuEntryClickedEventArgs e)
    {
        switch (e.Entry.CommandParameter)
        {
            case CView.Infrastructure.Data.PhotoSort sort:
                await Vm.SetSortAsync(sort);
                break;
            case GridMode mode:
                await Vm.SetGridModeAsync(mode);
                break;
            case "month":
                await Vm.CycleMonthAsync();
                break;
            case "density":
                await Vm.CycleDensityAsync();
                break;
            case "all":
                await Vm.SetFilterAsync(null, null, trash: false);
                break;
            case "image":
                await Vm.SetFilterAsync(CView.Core.Media.AssetKind.Image, null, trash: false);
                break;
            case "video":
                await Vm.SetFilterAsync(CView.Core.Media.AssetKind.Video, null, trash: false);
                break;
            case "favorite":
                await Vm.SetFilterAsync(null, true, trash: false);
                break;
            case "trash":
                await Vm.SetFilterAsync(null, null, trash: true);
                break;
            case "hidden":
                await Vm.SetFilterAsync(null, null, trash: false, hidden: true);
                break;
            case "rating3":
                await Vm.SetFilterAsync(null, null, trash: false, ratingMin: 3);
                break;
            case "rating4":
                await Vm.SetFilterAsync(null, null, trash: false, ratingMin: 4);
                break;
            case "flag":
                await Vm.SetFilterAsync(null, null, trash: false, flag: 1);
                break;
            case "label-red":
                await Vm.SetFilterAsync(null, null, trash: false, label: "red");
                break;
            case "label-orange":
                await Vm.SetFilterAsync(null, null, trash: false, label: "orange");
                break;
            case "label-green":
                await Vm.SetFilterAsync(null, null, trash: false, label: "green");
                break;
            case "label-blue":
                await Vm.SetFilterAsync(null, null, trash: false, label: "blue");
                break;
        }
    }

    private DispatcherTimer? _selectionTicker;

    /// <summary>选中计数刷新:框选/勾选/暂存三条路径统一计数(轻量轮询)。</summary>
    private void OnSelectionTickerTick(object? sender, EventArgs e)
    {
        (DataContext as GalleryAppViewModel)?.RefreshSelectionState();
    }

    /// <summary>生成回忆影片(当前选中或可见前 30 张)。</summary>
    private void OnMemoryMovieClicked(object? sender, RoutedEventArgs e)
    {
        (DataContext as GalleryAppViewModel)?.GenerateMemoryMovieCommand.Execute(null);
    }

    /// <summary>取消选择按钮。</summary>
    private void OnClearSelectionClicked(object? sender, RoutedEventArgs e)
    {
        (DataContext as GalleryAppViewModel)?.ClearSelectionCommand.Execute(null);
    }

    /// <summary>网格菜单:CommandParameter 携带 GridMode。</summary>
    private void OnGridMenuClicked(object? sender, MenuEntryClickedEventArgs e)
    {
        if (e.Entry.CommandParameter is GridMode mode)
        {
            _ = Vm.SetGridModeAsync(mode);
        }
    }

    /// <summary>搜索框回车/提交。</summary>
    private void OnSearchSubmitted(object? sender, RoutedEventArgs e)
    {
        if (sender is SearchField { Text: { } keyword })
        {
            Vm.Keyword = keyword;
            _ = Vm.ApplyFiltersCommand.ExecuteAsync(null);
        }
    }

    private async void OnCycleMonthClicked(object? sender, RoutedEventArgs e) => await Vm.CycleMonthAsync();

    private async void OnExitHealthClicked(object? sender, RoutedEventArgs e) => await Vm.OpenHealthGroupAsync(null);

    private void OnCloseScenesClicked(object? sender, RoutedEventArgs e) => Vm.CloseScenes();

    /// <summary>保险库:选目录并增量备份,结果写进覆盖层报告。</summary>
    private async void OnVaultBackupClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.SettingsDialog.VaultBackupPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count > 0)
        {
            await Vm.RunVaultBackupAsync(folders[0].Path.LocalPath);
        }
    }

    /// <summary>保险库:选备份目录校验完整性,结果写进覆盖层报告。</summary>
    private async void OnVaultVerifyClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.SettingsDialog.VaultVerifyPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count > 0)
        {
            await Vm.RunVaultVerifyAsync(folders[0].Path.LocalPath);
        }
    }

    private void OnCloseVaultClicked(object? sender, RoutedEventArgs e) => Vm.CloseVault();

    /// <summary>页头「扫描图库」。</summary>
    private void OnScanClicked(object? sender, RoutedEventArgs e) => _ = Vm.RescanAsync();

    /// <summary>页头「添加文件夹」:选目录,里面受支持的媒体复制导入(自动查重)。</summary>
    private async void OnAddFolderClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.Main.ImportFolderPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count > 0)
        {
            await Vm.ImportFolderFromPickerAsync(folders[0].Path.LocalPath);
        }
    }

    private void OnCloseAlbumsClicked(object? sender, RoutedEventArgs e) => Vm.CloseAlbums();

    /// <summary>相簿卡片点击:关总览页进相簿。</summary>
    private void OnAlbumCardTapped(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Border { DataContext: AlbumCardViewModel card })
        {
            _ = Vm.OpenAlbumFromCardAsync(card);
        }
    }

    private void OnCloseHealthSummaryClicked(object? sender, RoutedEventArgs e) => Vm.CloseHealthSummary();

    /// <summary>体检结果卡「进入浏览」:关汇总页进该组浏览墙。</summary>
    private async void OnBrowseHealthGroupClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Button { DataContext: HealthGroupViewModel group })
        {
            await Vm.BrowseHealthGroupAsync(group);
        }
    }

    /// <summary>永久删除确认弹窗:确认后执行(删盘上原文件 + 清库,不可撤销)。</summary>
    private async void OnPurgeRequested(object? sender, EventArgs e)
    {
        var count = Vm.SelectionCount;
        var ok = await CView.Shell.Views.ConfirmWindow.ShowAsync(
            Tr.R(Lang.Main.TrashPurgeConfirmTitle),
            Tr.F(Lang.Main.TrashPurgeConfirmFormat, count),
            this);
        if (ok)
        {
            await Vm.PurgeSelectedAsync();
        }
    }

    /// <summary>回收站列表行「恢复」。</summary>
    private async void OnTrashRestoreRowClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Button { Tag: string id })
        {
            await Vm.RestoreOneAsync(id);
        }
    }

    /// <summary>回收站列表行「永久删除」:确认后删盘上原件 + 清库。</summary>
    private async void OnTrashPurgeRowClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Avalonia.Controls.Button { Tag: string id })
        {
            return;
        }

        var ok = await CView.Shell.Views.ConfirmWindow.ShowAsync(
            Tr.R(Lang.Main.TrashPurgeConfirmTitle),
            Tr.F(Lang.Main.TrashPurgeConfirmFormat, 1),
            this);
        if (ok)
        {
            await Vm.PurgeOneAsync(id);
        }
    }

    /// <summary>点场景封面卡:按该标签进关键词墙。</summary>
    private void OnSceneCardTapped(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Border { Tag: string tag })
        {
            Vm.OpenSceneGroup(tag);
        }
    }

    private void OnExitPeopleClicked(object? sender, RoutedEventArgs e) => Vm.ExitPeople();

    /// <summary>点脸小图:进对应照片的查看器。</summary>
    private void OnFaceClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Button button
            && button.DataContext is CView.Modules.Gallery.ViewModels.FaceCropItemViewModel face)
        {
            face.Open();
        }
    }

    private async void OnOpenAllAlbumsClicked(object? sender, RoutedEventArgs e) =>
        await Vm.OpenAlbumAsync(null);
}
