using System.Buffers.Binary;

namespace CView.Core.Media;

/// <summary>
/// JPEG EXIF 拍摄时间读取:手解 APP1 段的 TIFF 结构,
/// 只取 DateTimeOriginal(+OffsetTimeOriginal 时区),不引第三方元数据库。
/// 时间优先级:拍摄时间 &gt; 文件时间(扫描器兜底);非 JPEG / 无 EXIF / 解析失败一律返回 null。
/// </summary>
public static class ExifReader
{
    /// <summary>EXIF 元数据都在文件头部,读前 128KB 足够,大图不整读。</summary>
    private const int ProbeBytes = 128 * 1024;

    /// <summary>读 JPEG 的拍摄时间;带时区偏移用偏移,否则按本地时区解释。</summary>
    public static DateTimeOffset? ReadCaptureTime(string filePath)
    {
        try
        {
            return ReadCaptureTime(HeadOf(filePath, ProbeBytes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>读 JPEG 的拍摄时间;带时区偏移用偏移,否则按本地时区解释。</summary>
    public static DateTimeOffset? ReadCaptureTime(ReadOnlySpan<byte> jpeg)
    {
        // TIFF 在 APP1 段内的绝对偏移 + SubIFD 在 TIFF 内的偏移;未找到 tiffStart = -1。
        var (tiffStart, exifIfd) = LocateExifIfd(jpeg);
        if (tiffStart < 0)
        {
            return null;
        }

        var tiff = jpeg[tiffStart..];
        var date = ReadAscii(tiff, exifIfd, TagDateTimeOriginal);
        if (date is null)
        {
            return null;
        }

        if (!TryParseDateTime(date, out var local))
        {
            return null;
        }

        var offsetText = ReadAscii(tiff, exifIfd, TagOffsetTimeOriginal);
        var offsetMinutes = offsetText is null ? 0 : ParseOffsetMinutes(offsetText);
        return new DateTimeOffset(local, TimeSpan.FromMinutes(offsetMinutes));
    }

    private const ushort TagExifIfdPointer = 0x8769;
    private const ushort TagDateTimeOriginal = 0x9003;
    private const ushort TagOffsetTimeOriginal = 0x9011;

    /// <summary>定位 Exif SubIFD;返回 TIFF 在 jpeg 内的绝对偏移与 SubIFD 在 TIFF 内的偏移。</summary>
    private static (int TiffStart, int ExifIfdOffset) LocateExifIfd(ReadOnlySpan<byte> jpeg)
    {
        // SOI(FF D8)后逐段走:FF marker + 2 字节大端段长。
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return (-1, 0);
        }

        var position = 2;
        while (position + 4 <= jpeg.Length)
        {
            if (jpeg[position] != 0xFF)
            {
                return (-1, 0); // 段结构坏了,不再猜。
            }

            var marker = jpeg[position + 1];
            if (marker == 0xD8 || (marker >= 0xD0 && marker <= 0xD7) || marker == 0x01)
            {
                position += 2; // 无长度段。
                continue;
            }

            if (marker == 0xD9 || marker == 0xDA)
            {
                return (-1, 0); // EOI / SOS:头部已走完。
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(position + 2)..]);
            if (length < 2 || position + 2 + length > jpeg.Length)
            {
                return (-1, 0);
            }

            if (marker == 0xE1 && length >= 10 && HasExifHeader(jpeg.Slice(position + 4, 6)))
            {
                // TIFF 起点 = marker(2) + 段长(2) + 「Exif\0\0」(6) = position+10;
                // 段总占用 = 2 + length,余下 TIFF 大小 = length - 10。
                var tiffStart = position + 10;
                var exifIfd = FindExifIfdOffset(jpeg[tiffStart..]);
                return exifIfd < 0 ? (-1, 0) : (tiffStart, exifIfd);
            }

            position += 2 + length;
        }

        return (-1, 0);
    }

    private static bool HasExifHeader(ReadOnlySpan<byte> payload) =>
        payload.SequenceEqual("Exif\0\0"u8);

    /// <summary>TIFF 头 → IFD0 → ExifIFD 指针;返回 SubIFD 偏移,找不到 -1。</summary>
    private static int FindExifIfdOffset(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8)
        {
            return -1;
        }

        var littleEndian = tiff[0] == 0x49 && tiff[1] == 0x49;
        var bigEndian = tiff[0] == 0x4D && tiff[1] == 0x4D;
        if (!littleEndian && !bigEndian)
        {
            return -1;
        }

        var magic = littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(tiff[2..])
            : BinaryPrimitives.ReadUInt16BigEndian(tiff[2..]);
        if (magic != 42)
        {
            return -1;
        }

        var ifd0 = littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..])
            : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (ifd0 + 2 > (uint)tiff.Length)
        {
            return -1;
        }

