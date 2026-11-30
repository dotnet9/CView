using Avalonia;
using Avalonia.Controls;

namespace CView.Modules.Gallery.Views;

/// <summary>
/// 轻量瀑布流面板:子项按声明顺序放入当前最矮的列(经典 masonry)。
/// 列数/间距为样式属性,行虚拟化外层不变;列宽由可用宽度均分。
/// </summary>
public class MasonryPanel : Panel
{
    public static readonly StyledProperty<int> ColumnCountProperty =
        AvaloniaProperty.Register<MasonryPanel, int>(nameof(ColumnCount), 6);

    public static readonly StyledProperty<double> ColumnSpacingProperty =
        AvaloniaProperty.Register<MasonryPanel, double>(nameof(ColumnSpacing), 8.0);

    public int ColumnCount
    {
        get => GetValue(ColumnCountProperty);
        set => SetValue(ColumnCountProperty, value);
    }

    public double ColumnSpacing
    {
        get => GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var columns = Math.Max(1, ColumnCount);
        var spacing = ColumnSpacing;
        var columnWidth = (availableSize.Width - spacing * (columns - 1)) / columns;
        if (double.IsInfinity(availableSize.Width) || columnWidth <= 0)
        {
            columnWidth = 280;
        }

        var heights = new double[columns];
        Size? lastDesired = null;
        foreach (var child in Children)
        {
            child.Measure(new Size(columnWidth, double.PositiveInfinity));
            var height = child.DesiredSize.Height;
            var column = IndexOfShortest(heights);
            heights[column] += height + spacing;
            lastDesired = new Size(columns * columnWidth + (columns - 1) * spacing,
                heights.Max());
        }

        return lastDesired ?? new Size();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var columns = Math.Max(1, ColumnCount);
        var spacing = ColumnSpacing;
        var columnWidth = (finalSize.Width - spacing * (columns - 1)) / columns;
        var heights = new double[columns];

        foreach (var child in Children)
        {
            var column = IndexOfShortest(heights);
            var height = child.DesiredSize.Height;
            var x = column * (columnWidth + spacing);
            child.Arrange(new Rect(x, heights[column], columnWidth, height));
            heights[column] += height + spacing;
        }

        return finalSize;
    }

    private static int IndexOfShortest(double[] heights)
    {
        var index = 0;
        for (var i = 1; i < heights.Length; i++)
        {
            if (heights[i] < heights[index])
            {
                index = i;
            }
        }

        return index;
    }
}
