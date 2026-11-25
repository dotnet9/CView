using CView.Content.Cinema;
using Microsoft.Data.Sqlite;

namespace CView.Infrastructure.Cinema;

/// <summary>影院里的一部影片:来自本地视频文件,刮削信息可后补。</summary>
public sealed record CinemaMovie(
    string FilePath,
    string Title,
    int? Year,
    long FileSize,
    int? TmdbId,
    string? PosterPath,
    string? Overview,
    double? Rating,
    int? RuntimeMinutes);

/// <summary>
/// 影院库(每图库一套 Cinema.db):本地影片扫描入库,TMDB 补全后缓存海报与简介。
/// </summary>
public sealed class CinemaDatabase
{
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

    /// <summary>扫描影片文件夹:递归视频文件、按文件名解析标题年份、新片插入旧片保留刮削状态。</summary>
    public int ImportFolder(string rootFolder, CancellationToken cancellationToken = default)
    {
        var inserted = 0;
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
                "INSERT INTO movies (file_path, title, year, file_size) VALUES ($p, $t, $y, $s)",
                ("$p", file), ("$t", parsed.Title), ("$y", parsed.Year?.ToString()), ("$s", size.ToString()));
            inserted++;
        }

        transaction.Commit();
        return inserted;
    }

    /// <summary>待刮削影片(没有 TMDB ID 的),供刮削循环取用。</summary>
    public IReadOnlyList<CinemaMovie> GetUnmatched(int limit = 50)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT file_path, title, year, file_size, tmdb_id, poster_path, overview, rating, runtime FROM movies " +
            "WHERE tmdb_id IS NULL ORDER BY title LIMIT $n";
        command.Parameters.AddWithValue("$n", limit);
        using var reader = command.ExecuteReader();
        var list = new List<CinemaMovie>();
        while (reader.Read())
        {
            list.Add(ReadMovie(reader));
        }

        return list;
    }

    public IReadOnlyList<CinemaMovie> GetAll()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT file_path, title, year, file_size, tmdb_id, poster_path, overview, rating, runtime FROM movies ORDER BY title";
        using var reader = command.ExecuteReader();
        var list = new List<CinemaMovie>();
        while (reader.Read())
        {
            list.Add(ReadMovie(reader));
        }

        return list;
    }

    /// <summary>把 TMDB 匹配结果写回影片。</summary>
    public void SaveMatch(string filePath, TmdbMovieDetail detail, int tmdbId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE movies SET tmdb_id = $id, poster_path = $poster, overview = $overview,
                              rating = $rating, runtime = $runtime, title = $title
            WHERE file_path = $p
            """;
        command.Parameters.AddWithValue("$id", tmdbId);
        command.Parameters.AddWithValue("$poster", detail.PosterUrl);
        command.Parameters.AddWithValue("$overview", (object?)detail.Overview ?? DBNull.Value);
        command.Parameters.AddWithValue("$rating", detail.Rating);
        command.Parameters.AddWithValue("$runtime", detail.RuntimeMinutes);
        command.Parameters.AddWithValue("$title", detail.Title);
        command.Parameters.AddWithValue("$p", filePath);
        command.ExecuteNonQuery();
    }

    private static CinemaMovie ReadMovie(SqliteDataReader reader)
    {
        var runtime = reader.IsDBNull(8) ? null : (int?)reader.GetInt32(8);
        var rating = reader.IsDBNull(7) ? null : (double?)reader.GetDouble(7);
        return new CinemaMovie(
            reader.GetString(0), reader.GetString(1),
            reader.IsDBNull(2) ? null : (int?)reader.GetInt32(2),
            reader.GetInt64(3),
            reader.IsDBNull(4) ? null : (int?)reader.GetInt32(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetString(6),
            rating, runtime);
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
    }
}
