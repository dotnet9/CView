using CView.Core.Media;
using Microsoft.Data.Sqlite;

namespace CView.Infrastructure.Data;

/// <summary>
/// 图库主元数据库访问:assets 表的建表、批量对账、分页查询。
/// 查询下推 SQLite、按窗口翻页,大图库不把全量拉进内存。
/// </summary>
public sealed class MetadataStore
{
    private readonly string _dbPath;

    public MetadataStore(GalleryDatabase gallery) => _dbPath = gallery.MetadataPath;

    /// <summary>建表幂等;v0 阶段不做迁移,升列时在此追加 ALTER。</summary>
    public void Initialize()
    {
        using var connection = Open();
        Execute(connection,
            """
            CREATE TABLE IF NOT EXISTS assets (
                id           TEXT PRIMARY KEY NOT NULL,
                filename     TEXT NOT NULL,
                captured_at  REAL NOT NULL,
                added_at     REAL NOT NULL,
                pixel_width  INTEGER NOT NULL,
                pixel_height INTEGER NOT NULL,
                file_size    INTEGER NOT NULL,
                kind         TEXT NOT NULL,
                deleted_at   REAL
            );
            """);
        Execute(connection,
            """
            CREATE TABLE IF NOT EXISTS asset_analysis (
                asset_id    TEXT PRIMARY KEY NOT NULL,
                tags_json   TEXT NOT NULL,
                analyzed_at REAL NOT NULL
            );
            """);
        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_assets_captured ON assets(captured_at);");
        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_assets_deleted ON assets(deleted_at);");
    }

    /// <summary>批量对账写入:新资产插入、已有资产刷新大小与时间戳。</summary>
    public void UpsertAssets(IReadOnlyList<AssetRecord> assets)
    {
        if (assets.Count == 0)
        {
            return;
        }

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO assets (id, filename, captured_at, added_at, pixel_width, pixel_height, file_size, kind, deleted_at)
            VALUES ($id, $filename, $captured, $added, $w, $h, $size, $kind, NULL)
            ON CONFLICT(id) DO UPDATE SET
                filename     = $filename,
                captured_at  = $captured,
                pixel_width  = $w,
                pixel_height = $h,
                file_size    = $size,
                deleted_at   = NULL
            """;

        var id = command.Parameters.Add("$id", SqliteType.Text);
        var filename = command.Parameters.Add("$filename", SqliteType.Text);
        var captured = command.Parameters.Add("$captured", SqliteType.Real);
        var added = command.Parameters.Add("$added", SqliteType.Real);
        var width = command.Parameters.Add("$w", SqliteType.Integer);
        var height = command.Parameters.Add("$h", SqliteType.Integer);
        var size = command.Parameters.Add("$size", SqliteType.Integer);
        var kind = command.Parameters.Add("$kind", SqliteType.Text);

        foreach (var asset in assets)
        {
            id.Value = asset.Id;
            filename.Value = asset.FileName;
            captured.Value = asset.CapturedAt;
            added.Value = asset.AddedAt;
            width.Value = asset.PixelWidth;
            height.Value = asset.PixelHeight;
            size.Value = asset.FileSize;
            kind.Value = asset.Kind.ToString();
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>批量软删除:扫描发现文件已消失的资产进回收站。</summary>
    public void MarkDeleted(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE assets SET deleted_at = $now WHERE id = $id AND deleted_at IS NULL";
        var now = command.Parameters.Add("$now", SqliteType.Real);
        var id = command.Parameters.Add("$id", SqliteType.Text);

        foreach (var assetId in ids)
        {
            now.Value = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            id.Value = assetId;
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>按拍摄时间倒序分页;deleted 资产默认不出现。</summary>
    public IReadOnlyList<AssetRecord> QueryPage(int offset, int limit)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, filename, captured_at, added_at, pixel_width, pixel_height, file_size, kind, deleted_at
            FROM assets
            WHERE deleted_at IS NULL
            ORDER BY captured_at DESC, id DESC
            LIMIT $limit OFFSET $offset
            """;
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$offset", offset);

        using var reader = command.ExecuteReader();
        var result = new List<AssetRecord>();
        while (reader.Read())
        {
            result.Add(ReadAsset(reader));
        }

        return result;
    }

    /// <summary>全部资产 ID(含已删除),扫描对账用。</summary>
    public IReadOnlyList<string> AllIds()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM assets";
        using var reader = command.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read())
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    public int CountVisibleAssets()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM assets WHERE deleted_at IS NULL";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>
    /// 资产在「可见集按拍摄时间倒序」中的序号(0 基);网格顺序与此一致,
    /// 查看器据此定位,不必把整个列表拉进内存。
    /// </summary>
    public int GetVisibleIndex(string id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT COUNT(*) FROM assets
            WHERE deleted_at IS NULL
              AND (captured_at > (SELECT captured_at FROM assets WHERE id = $id)
                   OR (captured_at = (SELECT captured_at FROM assets WHERE id = $id)
                       AND id > $id))
            """;
        command.Parameters.AddWithValue("$id", id);
        var value = command.ExecuteScalar();
        return value is long count ? (int)count : Convert.ToInt32(value ?? 0L);
    }

    private static AssetRecord ReadAsset(SqliteDataReader reader)
    {
        var deletedAt = reader.IsDBNull(8) ? null : (double?)reader.GetDouble(8);
        return new AssetRecord(
            reader.GetString(0),
            reader.GetString(1),
            (long)reader.GetDouble(2),
            (long)reader.GetDouble(3),
            reader.GetInt32(4),
            reader.GetInt32(5),
            reader.GetInt64(6),
            Enum.Parse<AssetKind>(reader.GetString(7)),
            deletedAt is not null);
    }

    /// <summary>记录一条资产的分析结果:命中的标签 ID 与得分(JSON)。</summary>
    public void SaveAnalysis(string assetId, IReadOnlyList<(string TagId, double Score)> tags)
    {
        var payload = System.Text.Json.JsonSerializer.Serialize(tags.Select(t => new
        {
            id = t.TagId,
            score = Math.Round(t.Score, 4),
        }));

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO asset_analysis (asset_id, tags_json, analyzed_at)
            VALUES ($id, $tags, $at)
            ON CONFLICT(asset_id) DO UPDATE SET
                tags_json = $tags,
                analyzed_at = $at
            """;
        command.Parameters.AddWithValue("$id", assetId);
        command.Parameters.AddWithValue("$tags", payload);
        command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        command.ExecuteNonQuery();
    }

    /// <summary>读回某资产的分析标签;未分析过返回空表。</summary>
    public IReadOnlyList<(string TagId, double Score)> GetAnalysis(string assetId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT tags_json FROM asset_analysis WHERE asset_id = $id";
        command.Parameters.AddWithValue("$id", assetId);
        var json = command.ExecuteScalar() as string;
        if (json is null)
        {
            return [];
        }

        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray()
            .Select(e => (e.GetProperty("id").GetString() ?? string.Empty, e.GetProperty("score").GetDouble()))
            .ToList();
    }

    /// <summary>已分析资产数;体检页展示覆盖进度用。</summary>
    public int CountAnalyzedAssets()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM asset_analysis";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={_dbPath}");
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string text)
    {
        using var command = connection.CreateCommand();
        command.CommandText = text;
        command.ExecuteNonQuery();
    }
}
