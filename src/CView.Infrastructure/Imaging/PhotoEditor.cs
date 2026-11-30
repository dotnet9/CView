using CView.Core.Imaging;
using SkiaSharp;

namespace CView.Infrastructure.Imaging;

/// <summary>几何变换:顺时针 90° 步数(0..3)+ 水平/垂直镜像。</summary>
public readonly record struct TransformOp(int RotateQuarter = 0, bool FlipH = false, bool FlipV = false)
{
    public bool IsIdentity => RotateQuarter % 4 == 0 && !FlipH && !FlipV;
}

/// <summary>
/// 照片编辑渲染管线(纯离线):基调矩阵 + 曲线 LUT 合成一个颜色滤镜 →
/// .cube 3D LUT 逐像素三线性采样(给了才跑)→ HSL 八色分通道(给了才跑)→
/// 旋转/镜像几何变换出最终位图。
/// 不写回原图——结果是新位图,由调用方决定另存副本。
/// </summary>
public static class PhotoEditor
{
    /// <summary>应用参数渲染结果;全默认时返回原样拷贝(便于统一走另存管线)。</summary>
    public static SKBitmap Apply(SKBitmap source, Adjustments adjustments,
        CurvePoints? curve = null, TransformOp transform = default, CubeLut? cube = null,
        HslMixer? hsl = null)
    {
        using var colored = ApplyColor(source, adjustments, curve, cube, hsl);
        return ApplyTransform(colored, transform);
    }

    /// <summary>从文件字节加载并应用,直接编码 PNG;另存副本用。</summary>
    public static byte[] ApplyToPng(byte[] imageBytes, Adjustments adjustments,
        CurvePoints? curve = null, TransformOp transform = default, CubeLut? cube = null,
        HslMixer? hsl = null)
    {
        using var source = SKBitmap.Decode(imageBytes)
            ?? throw new InvalidDataException("编辑器无法解码图像。");
        using var result = Apply(source, adjustments, curve, transform, cube, hsl);
        using var data = result.Encode(SKEncodedImageFormat.Png, 95);
        return data.ToArray();
    }

    /// <summary>颜色段:基调矩阵 + 曲线表滤镜合成,再逐像素过 .cube 3D LUT 与 HSL 分通道(给了才跑)。</summary>
    private static SKBitmap ApplyColor(SKBitmap source, Adjustments adjustments,
        CurvePoints? curve, CubeLut? cube, HslMixer? hsl = null)
    {
        var result = new SKBitmap(source.Width, source.Height);
        using var canvas = new SKCanvas(result);
        using var paint = new SKPaint();
        if (!adjustments.IsIdentity)
        {
            paint.ColorFilter = SKColorFilter.CreateColorMatrix(adjustments.ToColorMatrix());
        }

        if (curve is { Points.Count: > 0 } points)
        {
            // 单表同时作用于 R/G/B(灰度曲线语义)。
            var tableFilter = SKColorFilter.CreateTable(points.ToLut());
            paint.ColorFilter = paint.ColorFilter is null
                ? tableFilter
                : SKColorFilter.CreateCompose(tableFilter, paint.ColorFilter);
        }

        canvas.DrawBitmap(source, 0, 0, paint);
        if (cube is not null)
        {
            ApplyCubeInPlace(result, cube);
        }

        if (hsl is not null && !hsl.IsIdentity)
        {
            ApplyHslInPlace(result, hsl);
        }

        return result;
    }

    /// <summary>.cube 逐像素三线性采样(0..1 域,原地写回)。</summary>
    private static void ApplyCubeInPlace(SKBitmap bitmap, CubeLut cube)
    {
        var pixels = bitmap.Pixels;
        for (var i = 0; i < pixels.Length; i++)
        {
            var pixel = pixels[i];
            var (r, g, b) = cube.Sample(pixel.Red / 255f, pixel.Green / 255f, pixel.Blue / 255f);
            pixels[i] = new SKColor((byte)MathF.Round(r * 255), (byte)MathF.Round(g * 255),
                (byte)MathF.Round(b * 255), pixel.Alpha);
        }

        bitmap.Pixels = pixels;
    }

    /// <summary>HSL 八色分通道逐像素应用(原地写回)。</summary>
    private static void ApplyHslInPlace(SKBitmap bitmap, HslMixer hsl)
    {
        var pixels = bitmap.Pixels;
        for (var i = 0; i < pixels.Length; i++)
        {
            var pixel = pixels[i];
            var (r, g, b) = hsl.ApplyPixel(pixel.Red, pixel.Green, pixel.Blue);
            pixels[i] = new SKColor(r, g, b, pixel.Alpha);
        }

        bitmap.Pixels = pixels;
    }

    /// <summary>几何段:旋转 90° 步数与镜像;奇数次旋转交换宽高。</summary>
    private static SKBitmap ApplyTransform(SKBitmap source, TransformOp transform)
    {
        if (transform.IsIdentity)
        {
            return source.Copy();
        }

        var quarter = ((transform.RotateQuarter % 4) + 4) % 4;
        var swap = quarter is 1 or 3;
        var width = swap ? source.Height : source.Width;
        var height = swap ? source.Width : source.Height;
        var result = new SKBitmap(width, height);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Black);
        canvas.Translate(width / 2f, height / 2f);
        canvas.RotateDegrees(quarter * 90);
        canvas.Scale(transform.FlipH ? -1 : 1, transform.FlipV ? -1 : 1);
        canvas.DrawBitmap(source, -source.Width / 2f, -source.Height / 2f);
        return result;
    }
}
