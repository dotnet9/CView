namespace CView.Modules.Music.Sources;

/// <summary>音乐源类型(kind,与配置文件/库列一致)。</summary>
public static class MusicSourceKinds
{
    public const string M3u = "m3u";
    public const string RadioBrowser = "radio-browser";
    public const string GdMusic = "gdmusic";
    public const string MusicApi = "musicapi";

    /// <summary>支持在线搜歌的源(歌曲级检索+播放地址解析)。</summary>
    public static readonly string[] SearchKinds = [GdMusic, MusicApi];

    public static bool IsSearchKind(string? kind) =>
        kind is not null && SearchKinds.Contains(kind.ToLowerInvariant());
}

/// <summary>
/// 一条音乐源的配置(来自 music-sources.json,逐字段展开);
/// 参数字段按 kind 取用:radio-browser 用 Tag/Language/Limit,gdmusic 用 SourceId/Br,musicapi 用 Quality/Origin。
/// </summary>
public sealed record MusicSourceConfig(
    string Name,
    string Kind,
    string Url,
    string Tag = "",
    string Language = "",
    int Limit = 200,
    string SourceId = "",
    int Br = 320,
    string Quality = "standard",
    string Origin = "cmusic");

/// <summary>电台/站点清单条目(station-list 源的拉取产出)。</summary>
public sealed record MusicStationEntry(string Name, string Url, string Group);

/// <summary>
/// 音乐源提供者契约:每类源一个实现。电台清单源实现 <see cref="PullStationsAsync" />,
/// 搜歌源实现 <see cref="SearchAsync" /> 与 <see cref="ResolvePlayUrlAsync" />;
/// 不支持的能力走接口默认实现,调用方按 Supports* 分发。
/// </summary>
public interface IMusicSourceProvider
{
    string Kind { get; }

    /// <summary>能否拉取电台/站点清单。</summary>
    bool SupportsStationPull => false;

    /// <summary>能否在线搜歌(歌曲级检索 + 播放地址解析)。</summary>
    bool SupportsSearch => false;

    /// <summary>拉取电台/站点清单。</summary>
    Task<IReadOnlyList<MusicStationEntry>> PullStationsAsync(
        MusicSourceConfig source, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MusicStationEntry>>([]);

    /// <summary>按关键词搜歌。</summary>
    Task<IReadOnlyList<OnlineSong>> SearchAsync(
        MusicSourceConfig source, string keyword, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OnlineSong>>([]);

    /// <summary>解析一首歌的播放地址。</summary>
    Task<string> ResolvePlayUrlAsync(
        MusicSourceConfig source, OnlineSong song, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException($"源 {source.Name} 不支持按歌曲解析播放地址");
}

/// <summary>搜索/解析抛出的用户可读错误(状态行直显)。</summary>
public sealed class MusicSourceException(string message) : Exception(message);
