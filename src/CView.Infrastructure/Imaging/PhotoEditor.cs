using CView.Core.Imaging;
using SkiaSharp;

namespace CView.Infrastructure.Imaging;

/// <summary>
/// 照片编辑渲染管线(纯离线):基调矩阵 + 曲线 LUT 合成一个颜色滤镜,
/// 整图重绘出结果位图。不写回原图——应用结果是新位图,由调用方决定另存副本。
/// </summary>
public static class PhotoEditor
{
    /// <summary>应用参数渲染结果;参数全默认时返回原样拷贝(便于统一走另存管线)。</summary>
    public static SKBitmap Apply(SKBitmap source, Adjustments adjustments, CurvePoints? curve = null)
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
        return result;
    }

    /// <summary>从文件字节加载并应用,直接编码 PNG;另存副本用。</summary>
    public static byte[] ApplyToPng(byte[] imageBytes, Adjustments adjustments, CurvePoints? curve = null)
    {
        using var source = SKBitmap.Decode(imageBytes)
            ?? throw new InvalidDataException("编辑器无法解码图像。");
        using var result = Apply(source, adjustments, curve);
        using var data = result.Encode(SKEncodedImageFormat.Png, 95);
        return data.ToArray();
    }
}
