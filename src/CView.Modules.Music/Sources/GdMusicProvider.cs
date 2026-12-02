using System.Net.Http;
using System.Text.Json;

namespace CView.Modules.Music.Sources;

/// <summary>在线搜歌结果里的一首歌(跨源统一形态;专辑/封面/歌词 id 由 GD 搜索响应补充)。</summary>
public sealed record OnlineSong(
    string SourceId, string SongId, string UrlId, string Name, string Artist,
    string Album = "", string PicId = "", string LyricId = "");

/// <summary>GD音乐台榜单条目(types=toplist;id 供 toplistdetail 拉歌)。</summary>
public sealed record GdToplistEntry(string Id, string Name);

/// <summary>
/// GD音乐台提供者:music-api.gdstudio.xyz/api.php,
/// types=search(歌曲检索)/types=url(播放地址解析,br=码率档)/types=toplist(榜单目录)/types=toplistdetail(榜单内歌曲)。
/// 响应字段形态对齐官方实现:id/url_id/name/lyric_id/artist[]/source。
/// 上游支持的 source 随时间变化(2026-12 实测:netease/joox/bilibili),
/// 由清单 source 字段指定,空回落 netease。
/// </summary>
public sealed class GdMusicProvider : IMusicSourceProvider
{
    public static readonly GdMusicProvider Instance = new();

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public string Kind => MusicSourceKinds.GdMusic;

    public bool SupportsSearch => true;

    public async Task<IReadOnlyList<OnlineSong>> SearchAsync(
        MusicSourceConfig source, string keyword, CancellationToken cancellationToken = default)
    {
        var url = $"{source.Url.TrimEnd('/')}?types=search&source={Uri.EscapeDataString(SourceIdOf(source))}" +
                  $"&count=20&pages=1&name={Uri.EscapeDataString(keyword)}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseSongs(body, source.SourceId);
    }

    /// <summary>榜单目录(切搜歌源时的推荐入口);上游不支持/失败由调用方降级为纯搜索。</summary>
    public async Task<IReadOnlyList<GdToplistEntry>> FetchToplistsAsync(
        MusicSourceConfig source, CancellationToken cancellationToken = default)
    {
        var url = $"{source.Url.TrimEnd('/')}?types=toplist&source={Uri.EscapeDataString(SourceIdOf(source))}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseToplists(body);
    }

    /// <summary>榜单内歌曲(types=toplistdetail&id=榜单id;字段形态与搜索结果一致)。</summary>
    public async Task<IReadOnlyList<OnlineSong>> FetchToplistSongsAsync(
        MusicSourceConfig source, string listId, CancellationToken cancellationToken = default)
    {
        var url = $"{source.Url.TrimEnd('/')}?types=toplistdetail&source={Uri.EscapeDataString(SourceIdOf(source))}" +
                  $"&id={Uri.EscapeDataString(listId)}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseToplistSongs(body, source.SourceId);
    }

    public async Task<string> ResolvePlayUrlAsync(
        MusicSourceConfig source, OnlineSong song, CancellationToken cancellationToken = default)
    {
        var sourceId = string.IsNullOrEmpty(song.SourceId) ? source.SourceId : song.SourceId;
        var url = $"{source.Url.TrimEnd('/')}?types=url&source={Uri.EscapeDataString(sourceId)}" +
                  $"&br={source.Br}&id={Uri.EscapeDataString(song.UrlId)}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseUrl(body) ?? throw new MusicSourceException("该音源没有返回可用的播放地址");
    }

    public async Task<string?> FetchLyricAsync(
        MusicSourceConfig source, OnlineSong song, CancellationToken cancellationToken = default)
    {
        var lyricId = string.IsNullOrEmpty(song.LyricId) ? song.SongId : song.LyricId;
        var url = $"{source.Url.TrimEnd('/')}?types=lyric&source={Uri.EscapeDataString(SourceIdOf(source))}" +
                  $"&id={Uri.EscapeDataString(lyricId)}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseLyric(body);
    }

    public async Task<string?> FetchCoverUrlAsync(
        MusicSourceConfig source, OnlineSong song, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(song.PicId))
        {
            return null;
        }

