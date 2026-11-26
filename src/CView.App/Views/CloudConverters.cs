using System.Globalization;
using Avalonia.Data.Converters;
using CView.Content.Cloud;

namespace CView.App.Views;

/// <summary>目录项图标:文件夹 / 视频 / 其他文件。</summary>
public sealed class EntryIconConverter : IValueConverter
{
    public static readonly EntryIconConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "📁" : "🎬";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>修改时间(Unix 毫秒 → 本地短日期)。</summary>
public sealed class EntryTimeConverter : IValueConverter
{
    public static readonly EntryTimeConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is long ms && ms > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>字节数 → 可读大小;0 显示「—」。</summary>
public sealed class EntrySizeConverter : IValueConverter
{
    public static readonly EntrySizeConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not long size || size <= 0)
        {
            return "—";
        }

        return size switch
        {
            < 1024 => $"{size} B",
            < 1024 * 1024 => $"{size / 1024.0:0.#} KB",
            < 1024L * 1024 * 1024 => $"{size / 1024.0 / 1024:0.#} MB",
            _ => $"{size / 1024.0 / 1024 / 1024:0.##} GB",
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>给图标转换器兜底:目录项是否视频文件。</summary>
public static class CloudEntryExtensions
{
    public static bool IsVideo(this WebDavEntry entry) =>
        Path.GetExtension(entry.DisplayName) is ".mp4" or ".mkv" or ".avi" or ".mov"
            or ".m4v" or ".webm" or ".wmv" or ".ts";
}
