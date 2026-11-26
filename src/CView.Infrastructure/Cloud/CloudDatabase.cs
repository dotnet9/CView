using Microsoft.Data.Sqlite;

namespace CView.Infrastructure.Cloud;

/// <summary>一个网盘账号(WebDAV);密码明文存图库旁挂库,本地优先应用的已知取舍。</summary>
public sealed record CloudAccount(
    string Id,
    string Name,
    string BaseUrl,
    string UserName,
    string Password,
    long AddedAt);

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
            "SELECT id, name, base_url, username, password, added_at FROM accounts ORDER BY added_at DESC";
        using var reader = command.ExecuteReader();
        var list = new List<CloudAccount>();
        while (reader.Read())
        {
            list.Add(new CloudAccount(
                reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetInt64(5)));
        }

        return list;
    }

    public string AddAccount(string name, string baseUrl, string userName, string password)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO accounts (id, name, base_url, username, password, added_at)
            VALUES ($id, $name, $url, $user, $pass, $at)
            """;
        var id = Guid.NewGuid().ToString("N");
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$url", baseUrl);
        command.Parameters.AddWithValue("$user", userName);
        command.Parameters.AddWithValue("$pass", password);
        command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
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
    }
}
