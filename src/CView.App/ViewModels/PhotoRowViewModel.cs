using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CView.App.ViewModels;

/// <summary>
/// 网格行:按模式给定的列数横排;外层纵向虚拟化只实例化视口内的行。
/// </summary>
public partial class PhotoRowViewModel : ObservableObject
{
    public PhotoRowViewModel(int columns)
    {
        for (var i = 0; i < columns; i++)
        {
            Cells.Add(null);
        }
    }

    /// <summary>固定长度,空位为 null 占位;占位保证行高与列对齐稳定。</summary>
    public ObservableCollection<PhotoCellViewModel?> Cells { get; } = new();

    public void Append(PhotoCellViewModel cell)
    {
        var slot = Cells.IndexOf(null);
        if (slot >= 0)
        {
            Cells[slot] = cell;
        }
    }

    public bool IsFull => Cells.All(c => c is not null);
}
