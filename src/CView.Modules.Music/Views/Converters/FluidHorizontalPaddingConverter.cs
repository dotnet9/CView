using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;

namespace CView.Modules.Music.Views.Converters;

/// <summary>
/// 主区左右内边距(原型 main{padding:24px clamp(24px,3.4vw,48px) …}):取窗口宽度的 3.4%,
/// 夹在 24 到 48 之间——窄窗 24、宽窗 48,中间线性。
/// </summary>
public sealed class FluidHorizontalPaddingConverter : IValueConverter
{
    public const double Min = 24;

    public const double Max = 48;

    public const double Ratio = 0.034;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var padding = OfWidth(value is double width ? width : 0);
        return new Thickness(padding, 0, padding, 0);
    }

    /// <summary>某窗口宽度下的左右内边距。</summary>
    public static double OfWidth(double windowWidth) => Math.Clamp(windowWidth * Ratio, Min, Max);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
