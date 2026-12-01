using Avalonia.Controls;
using Avalonia.Input;
using CView.Modules.Gallery.ViewModels;

namespace CView.Modules.Gallery.Views;

public partial class PhotoCell : UserControl
{
    public PhotoCell()
    {
        InitializeComponent();
        // 单击直接进查看器(Windows 照片语义,M54);Ctrl/Shift 单击仍切换选中供批量操作。
        // 修饰键在 PointerPressed 捕获(TappedEventArgs 不携带)。
        Tapped += (_, _) =>
        {
            if (DataContext is not PhotoCellViewModel cell)
            {
                return;
            }

            if (_ctrlOrShift)
            {
                cell.IsSelected = !cell.IsSelected;
            }
            else
            {
                cell.NotifyOpen();
            }
        };
        DoubleTapped += (_, _) =>
        {
            if (DataContext is PhotoCellViewModel cell)
            {
                cell.NotifyOpen();
            }
        };
    }

    private bool _ctrlOrShift;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var props = e.GetCurrentPoint(this).Properties;
        _ctrlOrShift = e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Shift)
            || props.IsRightButtonPressed;
    }

    /// <summary>框选命中用:取条目状态。</summary>
    public PhotoCellViewModel? ViewModel => DataContext as PhotoCellViewModel;
}
