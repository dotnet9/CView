namespace CView.Infrastructure.Cloud;

/// <summary>
/// 网盘影片键:「{协议}://{账号Id}/{远端路径}」(协议 = webdav / smb / aliyun)。
/// 作为 Cinema.db 的 file_path 主键与播放进度键,播放时按账号取凭据走云缓存管线;
/// 键稳定,断点续播与刮削都认它。
/// </summary>
public static class CloudMovieKey
{
    public const string WebDavScheme = "webdav";
    public const string SmbScheme = "smb";
    public const string AliyunScheme = "aliyun";

    public static string Build(string scheme, string accountId, string path) =>
        $"{scheme}://{accountId}/{path.TrimStart('/')}";

    public static bool TryParse(string key, out string scheme, out string accountId, out string path)
    {
        scheme = string.Empty;
        accountId = string.Empty;
        path = string.Empty;
        var colon = key.IndexOf("://", StringComparison.Ordinal);
        if (colon <= 0)
        {
            return false;
        }

        scheme = key[..colon];
        if (scheme is not (WebDavScheme or SmbScheme or AliyunScheme))
        {
            return false;
        }

        var rest = key[(colon + 3)..];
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
