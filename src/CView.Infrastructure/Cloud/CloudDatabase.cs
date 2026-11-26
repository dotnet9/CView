using Microsoft.Data.Sqlite;

namespace CView.Infrastructure.Cloud;

/// <summary>一个网盘账号(WebDAV / SMB);密码明文存图库旁挂库,本地优先应用的已知取舍。</summary>
public sealed record CloudAccount(
    string Id,
    string Name,
    string BaseUrl,
    string UserName,
    string Password,
    long AddedAt,
    string Kind = CloudEndpoint.WebDav);

/// <summary>
/// 网络存储库(每图库一套 Cloud.db):账号增删改查;目录浏览不走库,直连远端。
/// </summary>
public sealed class CloudDatabase
{
    private readonly string _dbPath;

    public CloudDatabase(string dbPath)
    {
        _dbPath = dbPath;
        var dir = Path.GetDirectoryName(_dbPath);
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
        }

        Initialize();
    }

    /// <summary>全部账号(按加入时间倒序)。</summary>
    public IReadOnlyList<CloudAccount> GetAccounts()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, name, base_url, username, password, added_at, kind FROM accounts ORDER BY added_at DESC";
        using var reader = command.ExecuteReader();
        var list = new List<CloudAccount>();
        while (reader.Read())
        {
            list.Add(new CloudAccount(
                reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetInt64(5),
                reader.FieldCount > 6 && !reader.IsDBNull(6) ? reader.GetString(6) : CloudEndpoint.WebDav));
        }

        return list;
    }

    public string AddAccount(string name, string baseUrl, string userName, string password, string? kind = null)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO accounts (id, name, base_url, username, password, added_at, kind)
            VALUES ($id, $name, $url, $user, $pass, $at, $kind)
            """;
        var id = Guid.NewGuid().ToString("N");
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$url", baseUrl);
        command.Parameters.AddWithValue("$user", userName);
        command.Parameters.AddWithValue("$pass", password);
        command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$kind", kind ?? CloudEndpoint.KindOf(baseUrl));
        command.ExecuteNonQuery();
        return id;
    }

    public void UpdateAccount(string id, string name, string baseUrl, string userName, string password)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE accounts SET name = $name, base_url = $url, username = $user,
                                password = CASE WHEN $pass = '' THEN password ELSE $pass END
            WHERE id = $id
            """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$url", baseUrl);
        command.Parameters.AddWithValue("$user", userName);
        command.Parameters.AddWithValue("$pass", password);
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void DeleteAccount(string id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM accounts WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    /// <summary>只更新凭据字段(阿里云盘 refresh token 轮换回存;WebDAV/SMB 换密码)。</summary>
    public void UpdatePassword(string id, string password)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE accounts SET password = $p WHERE id = $id";
        command.Parameters.AddWithValue("$p", password);
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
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
            CREATE TABLE IF NOT EXISTS accounts (
                id       TEXT PRIMARY KEY NOT NULL,
                name     TEXT NOT NULL,
                base_url TEXT NOT NULL,
                username TEXT NOT NULL,
                password TEXT NOT NULL,
                added_at INTEGER NOT NULL
            );
            """;
        command.ExecuteNonQuery();

        // 旧库升级:smb 账号引入后的 kind 列。
        using (var probe = connection.CreateCommand())
        {
            probe.CommandText = "SELECT COUNT(*) FROM pragma_table_info('accounts') WHERE name = 'kind'";
            var exists = Convert.ToInt32(probe.ExecuteScalar()) > 0;
            if (!exists)
            {
                command.CommandText = "ALTER TABLE accounts ADD COLUMN kind TEXT NOT NULL DEFAULT 'webdav'";
                command.ExecuteNonQuery();
            }
        }
    }
}
