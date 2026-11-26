using CView.Playback.Engine;
using CView.Playback.Subtitles;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;

namespace CView.App.ViewModels;

/// <summary>
/// 播放窗口状态:进度条拖跳、±10 秒步进、倍速循环、音轨切换与画面比例;
/// 进度由窗口的节拍器回填,拖动中的滑条不被节拍器覆盖。
/// </summary>
public partial class PlayerViewModel : ObservableObject
{
    private static readonly float[] Rates = [1f, 1.25f, 1.5f, 2f, 0.5f];
    private static readonly (string? Ratio, string Label)[] Aspects =
        [(null, "适应"), ("16:9", "16:9"), ("4:3", "4:3"), ("2.35:1", "2.35:1"), ("1:1", "1:1")];

    private readonly VideoPlayerSession _session;
    private int _rateIndex;
    private int _aspectIndex;
    private int _audioTrackIndex = -1;
    private TrackDescription[]? _audioTracks;

    public PlayerViewModel(VideoPlayerSession session, string title, Uri source,
        long resumeMs = 0, Action<long, long>? persist = null, bool isLive = false)
    {
        _session = session;
        Title = title;
        Source = source;
        ResumeMs = resumeMs;
        Persist = persist;
        IsLive = isLive;
    }

    public VideoPlayerSession Session => _session;

    /// <summary>播放目标;窗口绑定视频宿主后再启动播放。</summary>
    public Uri Source { get; }

    /// <summary>续播起点毫秒;0 表示从头播。</summary>
    public long ResumeMs { get; }

    /// <summary>进度落盘回调(位置,时长);窗口节拍器周期调用。</summary>
    public Action<long, long>? Persist { get; }

    /// <summary>直播源(HLS):支持时移——暂停缓冲、回退已缓冲段、回到直播边缘。</summary>
    [ObservableProperty]
    public partial bool IsLive { get; set; }

    /// <summary>时移状态行:贴边显示「● 直播」,落后显示「时移 −mm:ss」。</summary>
    [ObservableProperty]
    public partial string LiveLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string PositionLabel { get; set; } = "00:00 / 00:00";

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    /// <summary>进度条位置 0~1000(滑条档位);拖动中不被节拍器回写。</summary>
    [ObservableProperty]
    public partial double SeekValue { get; set; }

    [ObservableProperty]
    public partial bool IsSeeking { get; set; }

    [ObservableProperty]
    public partial string SpeedLabel { get; set; } = "1.0x";

    [ObservableProperty]
    public partial string AspectLabel { get; set; } = "画面:适应";

    [ObservableProperty]
    public partial string AudioTrackLabel { get; set; } = "音轨:默认";

    public event EventHandler? RequestClose;

    public void Open(Uri source)
    {
        // 本地文件顺手找外挂字幕;网络源不管。
        IReadOnlyList<Uri>? slaves = null;
        if (source.IsFile)
        {
            slaves = SubtitleLoader.FindSidecarFiles(source.LocalPath)
                .Select(file => new Uri(file))
                .ToList();
        }

        _session.Play(source, slaves);
    }

    [RelayCommand]
    private void Toggle()
    {
        if (_session.Player.IsPlaying)
        {
            _session.Player.Pause();
        }
        else
        {
            _session.Player.Play();
        }
    }

    [RelayCommand]
    public void Stop()
    {
        _session.Stop();
        PositionLabel = "00:00 / 00:00";
        SeekValue = 0;
    }

    [RelayCommand]
    private void Close() => RequestClose?.Invoke(this, EventArgs.Empty);

    /// <summary>±N 秒步进(键盘 ←→ 与按钮共用)。</summary>
    [RelayCommand]
    private void SeekBy(int seconds)
    {
        var player = _session.Player;
        if (player.Length <= 0)
        {
            return;
        }

        var target = Math.Clamp(player.Time + seconds * 1000L, 0, player.Length);
        player.Time = target;
        SeekValue = target * 1000.0 / player.Length;
        PositionLabel = $"{Format(target)} / {Format(player.Length)}";
    }

    /// <summary>拖动开始:节拍器停写滑条。</summary>
    [RelayCommand]
    private void BeginSeek() => IsSeeking = true;

