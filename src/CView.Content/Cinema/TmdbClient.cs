using System.Text.Json;

namespace CView.Content.Cinema;

/// <summary>搜索结果条目。</summary>
public sealed record TmdbSearchItem(
    int Id,
    string Title,
    string? OriginalTitle,
    string? Overview,
    string? PosterUrl,
    string? ReleaseDate,
    double Rating);

/// <summary>影片详情:含类型、导演与预告片。</summary>
public sealed record TmdbMovieDetail(
    int Id,
    string Title,
    string? OriginalTitle,
    string? Overview,
    string? PosterUrl,
    string? BackdropUrl,
    string? ReleaseDate,
    double Rating,
    IReadOnlyList<string> Genres,
    int RuntimeMinutes,
    IReadOnlyList<string> Directors,
    string? TrailerUrl);

/// <summary>
/// TMDB 刮削客户端:中文优先,图片走 image.tmdb.org。
/// 解析逻辑独立成静态方法,采样 JSON 即可全量测试;网络层仅在设置好 Key 后可用。
/// </summary>
public sealed class TmdbClient(string apiKey, string language = "zh-CN", HttpClient? httpClient = null)
{
    private const string Base = "https://api.themoviedb.org/3";

    private readonly HttpClient _http = httpClient ?? new HttpClient();
    private readonly string _apiKey = apiKey;

    public async Task<IReadOnlyList<TmdbSearchItem>> SearchMovieAsync(
        string query, int? year = null, CancellationToken cancellationToken = default)
    {
        var url = $"{Base}/search/movie?api_key={_apiKey}&language={language}&query={Uri.EscapeDataString(query)}";
        if (year is > 0)
        {
            url += $"&year={year}";
        }

        var json = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseSearch(json);
    }

    public async Task<TmdbMovieDetail?> GetMovieAsync(
        int id, CancellationToken cancellationToken = default)
    {
        var url = $"{Base}/movie/{id}?api_key={_apiKey}&language={language}&append_to_response=credits,videos";
        var json = await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return ParseDetail(json);
    }

    /// <summary>海报/背景图完整地址。</summary>
    public static string ImageUrl(string? path, string size = "w500") =>
        string.IsNullOrEmpty(path) ? string.Empty : $"https://image.tmdb.org/t/p/{size}{path}";

    /// <summary>解析搜索响应;公开以便采样测试。</summary>
    public static IReadOnlyList<TmdbSearchItem> ParseSearch(string json)
    {
        using var document = JsonDocument.Parse(json);
        var items = new List<TmdbSearchItem>();
        foreach (var item in document.RootElement.GetProperty("results").EnumerateArray())
        {
            items.Add(new TmdbSearchItem(
                item.GetProperty("id").GetInt32(),
                item.TryGetProperty("title", out var title) ? title.GetString() ?? string.Empty : string.Empty,
                Str(item, "original_title"),
                Str(item, "overview"),
                ImageUrl(Str(item, "poster_path"), "w342"),
                Str(item, "release_date") is { Length: > 0 } date ? date : null,
                item.TryGetProperty("vote_average", out var rating) ? rating.GetDouble() : 0));
        }

        return items;
    }

    /// <summary>解析详情响应(credits + videos);公开以便采样测试。</summary>
    public static TmdbMovieDetail ParseDetail(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var genres = new List<string>();
        if (root.TryGetProperty("genres", out var genreArray))
        {
            foreach (var g in genreArray.EnumerateArray())
            {
                if (g.TryGetProperty("name", out var name))
                {
                    genres.Add(name.GetString() ?? string.Empty);
                }
            }
        }

        var directors = new List<string>();
        if (root.TryGetProperty("credits", out var credits)
            && credits.TryGetProperty("crew", out var crew))
        {
            foreach (var member in crew.EnumerateArray())
            {
                if (member.TryGetProperty("job", out var job) && job.ValueKind == JsonValueKind.String
                    && job.GetString() == "Director"
                    && member.TryGetProperty("name", out var directorName))
                {
                    directors.Add(directorName.GetString() ?? string.Empty);
                }
            }
        }

        string? trailer = null;
        if (root.TryGetProperty("videos", out var videos)
            && videos.TryGetProperty("results", out var videoList))
        {
            foreach (var video in videoList.EnumerateArray())
            {
                var site = video.TryGetProperty("site", out var siteEl) ? siteEl.GetString() : null;
                var type = video.TryGetProperty("type", out var typeEl) ? typeEl.GetString() : null;
                if (site == "YouTube" && (type == "Trailer" || trailer is null))
                {
                    if (video.TryGetProperty("key", out var key))
                    {
                        trailer = $"https://youtu.be/{key.GetString()}";
                        if (type == "Trailer")
                        {
                            break;
                        }
                    }
                }
            }
        }

        return new TmdbMovieDetail(
            root.GetProperty("id").GetInt32(),
            root.TryGetProperty("title", out var t) ? t.GetString() ?? string.Empty : string.Empty,
            Str(root, "original_title"),
            Str(root, "overview"),
            ImageUrl(Str(root, "poster_path")),
            ImageUrl(Str(root, "backdrop_path"), "w1280"),
            Str(root, "release_date") is { Length: > 0 } date ? date : null,
            root.TryGetProperty("vote_average", out var vote) ? vote.GetDouble() : 0,
            genres,
            root.TryGetProperty("runtime", out var runtime) ? runtime.GetInt32() : 0,
            directors,
            trailer);
    }

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