        var url = $"{source.Url.TrimEnd('/')}?types=pic&source={Uri.EscapeDataString(SourceIdOf(source))}" +
                  $"&size=300&id={Uri.EscapeDataString(song.PicId)}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseUrl(body);
    }

    /// <summary>解析搜索结果 JSON 数组(纯逻辑可测):id/url_id/name/artist[]/source。</summary>
    public static IReadOnlyList<OnlineSong> ParseSongs(string body, string fallbackSource)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var result = new List<OnlineSong>();
            foreach (var row in document.RootElement.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var songId = Str(row, "id");
                var urlId = Str(row, "url_id");
                var name = Str(row, "name");
                if (songId is null && urlId is null)
                {
                    continue;
                }

                var artist = row.TryGetProperty("artist", out var artistElement)
                    ? artistElement.ValueKind switch
                    {
                        JsonValueKind.Array => string.Join(" / ", artistElement.EnumerateArray()
                            .Select(a => a.ValueKind == JsonValueKind.String ? a.GetString() : null)
                            .Where(s => !string.IsNullOrEmpty(s))),
                        JsonValueKind.String => artistElement.GetString() ?? string.Empty,
                        _ => string.Empty,
                    }
                    : string.Empty;
                result.Add(new OnlineSong(
                    Str(row, "source") ?? fallbackSource,
                    songId ?? urlId ?? string.Empty,
                    urlId ?? songId ?? string.Empty,
                    name ?? string.Empty,
                    artist,
                    Str(row, "album") ?? string.Empty,
                    Str(row, "pic_id") ?? string.Empty,
                    Str(row, "lyric_id") ?? string.Empty));
            }

            return result;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>解析播放地址响应({url: …});空/失败返回 null(封面接口同形态复用)。</summary>
    public static string? ParseUrl(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("url", out var urlElement)
                && urlElement.ValueKind == JsonValueKind.String
                ? urlElement.GetString()?.Trim()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 解析榜单目录(纯逻辑可测):宽容取 [{id,name} …] 或 {list:[…]}(服务端形态未定稿,两种都收)。
    /// </summary>
    public static IReadOnlyList<GdToplistEntry> ParseToplists(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var list = document.RootElement;
            if (list.ValueKind == JsonValueKind.Object)
            {
                list = list.TryGetProperty("list", out var nested) ? nested
                    : list.TryGetProperty("data", out var data) ? data
                    : list;
            }

            if (list.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var result = new List<GdToplistEntry>();
            foreach (var row in list.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var id = Str(row, "id") ?? Str(row, "listId");
                var name = Str(row, "name") ?? Str(row, "title");
                if (id is null || name is null)
                {
                    continue;
                }

                result.Add(new GdToplistEntry(id, name));
            }

            return result;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>解析榜单歌曲:歌曲数组(裸数组或 {songs/list/data:[…]})走搜索同款字段解析。</summary>
    public static IReadOnlyList<OnlineSong> ParseToplistSongs(string body, string fallbackSource)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var list = document.RootElement;
            if (list.ValueKind == JsonValueKind.Object)
            {
                list = list.TryGetProperty("songs", out var songs) ? songs
                    : list.TryGetProperty("list", out var nested) ? nested
                    : list.TryGetProperty("data", out var data) ? data
                    : list;
            }

            if (list.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return ParseSongs(list.GetRawText(), fallbackSource);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>解析歌词响应({lyric: LRC 文本});空/失败返回 null。</summary>
    public static string? ParseLyric(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("lyric", out var lyricElement)
                && lyricElement.ValueKind == JsonValueKind.String
                && lyricElement.GetString() is { Length: > 0 } lyric
                ? lyric
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string SourceIdOf(MusicSourceConfig source) =>
        string.IsNullOrWhiteSpace(source.SourceId) ? "netease" : source.SourceId;

    private static string? Str(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() is { Length: > 0 } text ? text : null
            : null;
}

/// <summary>
/// Music-Api 兼容提供者(自建实例:Docker/Node 部署的聚合代理):
/// /v1/search?q=&source=&size=&origin= 与 /v1/song/url?source=&id=&quality=&origin=。
/// </summary>
public sealed class MusicApiProvider : IMusicSourceProvider
{
    public static readonly MusicApiProvider Instance = new();

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public string Kind => MusicSourceKinds.MusicApi;

    public bool SupportsSearch => true;

    public async Task<IReadOnlyList<OnlineSong>> SearchAsync(
        MusicSourceConfig source, string keyword, CancellationToken cancellationToken = default)
    {
        var url = $"{source.Url.TrimEnd('/')}/v1/search?q={Uri.EscapeDataString(keyword)}" +
                  $"&source=all&size=20&origin={Uri.EscapeDataString(string.IsNullOrWhiteSpace(source.Origin) ? "cmusic" : source.Origin)}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseSearch(body);
    }

    public async Task<string> ResolvePlayUrlAsync(
        MusicSourceConfig source, OnlineSong song, CancellationToken cancellationToken = default)
    {
        var url = $"{source.Url.TrimEnd('/')}/v1/song/url?source={Uri.EscapeDataString(song.SourceId)}" +
                  $"&id={Uri.EscapeDataString(song.SongId)}&quality={source.Quality}" +
                  $"&origin={Uri.EscapeDataString(string.IsNullOrWhiteSpace(source.Origin) ? "cmusic" : source.Origin)}";
        var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("data", out var data)
                && data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("url", out var urlElement)
                && urlElement.ValueKind == JsonValueKind.String
                && urlElement.GetString() is { Length: > 0 } resolved)
            {
                return resolved;
            }
        }
        catch (JsonException)
        {
            // 代理返回了非 JSON(如错误页/空体):统一转用户可读错误,避免炸调用方。
            throw new MusicSourceException("音源响应不是有效 JSON");
        }

        throw new MusicSourceException("该音源没有返回可用的播放地址");
    }

    /// <summary>解析 /v1/search 响应(宽松取字段:兼容自建代理的键名差异)。</summary>
    public static IReadOnlyList<OnlineSong> ParseSearch(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var list = document.RootElement;
            if (list.TryGetProperty("data", out var data))
            {
                list = data.ValueKind == JsonValueKind.Object
                    ? (data.TryGetProperty("songs", out var songs) ? songs
                        : data.TryGetProperty("list", out var nested) ? nested : data)
                    : data;
            }

            if (list.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var result = new List<OnlineSong>();
            foreach (var row in list.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var songId = GdStr(row, "id") ?? GdStr(row, "songId");
                var name = GdStr(row, "name") ?? GdStr(row, "title") ?? GdStr(row, "song");
                if (songId is null || name is null)
                {
                    continue;
                }

                var artist = GdStr(row, "artist") ?? GdStr(row, "artists") ?? GdStr(row, "singer") ?? string.Empty;
                result.Add(new OnlineSong(
                    GdStr(row, "source") ?? GdStr(row, "platform") ?? string.Empty,
                    songId, songId, name, artist));
            }

            return result;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? GdStr(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() is { Length: > 0 } text ? text : null
            : value.ValueKind == JsonValueKind.Number ? value.GetRawText() : null;
}
