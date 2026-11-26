using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CView.Content.Cloud;

namespace CView.Infrastructure.Cloud;

/// <summary>
/// WebDAV 客户端:Basic 鉴权、PROPFIND 列目录、GET 下载落盘。
/// 适配坚果云/Alist/群晖等标准实现;目录浏览与网盘影院共用。
/// </summary>
public sealed class WebDavClient : ICloudFileClient
{
    private static readonly HttpMethod PropFindMethod = new("PROPFIND");

    private readonly Uri _baseUri;
    private readonly HttpClient _http;

    public WebDavClient(string baseUrl, string userName, string password)
    {
        _baseUri = new Uri(baseUrl.TrimEnd('/') + "/");
        _http = new HttpClient();
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{password}")));
    }

    /// <summary>列目录(Depth 1);返回不含自身目录项。</summary>
    public async Task<IReadOnlyList<WebDavEntry>> ListAsync(
        string path, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(PropFindMethod, Resolve(path));
        request.Headers.Add("Depth", "1");
        request.Content = new StringContent(
            """
            <?xml version="1.0" encoding="utf-8"?>
            <d:propfind xmlns:d="DAV:"><d:prop>
              <d:displayname/><d:getcontentlength/><d:getlastmodified/><d:resourcetype/>
            </d:prop></d:propfind>
            """, Encoding.UTF8, "application/xml");

        var (stream, statusCode) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        using (stream)
        {
            var code = (int)statusCode;
            if (code != 207 && code != 200)
            {
                throw new HttpRequestException($"WebDAV 列目录失败:{code}");
            }

            var entries = WebDavParser.ParseMultistatus(stream);
            return entries.Skip(1).ToList(); // 第一条是目录自身
        }
    }

    /// <summary>下载文件到本地路径;返回文件字节数。</summary>
    public async Task<long> DownloadAsync(
        string path, string targetFile, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Resolve(path));
        var (stream, statusCode) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        using (stream)
        {
            if (statusCode != HttpStatusCode.OK)
            {
                throw new HttpRequestException($"WebDAV 下载失败:{(int)statusCode}");
            }

            await using var target = File.Create(targetFile);
            await stream.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            return target.Length;
        }
    }

    private async Task<(Stream Stream, HttpStatusCode Status)> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        return (await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            response.StatusCode);
    }

    private Uri Resolve(string path) => new(_baseUri, path.TrimStart('/'));

    public void Dispose() => _http.Dispose();
}
