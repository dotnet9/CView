namespace CView.Infrastructure.Cloud;

/// <summary>
/// 网盘影片键:「webdav://{账号Id}/{远端路径}」。作为 Cinema.db 的 file_path 主键与播放进度键,
/// 播放时按账号取凭据走云缓存管线;键稳定,断点续播与刮削都认它。
/// </summary>
public static class CloudMovieKey
{
    public const string Scheme = "webdav";

    public static string Build(string accountId, string path) =>
        $"{Scheme}://{accountId}/{path.TrimStart('/')}";

    public static bool TryParse(string key, out string accountId, out string path)
    {
        accountId = string.Empty;
        path = string.Empty;
        var prefix = $"{Scheme}://";
        if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = key[prefix.Length..];
        var slash = rest.IndexOf('/');
        if (slash <= 0)
        {
            return false;
        }

        accountId = rest[..slash];
        path = rest[(slash + 1)..];
        return path.Length > 0;
    }
}
