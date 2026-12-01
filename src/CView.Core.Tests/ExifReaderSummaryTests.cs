using System.Buffers.Binary;
using CView.Core.Media;

using Xunit;

namespace CView.Core.Tests;

/// <summary>
/// EXIF 摘要解析:合成 JPEG(SOI+APP1「Exif\0\0」+TIFF)驱动。
/// ASCII 必须 NUL 结尾——缺 NUL 的 4 字节串会落 entry 内联路径,把偏移当内容(回归陷阱)。
/// </summary>
public sealed class ExifReaderSummaryTests
{
    [Fact]
    public void LittleEndianTiff_ParsesAllFields()
    {
        var jpeg = BuildExifJpeg(littleEndian: true, make: "Canon", model: "Canon EOS R6");
        var summary = ExifReader.ReadSummary(jpeg);

        Assert.NotNull(summary);
        Assert.Equal("Canon EOS R6", summary!.Camera); // Model 已含品牌 → 不重复拼接
        Assert.Equal("RF 35mm", summary.Lens);
        Assert.Equal(2.8, summary.Aperture!.Value, precision: 3);
        Assert.Equal(0.004, summary.ExposureSeconds!.Value, precision: 6);
        Assert.Equal(200, summary.Iso);
        Assert.Equal(35.0, summary.FocalLengthMm!.Value, precision: 3);
        var captured = Assert.NotNull(summary.CapturedAt);
        Assert.Equal(new DateTimeOffset(2024, 5, 18, 14, 20, 0, TimeSpan.FromHours(8)), captured);
    }

    [Fact]
    public void BigEndianTiff_ParsesSameValues()
    {
        var summary = ExifReader.ReadSummary(BuildExifJpeg(littleEndian: false, make: "Sony", model: "ILCE-7M4"));

        Assert.NotNull(summary);
        Assert.Equal("Sony ILCE-7M4", summary!.Camera);
        Assert.Equal(200, summary.Iso);
        Assert.Equal(2.8, summary.Aperture!.Value, precision: 3);
    }

    [Fact]
    public void MakeWithoutModelPrefix_GetsJoined()
    {
        var summary = ExifReader.ReadSummary(BuildExifJpeg(littleEndian: true, make: "Sony", model: "Alpha 7 IV"));
        Assert.Equal("Sony Alpha 7 IV", summary!.Camera);
    }

    [Fact]
    public void JpegWithoutExif_ReturnsNull()
    {
        Assert.Null(ExifReader.ReadSummary([0xFF, 0xD8, 0xFF, 0xD9]));
    }

    [Fact]
    public void ReadCaptureTime_StillWorksOnSameFixture()
    {
        var time = ExifReader.ReadCaptureTime(BuildExifJpeg(littleEndian: true, make: "Canon", model: "Canon EOS R6"));
        Assert.NotNull(time);
        Assert.Equal(TimeSpan.FromHours(8), time!.Value.Offset);
    }

    // —— 合成器:最小 JPEG + 手工线性布局的 TIFF(IFD0:Make/Model/ExifIFD 指针;ExifIFD:曝光三要素+时间+镜头) ——

    private static byte[] BuildExifJpeg(bool littleEndian, string make, string model)
    {
        // ASCII 全带 NUL 结尾,确保走 offset 路径而非 4 字节内联。
        var makeBytes = Ascii(make + "\0");
        var modelBytes = Ascii(model + "\0");
        var lensBytes = Ascii("RF 35mm\0");

        var ifd0Offset = 8;
        var makeOffset = ifd0Offset + 2 + 3 * 12 + 4;
        var modelOffset = makeOffset + makeBytes.Length;
        var exifIfdOffset = modelOffset + modelBytes.Length;
        var valueBase = exifIfdOffset + 2 + 7 * 12 + 4;

        var tiff = new List<byte>();
        tiff.AddRange(littleEndian ? [0x49, 0x49] : [0x4D, 0x4D]);
        U16(tiff, littleEndian, 42);
        U32(tiff, littleEndian, (uint)ifd0Offset);

        U16(tiff, littleEndian, 3);
        Entry(tiff, littleEndian, 0x010F, 2, (uint)makeBytes.Length, (uint)makeOffset);
        Entry(tiff, littleEndian, 0x0110, 2, (uint)modelBytes.Length, (uint)modelOffset);
        Entry(tiff, littleEndian, 0x8769, 4, 1, (uint)exifIfdOffset);
        U32(tiff, littleEndian, 0);

        tiff.AddRange(makeBytes);
        tiff.AddRange(modelBytes);

        var exposureOffset = valueBase;
        var fnumberOffset = valueBase + 8;
        var focalOffset = valueBase + 16;
        var dateOffset = valueBase + 24;
        var offsetOffset = valueBase + 44;
        var lensOffset = valueBase + 51;

        U16(tiff, littleEndian, 7);
        Entry(tiff, littleEndian, 0x829A, 5, 1, (uint)exposureOffset);   // 1/250 s
        Entry(tiff, littleEndian, 0x829D, 5, 1, (uint)fnumberOffset);    // f/2.8
        Entry(tiff, littleEndian, 0x8827, 3, 1, 200);                    // ISO SHORT 内联
        Entry(tiff, littleEndian, 0x9003, 2, 20, (uint)dateOffset);      // DateTimeOriginal
        Entry(tiff, littleEndian, 0x9011, 2, 7, (uint)offsetOffset);     // +08:00
        Entry(tiff, littleEndian, 0x920A, 5, 1, (uint)focalOffset);      // 35 mm
        Entry(tiff, littleEndian, 0xA434, 2, (uint)lensBytes.Length, (uint)lensOffset);
        U32(tiff, littleEndian, 0);

        U32(tiff, littleEndian, 1); U32(tiff, littleEndian, 250);
        U32(tiff, littleEndian, 28); U32(tiff, littleEndian, 10);
        U32(tiff, littleEndian, 350); U32(tiff, littleEndian, 10);
        tiff.AddRange(Ascii("2024:05:18 14:20:00\0"));
        tiff.AddRange(Ascii("+08:00\0"));
        tiff.AddRange(lensBytes);
        tiff.Add(0);

        var jpeg = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1 };
        var segmentLength = 2 + 6 + tiff.Count;
        jpeg.Add((byte)(segmentLength >> 8));
        jpeg.Add((byte)(segmentLength & 0xFF));
        jpeg.AddRange(Ascii("Exif\0\0"));
        jpeg.AddRange(tiff);
        jpeg.AddRange([0xFF, 0xD9]);
        return jpeg.ToArray();
    }

    private static byte[] Ascii(string text) => System.Text.Encoding.ASCII.GetBytes(text);

    private static void U16(List<byte> into, bool littleEndian, ushort value)
    {
        if (littleEndian)
        {
            into.AddRange([(byte)value, (byte)(value >> 8)]);
        }
        else
        {
            into.AddRange([(byte)(value >> 8), (byte)value]);
        }
    }

    private static void U32(List<byte> into, bool littleEndian, uint value)
    {
        if (littleEndian)
        {
            into.AddRange([(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)]);
        }
        else
        {
            into.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
        }
    }

    private static void Entry(List<byte> into, bool littleEndian, ushort tag, ushort type, uint count, uint value)
    {
        U16(into, littleEndian, tag);
        U16(into, littleEndian, type);
        U32(into, littleEndian, count);
        if (type == 3)
        {
            // SHORT 内联:值落 entry[8..] 前 2 字节,端序跟 TIFF 头。
            U16(into, littleEndian, (ushort)value);
            U16(into, littleEndian, 0);
        }
        else
        {
            U32(into, littleEndian, value);
        }
    }
}
