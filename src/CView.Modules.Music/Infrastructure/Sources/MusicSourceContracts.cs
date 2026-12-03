using CView.Modules.Music.Localization;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Infrastructure.Sources;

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
/// 一条音乐源的配置(库表 sources 逐字段展开);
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
    string Origin = "cmusic")
{
    /// <summary>按 kind 收窄成进库参数包(源 kind 的 URL 已含自身检索参数时其余字段留默认)。</summary>
    public MusicSourceParams ToParams() => new()
    {
        Tag = Tag,
        Language = Language,
        Limit = Limit,
        SourceId = SourceId,
        Br = Br,
        Quality = Quality,
        Origin = Origin,
    };

    /// <summary>从库表行展开配置;paramsJson 为空或解析失败走全默认(旧行/坏数据兜底)。</summary>
    public static MusicSourceConfig FromSource(CView.Infrastructure.Music.MusicSource source)
    {
        var config = new MusicSourceConfig(source.Name, source.Kind, source.Url);
        if (string.IsNullOrWhiteSpace(source.ParamsJson))
        {
            return config;
        }

        try
        {
            var parameters = System.Text.Json.JsonSerializer.Deserialize<MusicSourceParams>(
                source.ParamsJson, ParamsJsonOptions);
            if (parameters is null)
            {
                return config;
            }

            return config with
            {
                Tag = parameters.Tag,
                Language = parameters.Language,
                Limit = parameters.Limit,
                SourceId = parameters.SourceId,
                Br = parameters.Br,
                Quality = parameters.Quality,
                Origin = parameters.Origin,
            };
        }
        catch (System.Text.Json.JsonException)
        {
            return config;
        }
    }

    /// <summary>配置进库参数包序列化(AddSource 前调用;稳定选项防往返漂移)。</summary>
    public string EncodeParams() =>
        System.Text.Json.JsonSerializer.Serialize(ToParams(), ParamsJsonOptions);

    internal static readonly System.Text.Json.JsonSerializerOptions ParamsJsonOptions = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault,
    };
}

/// <summary>源参数包(sources.params_json 列的载体;与 MusicSourceConfig 的参数字段一一对应)。</summary>
public sealed record MusicSourceParams
{
    public string Tag { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public int Limit { get; set; }
    public string SourceId { get; set; } = string.Empty;
    public int Br { get; set; }
    public string Quality { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
}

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
        throw new NotSupportedException(Tr.F(Lang.Provider.ResolveNotSupportedFormat, source.Name));

    /// <summary>取一首歌的歌词文本(LRC 或纯文本;不支持返回 null,接口默认实现即 null)。</summary>
    Task<string?> FetchLyricAsync(
        MusicSourceConfig source, OnlineSong song, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    /// <summary>取一首歌的封面图 URL(不支持返回 null,接口默认实现即 null)。</summary>
    Task<string?> FetchCoverUrlAsync(
        MusicSourceConfig source, OnlineSong song, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}

/// <summary>搜索/解析抛出的用户可读错误(状态行直显)。</summary>
public sealed class MusicSourceException(string message) : Exception(message);