    /// <summary>拖动结束:按档位落点跳转。</summary>
    [RelayCommand]
    private void EndSeek()
    {
        IsSeeking = false;
        var player = _session.Player;
        if (player.Length <= 0)
        {
            return;
        }

        var target = (long)(SeekValue / 1000.0 * player.Length);
        player.Time = target;
        PositionLabel = $"{Format(target)} / {Format(player.Length)}";
    }

    /// <summary>倍速循环 1.0 → 1.25 → 1.5 → 2.0 → 0.5 → 1.0。</summary>
    [RelayCommand]
    private void CycleSpeed()
    {
        _rateIndex = (_rateIndex + 1) % Rates.Length;
        var rate = Rates[_rateIndex];
        _session.Player.SetRate(rate);
        SpeedLabel = $"{rate:0.##}x";
    }

    /// <summary>画面比例循环:适应 → 16:9 → 4:3 → 2.35:1 → 1:1。</summary>
    [RelayCommand]
    private void CycleAspect()
    {
        _aspectIndex = (_aspectIndex + 1) % Aspects.Length;
        var (ratio, label) = Aspects[_aspectIndex];
        try
        {
            _session.Player.AspectRatio = ratio;
            AspectLabel = $"画面:{label}";
        }
        catch (Exception)
        {
            // 直播流等无视频输出场景比例不生效,保留标签原值。
        }
    }

    /// <summary>音轨循环:默认 → 逐轨;直播/无声源上保持默认。</summary>
    [RelayCommand]
    private void CycleAudioTrack()
    {
        var player = _session.Player;
        try
        {
            var tracks = player.AudioTrackDescription;
            if (tracks is null || tracks.Length <= 1)
            {
                AudioTrackLabel = "音轨:默认";
                return;
            }

            _audioTracks = tracks;
            _audioTrackIndex = (_audioTrackIndex + 1) % tracks.Length;
            player.SetAudioTrack(tracks[_audioTrackIndex].Id);
            AudioTrackLabel = $"音轨:{tracks[_audioTrackIndex].Name}";
        }
        catch (Exception)
        {
            AudioTrackLabel = "音轨:默认";
        }
    }

    /// <summary>由窗口节拍器周期调用,回填进度与播放态。</summary>
    public void RefreshFromPlayer()
    {
        var player = _session.Player;
        IsPlaying = player.IsPlaying;
        PositionLabel = $"{Format(player.Time)} / {Format(player.Length)}";
        if (!IsSeeking && player.Length > 0)
        {
            SeekValue = Math.Clamp(player.Time * 1000.0 / player.Length, 0, 1000);
        }

        if (IsLive)
        {
            // HLS 直播:窗口在涨,贴边算直播,落后算时移。
            LiveLabel = player.Length <= 0 || player.Length - player.Time < 15_000
                ? "● 直播"
                : $"时移 −{Format(player.Length - player.Time)}";
        }
    }

    // —— 时移(直播 HLS):暂停继续用 ⏯;回退吃缓冲段,回到直播跳到播放窗口边缘 ——

    /// <summary>时移回退 N 秒(在已缓冲窗口内,直播 HLS 的 Length 随播放增长)。</summary>
    [RelayCommand]
    private void ShiftBack(int seconds)
    {
        var player = _session.Player;
        if (player.Time <= 0)
        {
            return;
        }

        player.Time = Math.Max(0, player.Time - seconds * 1000L);
        StatusHint = $"已回退 {seconds} 秒(缓冲窗口内)。";
    }

    /// <summary>回到直播边缘:跳到播放窗口末端;没有长度信息时提示重新切台。</summary>
    [RelayCommand]
    private void ShiftToLive()
    {
        var player = _session.Player;
        if (player.Length > 0)
        {
            player.Time = Math.Max(0, player.Length - 1_000);
            StatusHint = "已回到直播边缘。";
            return;
        }

        StatusHint = "该流读不到播放窗口;重新切台即回直播。";
    }

    /// <summary>播放器给窗口的状态提示(时移操作反馈)。</summary>
    [ObservableProperty]
    public partial string StatusHint { get; set; } = string.Empty;

    private static string Format(long milliseconds)
    {
        var total = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return total.Hours > 0
            ? $"{total.Hours}:{total.Minutes:D2}:{total.Seconds:D2}"
            : $"{total.Minutes:D2}:{total.Seconds:D2}";
    }
}
