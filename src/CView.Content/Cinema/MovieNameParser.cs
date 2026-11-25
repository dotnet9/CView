using System.Text.RegularExpressions;

namespace CView.Content.Cinema;

/// <summary>从文件名解析出的影片信息。</summary>
public sealed record ParsedMovie(string Title, int? Year);

/// <summary>
/// 影片文件名解析:剥扩展名与发布标签(1080p/BluRay/x264…),优先取括号/开头的年份。
/// 「肖申克的救赎.1994.BluRay.1080p.mkv」→ (肖申克的救赎, 1994)。
/// </summary>
public static partial class MovieNameParser
{
    [GeneratedRegex(@"\b(19\d{2}|20\d{2})\b")]
    private static partial Regex YearPattern();

    [GeneratedRegex(
        @"\b(1080p|720p|2160p|4k|uhd|bluray|blu-ray|bdrip|web-?dl|webrip|hdtv|dvdrip|hdrip|" +
        @"x264|x265|h\.?264|h\.?265|hevc|avc|aac|flac|dts(?:-hd)?|truehd|atmos|ac3|" +
        @"chs|cht|gb|big5|mp3|10bit|hdr|dv|remux|extended|unrated|remastered|repack|proper)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseTagPattern();

    public static ParsedMovie Parse(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName).Replace('.', ' ').Replace('_', ' ');

        int? year = null;
        var yearMatch = YearPattern().Match(stem);
        if (yearMatch.Success)
        {
            year = int.Parse(yearMatch.Groups[1].Value);
            stem = stem[..yearMatch.Index];
        }

        // 逐段过滤发布标签,保留空格分隔的可读词。
        var title = ReleaseTagPattern().Replace(stem, " ");
        title = Regex.Replace(title, @"\s{2,}", " ").Trim(' ', '-', '(', ')', '[', ']', '.', '~');
        if (title.Length == 0)
        {
            title = Path.GetFileNameWithoutExtension(fileName);
        }

        return new ParsedMovie(title, year);
    }
}
