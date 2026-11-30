using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.Modules.Gallery.ViewModels;
using CView.Shell.Views;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;
namespace CView.Modules.Gallery.Views;

/// <summary>照片编辑窗口:基调滑杆 + 曲线档位 + HSL 分通道,预览即时重渲;预览区拖拽框选裁剪;Esc 关闭。</summary>
public partial class EditorWindow : Window
{
    private bool _cropDragging;
    private Point? _cropStart;

    public EditorWindow(EditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.PropertyChanged += (_, e) =>
        {
            // 裁剪矩形随 VM 变化重画(拖拽提交/清除/重置)。
            if (e.PropertyName is nameof(EditorViewModel.CropX)
                or nameof(EditorViewModel.CropY)
                or nameof(EditorViewModel.CropW)
                or nameof(EditorViewModel.CropH))
            {
                DrawCropOverlay();
            }
        };
        PreviewHost.PointerPressed += OnCropPointerPressed;
        PreviewHost.PointerMoved += OnCropPointerMoved;
        PreviewHost.PointerReleased += OnCropPointerReleased;
        viewModel.RequestClose += (_, _) => Close();
        Closed += (_, _) => viewModel.DisposePreview();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }

    private EditorViewModel? Vm => DataContext as EditorViewModel;

    // —— 裁剪框选:拖拽画归一化矩形,松手提交 VM;VM 变化时重画覆盖层 ——

    private void OnCropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(PreviewHost).Properties.IsLeftButtonPressed && Vm is not null)
        {
            _cropDragging = true;
            _cropStart = e.GetPosition(PreviewHost);
            e.Pointer.Capture(PreviewHost);
            e.Handled = true;
        }
    }

    private void OnCropPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_cropDragging || _cropStart is not { } start || Vm is null)
        {
            return;
        }

        DrawCropVisual(start, e.GetPosition(PreviewHost));
        e.Handled = true;
    }

    private void OnCropPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_cropDragging || _cropStart is not { } start || Vm is null)
        {
            return;
        }

        _cropDragging = false;
        _cropStart = null;
        e.Pointer.Capture(null);
        var end = e.GetPosition(PreviewHost);
        var (x, y, w, h) = NormalizeCrop(start, end);
        Vm.SetCrop(x, y, w, h);
        DrawCropOverlay();
        e.Handled = true;
    }

    /// <summary>起止点 → 归一化矩形(负向拖拽自动换角,钳到 0..1)。</summary>
    private (float X, float Y, float W, float H) NormalizeCrop(Point start, Point end)
    {
        var width = PreviewHost.Bounds.Width;
        var height = PreviewHost.Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return (0, 0, 0, 0);
        }

        var x = (float)Math.Min(start.X, end.X) / (float)width;
        var y = (float)Math.Min(start.Y, end.Y) / (float)height;
        var w = (float)Math.Abs(end.X - start.X) / (float)width;
        var h = (float)Math.Abs(end.Y - start.Y) / (float)height;
        return (Math.Clamp(x, 0f, 1f), Math.Clamp(y, 0f, 1f),
            Math.Clamp(w, 0f, 1f), Math.Clamp(h, 0f, 1f));
    }

    /// <summary>按 VM 的归一化矩形重画覆盖层(清除/重置时隐藏)。</summary>
    private void DrawCropOverlay()
    {
        if (Vm is not { } vm || !vm.HasCrop)
        {
            CropRectVisual.IsVisible = false;
            return;
        }

        DrawCropVisual(new Point(vm.CropX * PreviewHost.Bounds.Width, vm.CropY * PreviewHost.Bounds.Height),
            new Point((vm.CropX + vm.CropW) * PreviewHost.Bounds.Width,
                (vm.CropY + vm.CropH) * PreviewHost.Bounds.Height));
    }

    private void DrawCropVisual(Point start, Point end)
    {
        Canvas.SetLeft(CropRectVisual, Math.Min(start.X, end.X));
        Canvas.SetTop(CropRectVisual, Math.Min(start.Y, end.Y));
        CropRectVisual.Width = Math.Abs(end.X - start.X);
        CropRectVisual.Height = Math.Abs(end.Y - start.Y);
        CropRectVisual.IsVisible = true;
    }

    /// <summary>裁剪标签按钮:点击清除框选。</summary>
    private void OnCropClearClicked(object? sender, RoutedEventArgs e)
    {
        Vm?.ClearCropCommand.Execute(null);
    }

    /// <summary>导入 .cube 3D LUT 文件。</summary>
    private async void OnImportLutClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || DataContext is not EditorViewModel vm)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Tr.R(Lang.Editor.LutPickerTitle),
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("cube LUT") { Patterns = ["*.cube"] },
            ],
        });
        if (files.Count > 0)
        {
            vm.SetCubeLut(files[0].Path.LocalPath);
        }
    }
}
