using CView.Infrastructure.Music;
using System.Net.Sockets;
using System.Net;
using System.Text;

namespace CView.Modules.Music.TestSupport;

/// <summary>本地假 GD 服务:回环端口应答 search/pic/lyric/url 四类请求,全程无外网依赖。</summary>
public sealed class GdStub : IDisposable
{
    private readonly TcpListener _listener;

    public GdStub()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _ = AcceptLoopAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>已应答的请求数(证明搜索确实打到了假服务,而非缓存静默通过)。</summary>
    public int Requests { get; private set; }

    /// <summary>已应答请求的路径(带查询串;按序追加,断言 source/br 等参数用)。</summary>
    public System.Collections.Generic.List<string> Paths { get; } = [];

    /// <summary>故障注入:>0 时接下来 N 个请求先回 503(测 Provider 的短退避重试),回完恢复正常。</summary>
    public int FailFirst { get; set; }

    /// <summary>建一条指向本假服务的 GD 搜歌源。</summary>
    public MusicSource AddSource(MusicDatabase database, string name = "GD") =>
        database.AddSource(name, $"http://127.0.0.1:{Port}/", "gdmusic");

    private async Task AcceptLoopAsync()
    {
        while (true)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync();
                using var stream = client.GetStream();
                var buffer = new byte[4096];
                var head = new StringBuilder();
                while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer);
                    if (read == 0)
                    {
                        return;
                    }

                    head.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                var path = head.ToString().Split(' ')[1];
                Paths.Add(path);
                if (FailFirst > 0)
                {
                    FailFirst--;
                    Requests++;
                    var gone = Encoding.ASCII.GetBytes(
                        "HTTP/1.1 503 Service Unavailable\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(gone);
                    continue;
                }

                var body = path.Contains("types=search", StringComparison.Ordinal) ? SearchBody : """{"url":null}""";
                var payload = Encoding.UTF8.GetBytes(body);
                var header = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(header);
                await stream.WriteAsync(payload);
                Requests++;
            }
            catch (SocketException)
            {
                return; // 监听已停:退出循环。
            }
            catch (IOException)
            {
                // 客户端提前断开:继续下一次接受。
            }
        }
    }

    private const string SearchBody = """
        [
          { "id": "1", "url_id": "1u", "name": "晴天", "artist": ["周杰伦"], "album": "叶惠美", "pic_id": "p1", "lyric_id": "1", "source": "netease" },
          { "id": "2", "url_id": "2u", "name": "七里香", "artist": ["周杰伦"], "album": "七里香", "pic_id": "p2", "lyric_id": "2", "source": "netease" }
        ]
        """;

    public void Dispose() => _listener.Stop();
}
