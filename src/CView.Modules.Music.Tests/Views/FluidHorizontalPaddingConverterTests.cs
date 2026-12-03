using Avalonia;
using CView.Modules.Music.Views.Converters;
using Xunit;

namespace CView.Modules.Music.Tests.Views;

/// <summary>主区左右内边距 = 窗口宽度的 3.4%,夹在 24 与 48 之间(原型 main 的 clamp)。</summary>
public sealed class FluidHorizontalPaddingConverterTests
{
    [Theory]
    [InlineData(0, 24)] // 窄窗取下限
    [InlineData(700, 24)]
    [InlineData(1000, 34)]
    [InlineData(1360, 46.24)] // 快照同宽:3.4vw
    [InlineData(1412, 48)]
    [InlineData(1920, 48)] // 宽窗取上限
    public void OfWidth_ClampsBetween24And48(double width, double expected)
    {
        Assert.Equal(expected, FluidHorizontalPaddingConverter.OfWidth(width), 3);
    }

    [Fact]
    public void Convert_ReturnsHorizontalOnlyPadding()
    {
        var converter = new FluidHorizontalPaddingConverter();

        var thickness = Assert.IsType<Thickness>(converter.Convert(1000.0, typeof(Thickness), null!, null!));

        Assert.Equal(new Thickness(34, 0, 34, 0), thickness);
    }

    [Fact]
    public void Convert_NonNumber_FallsBackToMinimum()
    {
        var converter = new FluidHorizontalPaddingConverter();

        Assert.Equal(new Thickness(24, 0, 24, 0), converter.Convert("wide", typeof(Thickness), null!, null!));
    }
}
