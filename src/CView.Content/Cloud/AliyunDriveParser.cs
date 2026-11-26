using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CView.Content.Cloud;

/// <summary>阿里云盘 OpenAPI 刷新令牌响应(access 2 小时,refresh 轮换)。</summary>
public sealed record AliyunTokenResponse(string AccessToken, string RefreshToken, long ExpiresIn);

/// <summary>阿里云盘目录项(type = file / folder)。</summary>
public sealed record AliyunFileItem(string FileId, string Name, string Type, long Size, long UpdatedMs);

/// <summary>file/list 一页结果(items + 翻页 marker)。</summary>
public sealed record AliyunListPage(IReadOnlyList<AliyunFileItem> Items, string NextMarker);

/// <summary>
/// 阿里云盘 OpenAPI(https://openapi.alipan.com)请求构造与响应解析:
/// 全部独立成静态方法,采样 JSON 即可离线全量测试;网络层只在客户端里。
/// 端点:oauth/access_token(refresh 换 access,refresh 轮换)、users/me(default_drive_id)、
/// file/list(parent_file_id + marker 翻页)、file/get_download_url(临时直链)。
/// </summary>
public static class AliyunDriveParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public const string DefaultApiBase = "https://openapi.alipan.com";

    public static string BuildTokenRequest(string refreshToken) => JsonSerializer.Serialize(
        new { grant_type = "refresh_token", refresh_token = refreshToken }, Options);

    public static AliyunTokenResponse ParseTokenResponse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new AliyunTokenResponse(
            root.GetProperty("access_token").GetString() ?? string.Empty,
            root.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() ?? string.Empty : string.Empty,
            root.TryGetProperty("expires_in", out var expires) && expires.ValueKind == JsonValueKind.Number
                ? expires.GetInt64()
                : 7200);
    }

    public static string BuildListRequest(string driveId, string parentFileId, string marker) => JsonSerializer.Serialize(
        new
        {
            drive_id = driveId,
            parent_file_id = parentFileId,
            marker = marker,
            limit = 100,
            order_by = "name",
            order_direction = "ASC",
        }, Options);

    public static string BuildDownloadRequest(string driveId, string fileId) => JsonSerializer.Serialize(
        new { drive_id = driveId, file_id = fileId, expire_sec = 14400 }, Options);

    /// <summary>users/me → default_drive_id(账号主盘)。</summary>
    public static string ParseDriveId(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("default_drive_id", out var drive)
            ? drive.GetString() ?? string.Empty
            : string.Empty;
    }

    /// <summary>file/list 一页:items(file_id/name/type/size/updated_at ISO8601)+ next_marker。</summary>
    public static AliyunListPage ParseFileList(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var items = new List<AliyunFileItem>();
        if (root.TryGetProperty("items", out var array))
        {
            foreach (var item in array.EnumerateArray())
            {
                var fileId = item.TryGetProperty("file_id", out var id) ? id.GetString() ?? string.Empty : string.Empty;
                var name = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                var type = item.TryGetProperty("type", out var typeEl) ? typeEl.GetString() ?? "file" : "file";
                var size = item.TryGetProperty("size", out var sizeEl) && sizeEl.ValueKind == JsonValueKind.Number
                    ? sizeEl.GetInt64()
                    : 0;
                var updatedMs = 0L;
                if (item.TryGetProperty("updated_at", out var updated) && updated.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(updated.GetString(), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var parsed))
                {
                    updatedMs = parsed.ToUnixTimeMilliseconds();
                }

                if (fileId.Length > 0)
                {
                    items.Add(new AliyunFileItem(fileId, name, type, size, updatedMs));
                }
            }
        }

        var marker = root.TryGetProperty("next_marker", out var markerEl) ? markerEl.GetString() ?? string.Empty : string.Empty;
        return new AliyunListPage(items, marker);
    }

    /// <summary>get_download_url → 临时直链。</summary>
    public static string ParseDownloadUrl(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("url", out var url) ? url.GetString() ?? string.Empty : string.Empty;
    }

    /// <summary>目录项映射为通用 WebDAV 语义(href = 父路径 + 名称,目录带尾斜杠)。</summary>
    public static WebDavEntry ToEntry(AliyunFileItem item, string parentPath)
    {
        var isFolder = item.Type == "folder";
        var href = (parentPath.Length == 0 ? string.Empty : parentPath.TrimEnd('/') + "/") + item.Name
            + (isFolder ? "/" : string.Empty);
        return new WebDavEntry(href, item.Name, isFolder, item.Size, item.UpdatedMs);
    }

    /// <summary>POST JSON 的通用消息体(客户端与测试共用构造)。</summary>
    public static string Utf8(string json) => json;
}
