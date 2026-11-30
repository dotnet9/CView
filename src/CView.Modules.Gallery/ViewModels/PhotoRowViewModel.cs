using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>行种类:照片行或月度分组头。</summary>
public enum PhotoRowKind
{
    Photos,
    MonthHeader,
}

/// <summary>
/// 网格行:按模式给定的列数横排;外层纵向虚拟化只实例化视口内的行。
/// </summary>
public partial class PhotoRowViewModel : ObservableObject
{
    private readonly int _columns;

    private PhotoRowViewModel(PhotoRowKind kind, string headerText, int columns)
    {
        Kind = kind;
        HeaderText = headerText;
        _columns = columns;
        for (var i = 0; i < columns; i++)
        {
            Cells.Add(null);
        }
    }

    public PhotoRowViewModel(int columns) : this(PhotoRowKind.Photos, string.Empty, columns)
    {
    }

    public static PhotoRowViewModel MonthHeader(string text) =>
        new(PhotoRowKind.MonthHeader, text, 0);

    public PhotoRowKind Kind { get; }

    public string HeaderText { get; }

    /// <summary>列数(模式给定;分组头行恒 0)。</summary>
    public int Columns => Kind == PhotoRowKind.MonthHeader ? 0 : _columns;

    /// <summary>月度分组头行:模板据此显示文字、隐藏照片格。</summary>
    public bool IsHeader => Kind == PhotoRowKind.MonthHeader;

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

    public bool IsFull => Kind == PhotoRowKind.MonthHeader || Cells.All(c => c is not null);
}
