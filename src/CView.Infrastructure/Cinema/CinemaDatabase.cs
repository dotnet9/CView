using System.Text.Json;
using CView.Content.Cinema;
using Microsoft.Data.Sqlite;

namespace CView.Infrastructure.Cinema;

/// <summary>影院里的一部影片(剧集时一行=一集):来自本地视频文件,刮削信息可后补。</summary>
public sealed record CinemaMovie(
    string FilePath,
    string Title,
    int? Year,
    long FileSize,
    int? TmdbId,
    string? PosterPath,
    string? Overview,
    double? Rating,
    int? RuntimeMinutes,
    string Kind = "movie",
    string? SeriesTitle = null,
    int? Season = null,
    int? Episode = null,
    string? BackdropPath = null,
    string? Genres = null,
    string? CastJson = null,
    long AddedAt = 0,
    bool Favorite = false)
{
    public bool IsSeries => Kind == "series";

    /// <summary>演员表(JSON 数组 [{n,c}]),刮削后才有。</summary>
    public IReadOnlyList<TmdbCastMember> Cast =>
        string.IsNullOrEmpty(CastJson)
            ? []
            : JsonSerializer.Deserialize<List<TmdbCastMember>>(CastJson) ?? [];
}

/// <summary>
/// 影院库(每图库一套 Cinema.db):本地影片扫描入库,TMDB 补全后缓存海报与简介;
/// 剧集按 series_title 归组,剧集级海报简介冗余在每个分集行上,避免联表。
/// </summary>
public sealed class CinemaDatabase
{
    private static readonly JsonSerializerOptions CastOptions = new();

    private readonly string _dbPath;

    public CinemaDatabase(string dbPath)
    {
        _dbPath = dbPath;
        var dir = Path.GetDirectoryName(_dbPath);
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
        }

