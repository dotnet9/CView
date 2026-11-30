using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using CView.Modules.Gallery.ViewModels;
using CView.Shell.Views;

namespace CView.Modules.Gallery.Views;

/// <summary>查看器窗口:←/→ 翻页,Esc 关闭,滚轮缩放,按住拖动平移。</summary>
public partial class ViewerWindow : Window
{
    private readonly ViewerViewModel _vm;
    private readonly ScaleTransform _zoom = new();
    private readonly TranslateTransform _pan = new();
    private Avalonia.Threading.DispatcherTimer? _slideshow;
    private Point _dragOrigin;
    private bool _dragging;

    public ViewerWindow(ViewerViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;

        var zoomBinding = new Avalonia.Data.Binding("Zoom") { Source = _vm };
        _zoom.Bind(ScaleTransform.ScaleXProperty, zoomBinding);
        _zoom.Bind(ScaleTransform.ScaleYProperty, zoomBinding);
        Photo.RenderTransform = new TransformGroup { Children = { _zoom, _pan } };
        Photo.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

        _vm.RequestClose += (_, _) => Close();
        Closed += (_, _) =>
        {
            _slideshow?.Stop();
            _vm.Dispose();
        };

        // 幻灯片:间隔随 VM 状态起停,节拍翻页并循环回第一张。
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ViewerViewModel.SlideshowSeconds))
            {
                return;
            }

            _slideshow?.Stop();
            if (_vm.SlideshowSeconds > 0)
            {
                _slideshow = new Avalonia.Threading.DispatcherTimer(
                    TimeSpan.FromSeconds(_vm.SlideshowSeconds), Avalonia.Threading.DispatcherPriority.Background,
                    (_, _) => _vm.SlideshowTick());
                _slideshow.Start();
            }
        };

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Left:
                    _ = _vm.PreviousCommand.ExecuteAsync(null);
                    ResetView();
                    break;
                case Key.Right:
                    _ = _vm.NextCommand.ExecuteAsync(null);
                    ResetView();
                    break;
                case Key.Escape:
                    Close();
                    break;
            }
        };

        PointerWheelChanged += (_, e) =>
        {
            _vm.ApplyZoomStep(e.Delta.Y > 0 ? 1 : -1);
            if (_vm.Zoom <= 1.0)
            {
                ResetPan();
            }
        };

        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _dragging = true;
                _dragOrigin = e.GetPosition(this);
            }
        };

        PointerReleased += (_, _) => _dragging = false;

        PointerMoved += (_, e) =>
        {
            if (!_dragging || _vm.Zoom <= 1.0)
            {
                return;
            }

            var position = e.GetPosition(this);
            _pan.X += position.X - _dragOrigin.X;
            _pan.Y += position.Y - _dragOrigin.Y;
            _dragOrigin = position;
        };
    }

    private void ResetView()
    {
        _vm.ResetView();
        ResetPan();
    }

    /// <summary>编辑当前照片:基调与曲线,另存副本不写回原图。</summary>
    private void OnEditClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm.CurrentFilePath is not { } path)
        {
            return;
        }

        try
        {
            AppDialogs.ShowModeless(this, new EditorWindow(new EditorViewModel(path)));
        }
        catch (InvalidDataException)
        {
            // 解不开的图不开编辑器。
        }
    }

    private void ResetPan()
    {
        _pan.X = 0;
        _pan.Y = 0;
    }
}
