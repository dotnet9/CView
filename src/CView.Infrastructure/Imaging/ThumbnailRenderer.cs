using SkiaSharp;

namespace CView.Infrastructure.Imaging;

/// <summary>缩略图渲染:解码原图 → 等比缩到档位最长边 → JPEG 落盘字节。</summary>
public static class ThumbnailRenderer
{
    private const int JpegQuality = 85;

    /// <summary>把源图字节渲染为指定最长边的 JPEG;失败抛 <see cref="InvalidDataException" />。</summary>
    public static byte[] Render(byte[] sourceBytes, int longestEdge)
    {
        using var source = SKBitmap.Decode(sourceBytes);
        if (source is null)
        {
            throw new InvalidDataException("无法解码图像,可能是不支持的格式或损坏文件。");
        }

        var scale = Math.Min((float)longestEdge / Math.Max(source.Width, source.Height), 1f);
        var width = Math.Max(1, (int)(source.Width * scale));
        var height = Math.Max(1, (int)(source.Height * scale));

        using var resized = source.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
        return encoded.ToArray();
    }
}
