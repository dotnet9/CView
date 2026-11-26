using System.Net.Http.Headers;
using System.Text;
using CView.Content.Cloud;

namespace CView.Infrastructure.Cloud;

/// <summary>
/// 阿里云盘(OpenAPI)客户端:刷新令牌换 access(refresh 轮换,回调回存),
/// 路径按段爬位(root 起逐段 list 找名),列目录翻页聚合,下载走临时直链。
/// 契约与 WebDAV/SMB 一致:只暴露「列目录 + 下载」,目录浏览与影院扫描不感知协议。
/// 账号形态:Base-URL 填 aliyundrive://标记(仅识别协议),密码字段存刷新令牌。
/// </summary>
public sealed class AliyunDriveClient : ICloudFileClient
{
    private readonly HttpClient _http;
    private readonly string _apiBase;
    private string _refreshToken;
    private readonly Action<string>? _onTokenRotated;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);
    private string? _accessToken;
    private string? _driveId;

    /// <summary>path → file_id 爬位缓存(每客户端一份,目录浏览与扫描共用)。</summary>
    private readonly Dictionary<string, string> _folderIds = new(StringComparer.Ordinal)
    {
        [string.Empty] = "root",
    };

    public AliyunDriveClient(string refreshToken, Action<string>? onTokenRotated = null,
        string? apiBase = null)
    {
        _refreshToken = refreshToken;
        _onTokenRotated = onTokenRotated;
        _apiBase = apiBase ?? AliyunDriveParser.DefaultApiBase;
        _http = new HttpClient();
    }

    public async Task<IReadOnlyList<WebDavEntry>> ListAsync(
        string path, CancellationToken cancellationToken = default)
    {
        var parentId = await ResolveFolderIdAsync(path, cancellationToken).ConfigureAwait(false);
        var driveId = await EnsureDriveIdAsync(cancellationToken).ConfigureAwait(false);
        var entries = new List<WebDavEntry>();
        var marker = string.Empty;
        while (true)
        {
            var json = await PostAsync(
                $"{_apiBase}/api/v2/file/list",
                AliyunDriveParser.BuildListRequest(driveId, parentId, marker),
                cancellationToken).ConfigureAwait(false);
            var page = AliyunDriveParser.ParseFileList(json);
            entries.AddRange(page.Items.Select(item => AliyunDriveParser.ToEntry(item, path)));
            if (page.NextMarker.Length == 0)
            {
                break;
            }

            marker = page.NextMarker;
        }

        return entries;
    }

    public async Task<long> DownloadAsync(
        string path, string targetFile, CancellationToken cancellationToken = default)
    {
        var fileId = await ResolveFileIdAsync(path, cancellationToken).ConfigureAwait(false);
        var driveId = await EnsureDriveIdAsync(cancellationToken).ConfigureAwait(false);
        var directJson = await PostAsync(
            $"{_apiBase}/api/v2/file/get_download_url",
            AliyunDriveParser.BuildDownloadRequest(driveId, fileId),
            cancellationToken).ConfigureAwait(false);
        var url = AliyunDriveParser.ParseDownloadUrl(directJson);
        if (url.Length == 0)
        {
            throw new HttpRequestException($"阿里云盘没有返回直链:{path}");
        }

        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = 0L;
        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var target = new FileStream(targetFile, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[1 << 16];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                total += read;
            }
        }

        return total;
    }

    // —— 令牌与盘位 ——

    /// <summary>取有效 access;过期(401)时刷新一次并重放。</summary>
    private async Task<string> EnsureTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is not null)
        {
            return _accessToken;
        }

        await _tokenGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_accessToken is not null)
            {
                return _accessToken;
            }

            var json = await PostRawAsync(
                $"{_apiBase}/oauth/access_token",
                AliyunDriveParser.BuildTokenRequest(_refreshToken),
                cancellationToken).ConfigureAwait(false);
            var token = AliyunDriveParser.ParseTokenResponse(json);
            if (token.AccessToken.Length == 0)
            {
                throw new HttpRequestException("阿里云盘令牌刷新失败:响应缺 access_token。");
            }

            _accessToken = token.AccessToken;
            if (token.RefreshToken.Length > 0 && token.RefreshToken != _refreshToken)
            {
                _refreshToken = token.RefreshToken;
                _onTokenRotated?.Invoke(token.RefreshToken);
            }

            return _accessToken;
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    /// <summary>令牌失效(401)时作废缓存,下一次调用重刷新。</summary>
    private void InvalidateToken() => _accessToken = null;

    private async Task<string> EnsureDriveIdAsync(CancellationToken cancellationToken)
    {
        if (_driveId is not null)
        {
            return _driveId;
        }

        var token = await EnsureTokenAsync(cancellationToken).ConfigureAwait(false);
        var json = await SendAuthedAsync(HttpMethod.Get, $"{_apiBase}/api/v2/users/me", null, token, cancellationToken)
            .ConfigureAwait(false);
        var driveId = AliyunDriveParser.ParseDriveId(json);
        if (driveId.Length == 0)
        {
            throw new HttpRequestException("阿里云盘取不到 default_drive_id:确认令牌来自开放平台应用。");
        }

        _driveId = driveId;
        return driveId;
    }

    // —— 路径爬位:从 root 逐段按名匹配文件夹 ——

    private async Task<string> ResolveFolderIdAsync(string path, CancellationToken cancellationToken)
    {
        var normalized = path.Trim('/').TrimEnd('/');
        if (_folderIds.TryGetValue(normalized, out var known))
        {
            return known;
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = string.Empty;
        foreach (var segment in segments)
        {
            var parentId = _folderIds.TryGetValue(current, out var id)
                ? id
                : await ResolveFolderIdAsync(current, cancellationToken).ConfigureAwait(false);
            var hit = (await ListRawAsync(parentId, cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(item => item.Type == "folder"
                    && item.Name.Equals(segment, StringComparison.Ordinal));
            if (hit is null)
            {
                throw new HttpRequestException($"阿里云盘找不到目录:{current}/{segment}");
            }

            current = current.Length == 0 ? segment : current + "/" + segment;
            _folderIds[current] = hit.FileId;
        }

        return _folderIds[normalized];
    }

    private async Task<string> ResolveFileIdAsync(string path, CancellationToken cancellationToken)
    {
        var normalized = path.Trim('/').TrimEnd('/');
        var slash = normalized.LastIndexOf('/');
        var parentPath = slash < 0 ? string.Empty : normalized[..slash];
        var name = slash < 0 ? normalized : normalized[(slash + 1)..];
        var parentId = await ResolveFolderIdAsync(parentPath, cancellationToken).ConfigureAwait(false);
        var hit = (await ListRawAsync(parentId, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(item => item.Type == "file"
                && item.Name.Equals(name, StringComparison.Ordinal));
        return hit?.FileId
            ?? throw new HttpRequestException($"阿里云盘找不到文件:{normalized}");
    }

    /// <summary>拉全量一目录(翻页),只给原始条目(爬位用,不映射)。</summary>
    private async Task<IReadOnlyList<AliyunFileItem>> ListRawAsync(
        string parentFileId, CancellationToken cancellationToken)
    {
        var driveId = await EnsureDriveIdAsync(cancellationToken).ConfigureAwait(false);
        var items = new List<AliyunFileItem>();
        var marker = string.Empty;
        while (true)
        {
            var json = await PostAsync(
                $"{_apiBase}/api/v2/file/list",
                AliyunDriveParser.BuildListRequest(driveId, parentFileId, marker),
                cancellationToken).ConfigureAwait(false);
            var page = AliyunDriveParser.ParseFileList(json);
            items.AddRange(page.Items);
            if (page.NextMarker.Length == 0)
            {
                break;
            }

            marker = page.NextMarker;
        }

        return items;
    }

    /// <summary>POST JSON(带鉴权;401 刷新一次重放)。</summary>
    private async Task<string> PostAsync(string url, string requestJson, CancellationToken cancellationToken)
    {
        var token = await EnsureTokenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SendAuthedAsync(HttpMethod.Post, url, requestJson, token, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            InvalidateToken();
            var fresh = await EnsureTokenAsync(cancellationToken).ConfigureAwait(false);
            return await SendAuthedAsync(HttpMethod.Post, url, requestJson, fresh, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<string> SendAuthedAsync(HttpMethod method, string url, string? requestJson,
        string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        if (requestJson is not null)
        {
            request.Content = new StringContent(requestJson, Encoding.UTF8, "application/json");
        }

        return await PostRawAsync(request, accessToken, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>裸 POST(令牌端点无鉴权头);非 2xx 抛 HttpRequestException 带 StatusCode。</summary>
    private async Task<string> PostRawAsync(string url, string requestJson, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Content = new StringContent(requestJson, Encoding.UTF8, "application/json");
        return await PostRawAsync(request, accessToken: null, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> PostRawAsync(HttpRequestMessage request, string? accessToken,
        CancellationToken cancellationToken)
    {
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"阿里云盘接口 {(int)response.StatusCode}:{Truncate(body, 160)}", null, response.StatusCode);
        }

        return body;
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";

    public void Dispose() => _http.Dispose();
}
