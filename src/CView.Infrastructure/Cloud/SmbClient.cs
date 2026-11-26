using System.Net;
using CView.Content.Cloud;
using SMBLibrary;
using SMBLibrary.Client;

namespace CView.Infrastructure.Cloud;

/// <summary>
/// SMB2/3 客户端(SMBLibrary 纯托管实现):TreeConnect 共享后列目录与分块下载。
/// API 是同步的,统一丢进 Task.Run;每次动作即连即断,免维护长连接状态。
/// </summary>
public sealed class SmbClient : ICloudFileClient
{
    /// <summary>下载分块:SMB2 单次读上限随协商,512KB 是各实现的安全值。</summary>
    private const int ChunkSize = 512 * 1024;

    private readonly CloudEndpointInfo _endpoint;
    private readonly string _userName;
    private readonly string _password;

    public SmbClient(CloudEndpointInfo endpoint, string userName, string password)
    {
        _endpoint = endpoint;
        _userName = userName;
        _password = password;
    }

    public Task<IReadOnlyList<WebDavEntry>> ListAsync(
        string path, CancellationToken cancellationToken = default) =>
        Task.Run(() => List(path), cancellationToken);

    public Task<long> DownloadAsync(
        string path, string targetFile, CancellationToken cancellationToken = default) =>
        Task.Run(() => Download(path, targetFile, cancellationToken), cancellationToken);

    private IReadOnlyList<WebDavEntry> List(string path)
    {
        using var session = Connect();
        var handle = session.Store.CreateFile(out var directoryHandle, out _, CloudEndpoint.ToSmbPath(path),
            AccessMask.GENERIC_READ, SMBLibrary.FileAttributes.Directory,
            ShareAccess.Read | ShareAccess.Write, CreateDisposition.FILE_OPEN,
            CreateOptions.FILE_DIRECTORY_FILE, null);
        if (handle != NTStatus.STATUS_SUCCESS)
        {
            throw new HttpRequestException($"SMB 打开目录失败:{handle}");
        }

        try
        {
            var status = session.Store.QueryDirectory(out List<QueryDirectoryFileInformation> files,
                directoryHandle, "*", FileInformationClass.FileDirectoryInformation);
            if (status != NTStatus.STATUS_SUCCESS && status != NTStatus.STATUS_NO_MORE_FILES
                && status != NTStatus.STATUS_NO_SUCH_FILE)
            {
                throw new HttpRequestException($"SMB 列目录失败:{status}");
            }

            var prefix = path.Length == 0 ? string.Empty : path.TrimEnd('/') + "/";
            var entries = new List<WebDavEntry>();
            foreach (var info in files.OfType<FileDirectoryInformation>())
            {
                // . 与 .. 不进列表。
                if (info.FileName is "." or "..")
                {
                    continue;
                }

                var isDirectory = info.FileAttributes.HasFlag(SMBLibrary.FileAttributes.Directory);
                var name = info.FileName.Replace('\\', '/');
                entries.Add(new WebDavEntry(
                    prefix + name + (isDirectory ? "/" : string.Empty),
                    name,
                    isDirectory,
                    info.EndOfFile,
                    new DateTimeOffset(info.LastWriteTime).ToUnixTimeMilliseconds()));
            }

            return entries;
        }
        finally
        {
            session.Store.CloseFile(directoryHandle);
        }
    }

    private long Download(string path, string targetFile, CancellationToken cancellationToken)
    {
        using var session = Connect();
        var status = session.Store.CreateFile(out var fileHandle, out var fileStatus, CloudEndpoint.ToSmbPath(path),
            AccessMask.GENERIC_READ | AccessMask.SYNCHRONIZE, SMBLibrary.FileAttributes.Normal,
            ShareAccess.Read, CreateDisposition.FILE_OPEN, CreateOptions.FILE_NON_DIRECTORY_FILE, null);
        if (status != NTStatus.STATUS_SUCCESS)
        {
            throw new HttpRequestException($"SMB 打开文件失败:{status}");
        }

        try
        {
            // 1.5.x 的 CreateFile out 参数只有创建动作;文件大小走 GetFileInformation。
            if (session.Store.GetFileInformation(out var info, fileHandle,
                    FileInformationClass.FileStandardInformation) != NTStatus.STATUS_SUCCESS
                || info is not FileStandardInformation standard)
            {
                throw new HttpRequestException("SMB 取文件大小失败");
            }

            using var target = File.Create(targetFile);
            long offset = 0;
            var total = standard.EndOfFile;
            while (offset < total)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = session.Store.ReadFile(out var data, fileHandle, offset,
                    (int)Math.Min(ChunkSize, total - offset));
                if (read != NTStatus.STATUS_SUCCESS && read != NTStatus.STATUS_END_OF_FILE)
                {
                    throw new HttpRequestException($"SMB 读取失败:{read}");
                }

                if (data is not { Length: > 0 })
                {
                    break;
                }

                target.Write(data, 0, data.Length);
                offset += data.Length;
            }

            return offset;
        }
        finally
        {
            session.Store.CloseFile(fileHandle);
        }
    }

    /// <summary>连接 + 登录 + TreeConnect,用完即断;失败给出可读原因(主机不通/凭据/共享名)。</summary>
    private SmbSession Connect()
    {
        IPAddress? address;
        try
        {
            address = Dns.GetHostEntry(_endpoint.Host).AddressList
                .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                ?? Dns.GetHostEntry(_endpoint.Host).AddressList.FirstOrDefault();
        }
        catch (System.Net.Sockets.SocketException)
        {
            throw new HttpRequestException($"SMB 主机解析失败:{_endpoint.Host}");
        }

        if (address is null)
        {
            throw new HttpRequestException($"SMB 主机没有可用地址:{_endpoint.Host}");
        }

        var client = new SMB2Client();
        // SMBLibrary 直连固定 445 端口;地址里的端口只作提示。
        if (!client.Connect(address, SMBTransportType.DirectTCPTransport))
        {
            throw new HttpRequestException($"SMB 连不上 {_endpoint.Host}(查主机名/防火墙,需开 445 端口)");
        }

        try
        {
            // 用户名支持「域\用户」写法。
            var domain = string.Empty;
            var user = _userName;
            var backslash = user.IndexOf('\\');
            if (backslash > 0)
            {
                domain = user[..backslash];
                user = user[(backslash + 1)..];
            }

            if (client.Login(domain, user, _password) != NTStatus.STATUS_SUCCESS)
            {
                throw new HttpRequestException("SMB 登录被拒(查用户名/密码/访客权限)");
            }

            var store = client.TreeConnect(_endpoint.Share, out var status);
            if (status != NTStatus.STATUS_SUCCESS || store is null)
            {
                client.Logoff();
                throw new HttpRequestException($"SMB 挂载共享「{_endpoint.Share}」失败:{status}");
            }

            return new SmbSession(client, store);
        }
        catch
        {
            client.Disconnect();
            throw;
        }
    }


    public void Dispose()
    {
    }

    private sealed record SmbSession(SMB2Client Client, ISMBFileStore Store) : IDisposable
    {
        public void Dispose()
        {
            Store.Disconnect();
            Client.Logoff();
            Client.Disconnect();
        }
    }
}
