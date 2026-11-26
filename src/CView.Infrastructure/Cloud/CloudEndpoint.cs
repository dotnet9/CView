namespace CView.Infrastructure.Cloud;

/// <summary>解析后的网盘地址:协议类型 + 连接参数。</summary>
public sealed record CloudEndpointInfo(
    string Kind,
    string Host,
    int Port,
    string Share,
    string RawUrl);

/// <summary>
/// 网盘地址归类:smb://host/share、\\host\share、host/share(SMB)与 http(s) URL(WebDAV)。
/// 决定建哪种客户端、云端键的 scheme、账号表单的提示语。
/// </summary>
public static class CloudEndpoint
{
    public const string WebDav = "webdav";
    public const string Smb = "smb";
    public const string Aliyun = "aliyun";

    public const int SmbDefaultPort = 445;

    /// <summary>
    /// 地址能否建客户端:返回 null 表示可用,否则返回给人看的原因。
    /// 建客户端前先过这一关——WebDAV 地址不是合法 http(s) 绝对 URL 时 new Uri 会直接抛,
    /// 库里存着坏账号会让「打开图库」整条链路崩掉。
    /// </summary>
    public static string? Validate(string? url)
    {
        var trimmed = (url ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "地址不能为空";
        }

        var kind = KindOf(trimmed);
        if (kind == Aliyun)
        {
            return null;
        }

        if (kind == Smb)
        {
            var info = ParseSmb(trimmed);
            return info.Host.Length == 0 ? "SMB 地址缺少主机名(如 smb://192.168.1.10/视频)" : null;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return "WebDAV 地址需为 http(s) 开头的完整地址(如 https://dav.example.com/dav)";
        }

        return null;
    }

    /// <summary>按地址推断协议类型;smb:// 或 UNC → SMB,aliyundrive:// 或 aliyun:// → 阿里云盘,其余回 WebDAV。</summary>
    public static string KindOf(string url)
    {
        var trimmed = url.Trim();
        if (trimmed.StartsWith("smb://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("\\\\", StringComparison.Ordinal))
        {
            return Smb;
        }

        if (trimmed.StartsWith("aliyundrive://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("aliyun://", StringComparison.OrdinalIgnoreCase))
        {
            return Aliyun;
        }

        return WebDav;
    }

    /// <summary>解析 SMB 地址为连接参数;smb:// 前缀可省,UNC 反斜杠当斜杠。</summary>
    public static CloudEndpointInfo ParseSmb(string url)
    {
        var text = url.Trim().TrimStart('\\').Replace('\\', '/');
        if (text.StartsWith("smb://", StringComparison.OrdinalIgnoreCase))
        {
            text = text["smb://".Length..];
        }

        text = text.TrimEnd('/');

        var hostPart = text;
        var rest = string.Empty;
        var slash = text.IndexOf('/');
        if (slash >= 0)
        {
            hostPart = text[..slash];
            rest = text[(slash + 1)..];
        }

        var host = hostPart;
        var port = SmbDefaultPort;
        var colon = hostPart.LastIndexOf(':');
        if (colon > 0 && int.TryParse(hostPart[(colon + 1)..], out var parsedPort))
        {
            host = hostPart[..colon];
            port = parsedPort;
        }

        var share = rest.Split('/')[0];
        return new CloudEndpointInfo(Smb, host, port, share, url.Trim());
    }

    /// <summary>建对应协议的客户端;WebDAV/SMB/阿里云盘共用列表/下载两个动作。
    /// 阿里云盘:password 字段存刷新令牌,onTokenRotated 回存轮换后的新令牌。</summary>
    public static ICloudFileClient CreateClient(string url, string userName, string password,
        Action<string>? onTokenRotated = null)
    {
        if (KindOf(url) == Smb)
        {
            return new SmbClient(ParseSmb(url), userName, password);
        }

        if (KindOf(url) == Aliyun)
        {
            return new AliyunDriveClient(password, onTokenRotated);
        }

        return new WebDavClient(url, userName, password);
    }

    /// <summary>云路径 → SMBLibrary 反斜杠路径;根目录传空串。</summary>
    public static string ToSmbPath(string path)
    {
        var trimmed = path.Trim('/', '\\');
        return trimmed.Length == 0 ? string.Empty : trimmed.Replace('/', '\\');
    }
}
