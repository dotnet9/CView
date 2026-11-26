using System.Collections;
using System.Globalization;
using Avalonia.Data.Converters;
using TKCode.Arc;

namespace CView.App.Views;

/// <summary>
/// 两值相等比较(引用或 Equals):{MultiBinding {Binding} {Binding DataContext.Selected, ...}} 之类,
/// 给「列表行高亮当前选中」用——Arc 没有 ListBox 主题,列表用 ItemsControl+按钮自建。
/// </summary>
public sealed class EqualsConverter : IMultiValueConverter
{
    public static readonly EqualsConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count < 2)
        {
            return false;
        }

        var first = values[0];
        var second = values[1];
        if (first is null || second is null)
        {
            return false;
        }

        return ReferenceEquals(first, second) || Equals(first, second);
    }
}

/// <summary>
/// [当前项, 选中项] → ButtonVariant:相等给 Secondary(强调填充),否则 Ghost。配合 MultiBinding 元素形式。
/// </summary>
public sealed class SelectedVariantConverter : IMultiValueConverter
{
    public static readonly SelectedVariantConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count >= 2 && values[0] is not null
            && (ReferenceEquals(values[0], values[1]) || Equals(values[0], values[1])))
        {
            return ButtonVariant.Secondary;
        }

        return ButtonVariant.Ghost;
    }
}

