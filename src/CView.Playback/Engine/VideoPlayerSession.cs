using LibVLCSharp.Shared;

namespace CView.Playback.Engine;

/// <summary>
/// libvlc 播放会话:一个 LibVLC 核心全应用共享,每个播放窗口持有一个 MediaPlayer。
/// 界面只负责把 MediaPlayer 绑到视频宿主,真正的解码由 libvlc 完成——
/// ffmpeg 管道引擎留给 libvlc 不认的特殊源,由直连判定选路。
/// </summary>
public sealed class VideoPlayerSession : IDisposable
{
    public static VideoPlayerSession? Shared { get; private set; }

    private readonly LibVLC _libVlc;
    private readonly bool _ownsCore;

    private VideoPlayerSession(LibVLC libVlc, bool ownsCore)
    {
        _libVlc = libVlc;
        _ownsCore = ownsCore;
        Player = new MediaPlayer(_libVlc) { EnableHardwareDecoding = true };
    }

    /// <summary>进程级单例;libvlc 核心只应初始化一次。</summary>
    public static VideoPlayerSession CreateShared()
    {
        if (Shared is not null)
        {
            return Shared;
        }

        LibVLCSharp.Shared.Core.Initialize();
        Shared = new VideoPlayerSession(new LibVLC("--no-video-title-show"), ownsCore: true);
        return Shared;
    }

    /// <summary>
    /// 多画面:在共享 libvlc 核心上再开一路独立 MediaPlayer;
    /// 核心生命周期仍归 Shared,子路 Dispose 只销毁自己的播放器。
    /// </summary>
    public static VideoPlayerSession CreateOnSharedCore()
    {
        CreateShared();
        return new VideoPlayerSession(Shared!._libVlc, ownsCore: false);
    }

    /// <summary>绑定到界面视频宿主后使用。</summary>
    public MediaPlayer Player { get; }

    /// <summary>播放本地文件或网络地址;可选挂载外挂字幕(slave)。</summary>
    public void Play(Uri source, IReadOnlyList<Uri>? subtitleSlaves = null)
    {
        var media = new Media(_libVlc, source);
        if (subtitleSlaves is not null)
        {
            foreach (var slave in subtitleSlaves)
            {
                media.AddSlave(MediaSlaveType.Subtitle, 0, slave.ToString());
            }
        }

        Player.Play(media);
    }

    public void Stop() => Player.Stop();

    public void Dispose()
    {
        Player.Dispose();
        if (_ownsCore)
        {
            _libVlc.Dispose();
            if (Shared == this)
            {
                Shared = null;
            }
        }
    }
}