        Initialize();
    }

    /// <summary>扫描影片文件夹:递归视频文件、按文件名解析标题年份与剧集季集、新片插入旧片保留刮削状态。</summary>
    public int ImportFolder(string rootFolder, CancellationToken cancellationToken = default)
    {
        var inserted = 0;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        foreach (var file in Directory.EnumerateFiles(rootFolder, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsVideoFile(file))
            {
                continue;
            }

            var parsed = MovieNameParser.Parse(Path.GetFileName(file));
            var size = new FileInfo(file).Length;
            var existing = Count(connection, transaction,
                "SELECT COUNT(*) FROM movies WHERE file_path = $p", ("$p", file));
            if (existing > 0)
            {
                continue;
            }

            Insert(connection, transaction,
                """
                INSERT INTO movies (file_path, title, year, file_size, kind, series_title, season, episode, added_at)
                VALUES ($p, $t, $y, $s, $k, $st, $se, $ep, $at)
                """,
                ("$p", file), ("$t", parsed.Title), ("$y", parsed.Year?.ToString()), ("$s", size.ToString()),
                ("$k", parsed.IsSeries ? "series" : "movie"), ("$st", parsed.IsSeries ? parsed.Title : null),
                ("$se", parsed.Season?.ToString()), ("$ep", parsed.Episode?.ToString()), ("$at", now.ToString()));
            inserted++;
        }

        transaction.Commit();
        return inserted;
    }

    /// <summary>待刮削影片(没有 TMDB ID 的),供刮削循环取用;剧集按系列去重取首集。</summary>
    public IReadOnlyList<CinemaMovie> GetUnmatched(int limit = 50)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT file_path, title, year, file_size, tmdb_id, poster_path, overview, rating, runtime,
                   kind, series_title, season, episode, backdrop_path, genres, cast_json, added_at, favorite
            FROM movies
            WHERE tmdb_id IS NULL
            ORDER BY CASE WHEN series_title IS NOT NULL THEN 1 ELSE 0 END, title, season, episode
            LIMIT $n
            """;
        command.Parameters.AddWithValue("$n", limit);
        using var reader = command.ExecuteReader();
        var list = new List<CinemaMovie>();
        var seenSeries = new HashSet<string>();
        while (reader.Read())
        {
            var movie = ReadMovie(reader);
            if (movie.IsSeries)
            {
                var key = movie.SeriesTitle ?? movie.Title;
                if (!seenSeries.Add(key))
                {
                    continue;
                }
            }

            list.Add(movie);
        }

        return list;
    }

    public IReadOnlyList<CinemaMovie> GetAll()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT file_path, title, year, file_size, tmdb_id, poster_path, overview, rating, runtime,
                   kind, series_title, season, episode, backdrop_path, genres, cast_json, added_at, favorite
            FROM movies
            ORDER BY COALESCE(series_title, title), season, episode, title
            """;
        using var reader = command.ExecuteReader();
        var list = new List<CinemaMovie>();
        while (reader.Read())
        {
            list.Add(ReadMovie(reader));
        }

        return list;
    }

    /// <summary>把 TMDB 电影匹配结果写回影片(背景图/类型/演员一并入库)。</summary>
    public void SaveMatch(string filePath, TmdbMovieDetail detail, int tmdbId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE movies SET tmdb_id = $id, poster_path = $poster, backdrop_path = $backdrop,
                              overview = $overview, rating = $rating, runtime = $runtime, title = $title,
                              genres = $genres, cast_json = $cast
            WHERE file_path = $p
            """;
        command.Parameters.AddWithValue("$id", tmdbId);
        command.Parameters.AddWithValue("$poster", detail.PosterUrl);
        command.Parameters.AddWithValue("$backdrop", detail.BackdropUrl);
        command.Parameters.AddWithValue("$overview", (object?)detail.Overview ?? DBNull.Value);
        command.Parameters.AddWithValue("$rating", detail.Rating);
        command.Parameters.AddWithValue("$runtime", detail.RuntimeMinutes);
        command.Parameters.AddWithValue("$title", detail.Title);
        command.Parameters.AddWithValue("$genres", string.Join("/", detail.Genres));
        command.Parameters.AddWithValue("$cast", JsonSerializer.Serialize(detail.Cast, CastOptions));
        command.Parameters.AddWithValue("$p", filePath);
        command.ExecuteNonQuery();
    }

    /// <summary>把 TMDB 剧集匹配写回整个系列的所有分集(系列级字段冗余在每行)。</summary>
    public int SaveTvMatch(string seriesTitle, TmdbTvDetail detail, int tmdbId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE movies SET tmdb_id = $id, poster_path = $poster, backdrop_path = $backdrop,
                              overview = $overview, rating = $rating, title = $title,
                              genres = $genres, cast_json = $cast
            WHERE series_title = $st
            """;
        command.Parameters.AddWithValue("$id", tmdbId);
        command.Parameters.AddWithValue("$poster", detail.PosterUrl);
        command.Parameters.AddWithValue("$backdrop", detail.BackdropUrl);
        command.Parameters.AddWithValue("$overview", (object?)detail.Overview ?? DBNull.Value);
        command.Parameters.AddWithValue("$rating", detail.Rating);
        command.Parameters.AddWithValue("$title", detail.Title);
        command.Parameters.AddWithValue("$genres", string.Join("/", detail.Genres));
        command.Parameters.AddWithValue("$cast", JsonSerializer.Serialize(detail.Cast, CastOptions));
        command.Parameters.AddWithValue("$st", seriesTitle);
        return command.ExecuteNonQuery();
    }

    /// <summary>收藏开关。</summary>
    public void SetFavorite(string filePath, bool favorite)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE movies SET favorite = $f WHERE file_path = $p";
        command.Parameters.AddWithValue("$f", favorite ? "1" : "0");
        command.Parameters.AddWithValue("$p", filePath);
        command.ExecuteNonQuery();
    }

    /// <summary>清除整个系列的刮削信息(重新刮削前用);返回受影响行数。</summary>
    public int ClearSeriesMatch(string seriesTitle)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE movies SET tmdb_id = NULL, poster_path = NULL, backdrop_path = NULL, overview = NULL, "
            + "rating = NULL, genres = NULL, cast_json = NULL WHERE series_title = $st";
        command.Parameters.AddWithValue("$st", seriesTitle);
        return command.ExecuteNonQuery();
    }

    private static CinemaMovie ReadMovie(SqliteDataReader reader)
    {
        var runtime = reader.IsDBNull(8) ? null : (int?)reader.GetInt32(8);
        var rating = reader.IsDBNull(7) ? null : (double?)reader.GetDouble(7);
        var addedAt = reader.IsDBNull(16) ? 0L : reader.GetInt64(16);
        return new CinemaMovie(
            reader.GetString(0), reader.GetString(1),
            reader.IsDBNull(2) ? null : (int?)reader.GetInt32(2),
            reader.GetInt64(3),
            reader.IsDBNull(4) ? null : (int?)reader.GetInt32(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetString(6),
            rating, runtime,
            reader.IsDBNull(9) ? "movie" : reader.GetString(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : (int?)reader.GetInt32(11),
            reader.IsDBNull(12) ? null : (int?)reader.GetInt32(12),
            reader.IsDBNull(13) ? null : reader.GetString(13),
            reader.IsDBNull(14) ? null : reader.GetString(14),
            reader.IsDBNull(15) ? null : reader.GetString(15),
            addedAt,
            reader.IsDBNull(17) ? false : reader.GetString(17) == "1");
    }

    private static long Count(SqliteConnection connection, SqliteTransaction transaction,
        string text, params (string Name, object? Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = text;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return (long)(command.ExecuteScalar() ?? 0L);
    }

    private static void Insert(SqliteConnection connection, SqliteTransaction transaction,
        string text, params (string Name, object? Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = text;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }

    private static bool IsVideoFile(string file)
    {
        var extension = Path.GetExtension(file).ToLowerInvariant();
        return extension is ".mp4" or ".mkv" or ".avi" or ".mov" or ".m4v" or ".webm" or ".wmv" or ".ts";
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={_dbPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL;";
        command.ExecuteNonQuery();
        return connection;
    }

    private void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS movies (
                file_path   TEXT PRIMARY KEY NOT NULL,
                title       TEXT NOT NULL,
                year        INTEGER,
                file_size   INTEGER NOT NULL,
                tmdb_id     INTEGER,
                poster_path TEXT,
                overview    TEXT,
                rating      REAL,
                runtime     INTEGER
            );
            """;
        command.ExecuteNonQuery();
        command.CommandText = "CREATE INDEX IF NOT EXISTS idx_movies_title ON movies(title);";
        command.ExecuteNonQuery();

        // 旧库升级:逐列补齐新字段(SQLite 无 ADD COLUMN IF NOT EXISTS)。
        var existing = new HashSet<string>();
        using (var probe = connection.CreateCommand())
        {
            probe.CommandText = "PRAGMA table_info(movies)";
            using var reader = probe.ExecuteReader();
            while (reader.Read())
            {
                existing.Add(reader.GetString(1));
            }
        }

        foreach (var (column, ddl) in new[]
                 {
                     ("kind", "ALTER TABLE movies ADD COLUMN kind TEXT NOT NULL DEFAULT 'movie'"),
                     ("series_title", "ALTER TABLE movies ADD COLUMN series_title TEXT"),
                     ("season", "ALTER TABLE movies ADD COLUMN season INTEGER"),
                     ("episode", "ALTER TABLE movies ADD COLUMN episode INTEGER"),
                     ("backdrop_path", "ALTER TABLE movies ADD COLUMN backdrop_path TEXT"),
                     ("genres", "ALTER TABLE movies ADD COLUMN genres TEXT"),
                     ("cast_json", "ALTER TABLE movies ADD COLUMN cast_json TEXT"),
                     ("added_at", "ALTER TABLE movies ADD COLUMN added_at INTEGER"),
                     ("favorite", "ALTER TABLE movies ADD COLUMN favorite TEXT NOT NULL DEFAULT '0'"),
                 })
        {
            if (!existing.Contains(column))
            {
                command.CommandText = ddl;
                command.ExecuteNonQuery();
            }
        }

        command.CommandText = "CREATE INDEX IF NOT EXISTS idx_movies_series ON movies(series_title);";
        command.ExecuteNonQuery();
    }
}
