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

        // 胶片条:建好与翻页后把当前项滚到视口中央(等布局完成再滚)。
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewerViewModel.HasFilmstrip) ||
                e.PropertyName == nameof(ViewerViewModel.PositionLabel))
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(CenterFilmstrip);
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

    /// <summary>AI 分析(对齐原型 .detail-ai):发事件给宿主,关窗后主窗 AI 面板预填提问。</summary>
    private void OnAiAnalyzeClicked(object? sender, RoutedEventArgs e) => _vm.AiAnalyzeCommand.Execute(null);

    private void ResetPan()
    {
        _pan.X = 0;
        _pan.Y = 0;
    }

    /// <summary>胶片条点击跳转:Tag 即查询位次。</summary>
    private void OnFilmstripTapped(object? sender, RoutedEventArgs e)
    {
        if (sender is Border { Tag: int index })
        {
            _ = _vm.JumpToAsync(index);
        }
    }

    /// <summary>把当前项滚到胶片条视口中央;单项占宽 60(56 卡 + 4 间距)。</summary>
    private void CenterFilmstrip()
    {
        if (FilmstripScroller.Bounds.Width <= 0 || _vm.Filmstrip.Count == 0)
        {
            return;
        }

        const int itemExtent = 60;
        var target = _vm.Index * itemExtent + itemExtent / 2 - FilmstripScroller.Bounds.Width / 2;
        FilmstripScroller.Offset = new Vector(Math.Max(0, target), 0);
    }
}
