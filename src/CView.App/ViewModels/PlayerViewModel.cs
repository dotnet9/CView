using CView.Playback.Engine;
using CView.Playback.Subtitles;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>播放窗口状态:播放/暂停/停止与进度文本;进度由窗口的节拍器回填。</summary>
public partial class PlayerViewModel : ObservableObject
{
    private readonly VideoPlayerSession _session;

    public PlayerViewModel(VideoPlayerSession session, string title, Uri source,
        long resumeMs = 0, Action<long, long>? persist = null)
    {
        _session = session;
        Title = title;
        Source = source;
        ResumeMs = resumeMs;
        Persist = persist;
    }

    public VideoPlayerSession Session => _session;

    /// <summary>播放目标;窗口绑定视频宿主后再启动播放。</summary>
    public Uri Source { get; }

    /// <summary>续播起点毫秒;0 表示从头播。</summary>
    public long ResumeMs { get; }

    /// <summary>进度落盘回调(位置,时长);窗口节拍器周期调用。</summary>
    public Action<long, long>? Persist { get; }

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string PositionLabel { get; set; } = "00:00 / 00:00";

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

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
    }

    [RelayCommand]
    private void Close() => RequestClose?.Invoke(this, EventArgs.Empty);

    /// <summary>由窗口节拍器周期调用,回填进度与播放态。</summary>
    public void RefreshFromPlayer()
    {
        var player = _session.Player;
        IsPlaying = player.IsPlaying;
        PositionLabel = $"{Format(player.Time)} / {Format(player.Length)}";
    }

    private static string Format(long milliseconds)
    {
        var total = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return total.Hours > 0
            ? $"{total.Hours}:{total.Minutes:D2}:{total.Seconds:D2}"
            : $"{total.Minutes:D2}:{total.Seconds:D2}";
    }
}
