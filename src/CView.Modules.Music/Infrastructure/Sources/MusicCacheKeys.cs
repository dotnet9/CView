
namespace CView.Modules.Music.Infrastructure.Sources;

/// <summary>
/// 进程内缓存键形(Infrastructure.MemoryStore 的值类型由各调用处约定):
/// 在线搜索结果 / 封面直链 / 封面字节 / 歌词文本。键形集中一处,防各处手拼漂移。
/// </summary>
internal static class MusicCacheKeys
{
    public static string Search(string kind, string url, string keyword) =>
        $"music:search:{kind}|{url}|{keyword.Trim().ToLowerInvariant()}";

    public static string CoverUrl(string sourceId, string songId, string picId) =>
        $"music:cover-url:{sourceId}|{songId}|{picId}";

    public static string CoverBytes(string url) => $"music:cover:{url}";

    public static string Lyric(string sourceId, string songId, string lyricId) =>
        $"music:lyric:{sourceId}|{songId}|{lyricId}";
}