        var cursor = (int)ifd0;
        var entryCount = ReadU16(tiff, ref cursor, littleEndian);
        if (cursor + entryCount * 12 > tiff.Length)
        {
            return -1;
        }

        for (var i = 0; i < entryCount; i++)
        {
            var entry = tiff.Slice(cursor + i * 12, 12);
            var tag = littleEndian
                ? BinaryPrimitives.ReadUInt16LittleEndian(entry)
                : BinaryPrimitives.ReadUInt16BigEndian(entry);
            if (tag == TagExifIfdPointer)
            {
                var value = littleEndian
                    ? BinaryPrimitives.ReadUInt32LittleEndian(entry[8..])
                    : BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
                return value + 2 <= (uint)tiff.Length ? (int)value : -1;
            }
        }

        return -1;
    }

    /// <summary>在 IFD 里找 ASCII 标签,去掉结尾 \0;端序取自 TIFF 头(SubIFD 不带自己的标记)。</summary>
    private static string? ReadAscii(ReadOnlySpan<byte> tiff, int ifdOffset, ushort tag)
    {
        if (tiff.Length < 2 || ifdOffset + 2 > tiff.Length)
        {
            return null;
        }

        var littleEndian = tiff[0] == 0x49 && tiff[1] == 0x49;
        var bigEndian = tiff[0] == 0x4D && tiff[1] == 0x4D;
        if (!littleEndian && !bigEndian)
        {
            return null;
        }

        var cursor = ifdOffset;
        var entryCount = ReadU16(tiff, ref cursor, littleEndian);
        if (cursor + entryCount * 12 > tiff.Length)
        {
            return null;
        }

        for (var i = 0; i < entryCount; i++)
        {
            var entry = tiff.Slice(cursor + i * 12, 12);
            var entryTag = littleEndian
                ? BinaryPrimitives.ReadUInt16LittleEndian(entry)
                : BinaryPrimitives.ReadUInt16BigEndian(entry);
            if (entryTag != tag)
            {
                continue;
            }

            var count = littleEndian
                ? BinaryPrimitives.ReadUInt32LittleEndian(entry[4..])
                : BinaryPrimitives.ReadUInt32BigEndian(entry[4..]);
            ReadOnlySpan<byte> value = count <= 4
                ? entry.Slice(8, (int)count)
                : ReadAt(tiff, littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(entry[8..])
                    : BinaryPrimitives.ReadUInt32BigEndian(entry[8..]), count);
            if (value.Length == 0)
            {
                return null;
            }

            var text = System.Text.Encoding.ASCII.GetString(value.TrimEnd((byte)0));
            return text.Length == 0 ? null : text;
        }

        return null;
    }

    private static ReadOnlySpan<byte> ReadAt(ReadOnlySpan<byte> tiff, uint offset, uint count)
    {
        if (offset + count > (uint)tiff.Length)
        {
            return default;
        }

        return tiff.Slice((int)offset, (int)count);
    }

    private static ushort ReadU16(ReadOnlySpan<byte> data, ref int cursor, bool littleEndian)
    {
        var value = littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(data[cursor..])
            : BinaryPrimitives.ReadUInt16BigEndian(data[cursor..]);
        cursor += 2;
        return value;
    }

    /// <summary>EXIF 时间格式「yyyy:MM:dd HH:mm:ss」。</summary>
    private static bool TryParseDateTime(string text, out DateTime value) =>
        DateTime.TryParseExact(
            text,
            "yyyy:MM:dd HH:mm:ss",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out value);

    /// <summary>「+08:00」→ 分钟;解析不动按 0(本地时区)处理。</summary>
    private static int ParseOffsetMinutes(string text)
    {
        var sign = text.Length > 0 && text[0] == '-' ? -1 : 1;
        var body = text.TrimStart('+', '-');
        var parts = body.Split(':');
        if (parts.Length == 2 &&
            int.TryParse(parts[0], out var hours) &&
            int.TryParse(parts[1], out var minutes))
        {
            return sign * (hours * 60 + minutes);
        }

        return 0;
    }

    private static byte[] HeadOf(string filePath, int count)
    {
        using var stream = File.OpenRead(filePath);
        var buffer = new byte[Math.Min(count, stream.Length)];
        stream.ReadExactly(buffer);
        return buffer;
    }
}
