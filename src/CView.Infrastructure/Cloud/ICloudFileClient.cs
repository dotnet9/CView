using CView.Content.Cloud;

namespace CView.Infrastructure.Cloud;

/// <summary>
/// 网盘文件客户端契约:目录浏览与影院扫描只认「列目录 + 下载」两个动作,
/// WebDAV 与 SMB 各出一实现,上层(CloudViewModel/播放管线)不感知协议。
/// </summary>
public interface ICloudFileClient : IDisposable
{
    /// <summary>列目录;返回不含自身目录项。路径是账号内相对路径(不带开头斜杠)。</summary>
    Task<IReadOnlyList<WebDavEntry>> ListAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>下载文件到本地路径;返回字节数。</summary>
    Task<long> DownloadAsync(string path, string targetFile, CancellationToken cancellationToken = default);
}
