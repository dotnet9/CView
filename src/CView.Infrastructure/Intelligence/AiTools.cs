using System.Text.Json;
using CView.Content.Ai;
using CView.Infrastructure.Cinema;
using CView.Infrastructure.Data;
using CView.Infrastructure.TV;

namespace CView.Infrastructure.Intelligence;

/// <summary>一个 AI 工具:定义 + 是否需要审批。</summary>
public sealed record AiToolSpec(AiToolDef Def, bool NeedsApproval);

/// <summary>
/// CView 的 AI 工具集:照片检索/统计/相簿只读直通,
/// 收藏/关键词/删除/播放/加相簿属写操作,审批模式下先问用户再执行。
/// 派发结果一律是 JSON 字符串,回喂给模型形成执行轨迹。
/// </summary>
public sealed class AiTools(MetadataStore store, string photoRoot,
    CinemaDatabase? cinema, TVDatabase? tv, Action<string, string> playFile)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        // 本地工具链,中文保持可读(模型与执行轨迹都是自家数据,无转义注入面)。
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>全部工具定义(模型看到的 schema)。</summary>
    public IReadOnlyList<AiToolSpec> Specs { get; } =
    [
        New("search_photos", "按关键词/月份/类型搜索图库照片,返回文件名与路径列表",
            Json([("keyword", "string", "文件名或关键词,可空"), ("month", "string", "yyyy-MM,可空"),
                ("kind", "string", "Image 或 Video,可空")], [])),
        New("get_stats", "图库统计:照片/视频/回收站/相簿/影片/频道数量", Json([], [])),
        New("list_albums", "列出全部相簿与张数", Json([], [])),
        New("search_movies", "按标题搜索影院影片(含网盘),返回标题/年份/评分/路径键",
            Json([("query", "string", "标题关键词")], ["query"])),
        New("search_channels", "按台名或分组搜索电视频道",
            Json([("query", "string", "台名或分组关键词")], ["query"])),
        New("favorite_photos", "批量收藏或取消收藏照片",
            Json([("ids", "array of string", "资产 ID 列表"), ("favorite", "boolean", "true 收藏 false 取消")],
                ["ids", "favorite"]), needsApproval: true),
        New("tag_photos", "给照片批量加关键词",
            Json([("ids", "array of string", "资产 ID 列表"), ("keyword", "string", "要加的关键词")],
                ["ids", "keyword"]), needsApproval: true),
        New("delete_photos", "把照片移入回收站(软删除,可恢复)",
            Json([("ids", "array of string", "资产 ID 列表")], ["ids"]), needsApproval: true),
        New("play_media", "播放影片或照片(按关键词匹配后起播)",
            Json([("query", "string", "标题或文件名关键词")], ["query"]), needsApproval: true),
        New("add_to_album", "把照片加入相簿,相簿不存在时先创建",
            Json([("album", "string", "相簿名"), ("ids", "array of string", "资产 ID 列表")],
                ["album", "ids"]), needsApproval: true),
    ];

    /// <summary>派发一次工具调用;未知工具或参数坏掉返回错误 JSON(模型可自纠)。</summary>
    public string Dispatch(string name, string argumentsJson)
    {
        JsonElement args;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            args = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Err($"参数不是合法 JSON:{Truncate(argumentsJson, 120)}");
        }

        try
        {
            return name switch
            {
                "search_photos" => SearchPhotos(args),
                "get_stats" => GetStats(),
                "list_albums" => ListAlbums(),
                "search_movies" => SearchMovies(args),
                "search_channels" => SearchChannels(args),
                "favorite_photos" => FavoritePhotos(args),
                "tag_photos" => TagPhotos(args),
                "delete_photos" => DeletePhotos(args),
                "play_media" => PlayMedia(args),
                "add_to_album" => AddToAlbum(args),
                _ => Err($"未知工具:{name}"),
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            return Err($"工具执行失败:{ex.Message}");
        }
    }

    private string SearchPhotos(JsonElement args)
    {
        var keyword = Str(args, "keyword");
        var month = Str(args, "month");
        var kind = Str(args, "kind");
        var query = new AssetQuery(0, 10,
            Kind: kind == "Video" ? CView.Core.Media.AssetKind.Video
                : kind == "Image" ? CView.Core.Media.AssetKind.Image
                : null,
            Favorite: null,
            Keyword: keyword,
            Month: month);
        var page = store.QueryPage(query);
        var total = store.CountVisibleAssets(query.Kind, null, keyword);
        return Ok(new
        {
            total,
            returned = page.Count,
            photos = page.Select(a => new
            {
                id = a.Id,
                filename = a.FileName,
                captured = DateTimeOffset.FromUnixTimeSeconds(a.CapturedAt).ToString("yyyy-MM-dd"),
                favorite = a.Favorite,
            }),
            hint = "路径 = 图库根目录 + id",
        });
    }

    private string GetStats()
    {
        var all = store.GetVisibleAssets();
        return Ok(new
        {
            photos = all.Count(a => a.Kind == CView.Core.Media.AssetKind.Image),
            videos = all.Count(a => a.Kind == CView.Core.Media.AssetKind.Video),
            favorites = all.Count(a => a.Favorite),
            albums = store.GetAlbums().Count,
            deleted = store.CountDeleted(),
            movies = cinema?.GetAll().Count ?? 0,
            channels = tv is not null && tv.GetPlaylists() is { Count: > 0 } playlists
                ? playlists.Sum(p => p.ChannelCount)
                : 0,
            photoRoot,
        });
    }

    private string ListAlbums() => Ok(new
    {
        albums = store.GetAlbums().Select(a => new { name = a.Name, count = a.Count }),
    });

    private string SearchMovies(JsonElement args)
    {
        var query = Str(args, "query");
        if (cinema is null)
        {
            return Err("影院库未就绪。");
        }

        var all = cinema.GetAll();
        var results = all
            .Where(m => m.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (m.SeriesTitle ?? "").Contains(query, StringComparison.OrdinalIgnoreCase))
            .GroupBy(m => m.IsSeries ? m.SeriesTitle ?? m.Title : m.Title)
            .Select(g => g.First())
            .Take(10)
            .ToList();
        return Ok(new
        {
            total = results.Count,
            movies = results.Select(m => new
            {
                title = m.IsSeries ? m.SeriesTitle ?? m.Title : m.Title,
                year = m.Year,
                rating = m.Rating,
                series = m.IsSeries,
                episodes = all.Count(x =>
                    (x.SeriesTitle ?? x.Title) == (m.IsSeries ? m.SeriesTitle ?? m.Title : m.Title)),
                file = m.FilePath,
                cloud = m.IsCloud,
            }),
            hint = "file 是播放键:本地为路径,网盘为云端键,play_media 直接用",
        });
    }

    private string SearchChannels(JsonElement args)
    {
        var query = Str(args, "query");
        if (tv is null || tv.GetPlaylists() is not { Count: > 0 } playlists)
        {
            return Err("电视库没有播放列表。");
        }

        var channels = playlists
            .SelectMany(p => tv.GetChannels(p.Id))
            .Where(c => c.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (c.GroupTitle ?? "").Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(10)
            .ToList();
        return Ok(new
        {
            total = channels.Count,
            channels = channels.Select(c => new { name = c.Name, group = c.GroupTitle, url = c.Url }),
        });
    }

    private string FavoritePhotos(JsonElement args)
    {
        var ids = Ids(args);
        var favorite = Bool(args, "favorite");
        foreach (var id in ids)
        {
            store.SetFavorite(id, favorite);
        }

        return Ok(new { done = ids.Count, favorite });
    }

    private string TagPhotos(JsonElement args)
    {
        var ids = Ids(args);
        var keyword = Str(args, "keyword");
        if (keyword.Length == 0)
        {
            return Err("keyword 不能为空。");
        }

        foreach (var id in ids)
        {
            var keywords = store.GetKeywords(id).ToList();
            if (!keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase))
            {
                keywords.Add(keyword);
            }

            store.SetKeywords(id, keywords);
        }

        return Ok(new { done = ids.Count, keyword });
    }

    private string DeletePhotos(JsonElement args)
    {
        var ids = Ids(args);
        store.MarkDeleted(ids);
        return Ok(new { deleted = ids.Count, hint = "已进回收站,可恢复" });
    }

    private string PlayMedia(JsonElement args)
    {
        var query = Str(args, "query");
        if (query.Length == 0)
        {
            return Err("query 不能为空。");
        }

        // 先影片后照片;命中即起播(外壳统一管线,网盘键也走这里)。
        if (cinema is not null)
        {
            var movie = cinema.GetAll().FirstOrDefault(m =>
                m.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (m.SeriesTitle ?? "").Contains(query, StringComparison.OrdinalIgnoreCase));
            if (movie is not null)
            {
                var title = movie.IsSeries ? movie.SeriesTitle ?? movie.Title : movie.Title;
                playFile(title, movie.FilePath);
                return Ok(new { played = title, file = movie.FilePath });
            }
        }

        // 只匹配视频资产(图片不进播放器)。
        var photo = store.QueryPage(new AssetQuery(0, 1,
            Kind: CView.Core.Media.AssetKind.Video,
            Keyword: query)).FirstOrDefault();
        if (photo is not null)
        {
            playFile(photo.FileName, Path.Combine(photoRoot, photo.Id));
            return Ok(new { played = photo.FileName, file = photo.Id });
        }

        return Err($"没找到匹配「{query}」的影片或照片。");
    }

    private string AddToAlbum(JsonElement args)
    {
        var name = Str(args, "album");
        var ids = Ids(args);
        if (name.Length == 0)
        {
            return Err("album 不能为空。");
        }

        var albumId = store.GetAlbums().FirstOrDefault(a =>
            a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Id;
        if (albumId is not { Length: > 0 })
        {
            albumId = store.CreateAlbum(name);
        }

        store.AddToAlbum(albumId, ids);
        return Ok(new { album = name, added = ids.Count });
    }

    // —— 参数读取小工具 ——

    private static string Str(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static bool Bool(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static List<string> Ids(JsonElement args)
    {
        if (!args.TryGetProperty("ids", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString() ?? string.Empty)
            .Where(s => s.Length > 0)
            .ToList();
    }

    private static string Ok(object payload) =>
        JsonSerializer.Serialize(new { ok = true, payload }, Options);

    private static string Err(string message) =>
        JsonSerializer.Serialize(new { ok = false, error = message }, Options);

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";

    private static AiToolSpec New(string name, string description,
        string parameters, string[]? required = null, bool needsApproval = false) =>
        new(new AiToolDef(name, description, parameters), needsApproval);

    private static string Json((string Name, string Type, string Description)[] properties, string[]? required = null)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "object");
            writer.WriteStartObject("properties");
            foreach (var (name, type, description) in properties)
            {
                writer.WriteStartObject(name);
                writer.WriteString("type", type);
                writer.WriteString("description", description);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            if (required is { Length: > 0 })
            {
                writer.WriteStartArray("required");
                foreach (var name in required)
                {
                    writer.WriteStringValue(name);
                }

                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
