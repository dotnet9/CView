using Avalonia.Media;

namespace CView.Modules.Music.Views.Player;

/// <summary>
/// 唱盘纹路(原型 .vinyl-disc 的 repeating-radial-gradient:2px 暗纹 / 2px 亮纹)。
/// Avalonia 没有重复渐变,按盘面半径约 165px 把等宽色标一圈圈铺出来;封面圆芯盖住的中心区(约 0.42R 以内)不铺。
/// </summary>
public static class VinylGrooveBrush
{
    private const double GroovePeriod = 4.0 / 165; // 一圈 4px,占盘面半径(约 165px)的比例
    private const double GrooveStart = 0.42;       // 封面圆芯直径占盘面 40%,纹路从芯外缘起

    public static RadialGradientBrush Instance { get; } = Build();

    private static RadialGradientBrush Build()
    {
        var stops = new GradientStops { new GradientStop(Color.Parse("#141719"), 0) };
        var dark = true;
        for (var offset = GrooveStart; offset < 1.0; offset += GroovePeriod / 2)
        {
            var color = Color.Parse(dark ? "#141719" : "#333A3A");
            stops.Add(new GradientStop(color, offset));
            stops.Add(new GradientStop(color, Math.Min(1.0, offset + GroovePeriod / 2)));
            dark = !dark;
        }

        return new RadialGradientBrush { GradientStops = stops };
    }
}
