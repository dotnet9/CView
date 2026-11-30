using Avalonia.Controls;
using Avalonia.Input;
using CView.Modules.Gallery.ViewModels;

namespace CView.Modules.Gallery.Views;

public partial class PhotoCell : UserControl
{
    public PhotoCell()
    {
        InitializeComponent();
        Tapped += (_, _) =>
        {
            if (DataContext is PhotoCellViewModel cell)
            {
                cell.IsSelected = !cell.IsSelected;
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

    /// <summary>框选命中用:取条目状态。</summary>
    public PhotoCellViewModel? ViewModel => DataContext as PhotoCellViewModel;
}
