using System.ComponentModel;
using System.Windows.Input;
using CView.Modules.Music.Domain.Playback;
using CView.Modules.Music.Infrastructure.Playback;
using CView.Modules.Music.ViewModels.Player;
using CodeWF.Toolkit.EventBus;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Settings.Cards;

/// <summary>
/// 设置页「播放」卡:播放模式、桌面歌词两颗单键循环键,与常驻播放条同一状态源(播放中心)——
/// 播放条上的模式键 / 「词」键切过了,这里的键面跟着变。另带两项播放条上够不着的设置:桌面歌词锁定与字号,
/// 以及播放缓存(在线歌边播边存,离线可播)的占用展示与清空。
/// </summary>
public sealed partial class PlaybackCard : INotifyPropertyChanged, IDisposable
{
    /// <summary>桌面歌词字号三档(小 / 中 / 大)。</summary>
    public static readonly IReadOnlyList<double> LyricsSizes = [14, 17, 22];

    private readonly NowPlayingViewModel _player;

    public PlaybackCard(NowPlayingViewModel player)
    {
        _player = player;
        PlayMode = new CyclingOption<MusicPlayMode>(
            [MusicPlayMode.Loop, MusicPlayMode.OneLoop, MusicPlayMode.Shuffle],
            mode => Tr.R(mode switch
            {
                MusicPlayMode.OneLoop => Lang.Player.ModeOneLoop,
                MusicPlayMode.Shuffle => Lang.Player.ModeShuffle,
                _ => Lang.Player.ModeLoop,
            }),
            () => player.Mode,
            mode => player.Mode = mode);
        DeskLyrics = new CyclingOption<bool>(
            [false, true],
            on => Tr.R(on ? Lang.Settings.DeskLyricsOn : Lang.Settings.DeskLyricsOff),
            () => player.ShowDeskLyrics,
            on => player.ShowDeskLyrics = on);
        DeskLyricsLock = new CyclingOption<bool>(
            [false, true],
            locked => Tr.R(locked ? Lang.Settings.DeskLyricsLocked : Lang.Settings.DeskLyricsLock),
            () => player.DeskLyricsLocked,
            locked => player.DeskLyricsLocked = locked);
        DeskLyricsSize = new CyclingOption<double>(
            LyricsSizes,
            LyricsSizeLabel,
            () => player.DeskLyricsFontSize,
            size => player.DeskLyricsFontSize = size);
        _player.PropertyChanged += OnPlayerChanged;
    }

    /// <summary>播放模式键(列表循环 → 单曲循环 → 随机)。</summary>
    public CyclingOption<MusicPlayMode> PlayMode { get; }

    /// <summary>播放缓存提示(在线歌边播边存的落盘量;进设置页/清空时刷新)。</summary>
    public string PlaybackCacheHint => Tr.F("Localization.CView_Music.Settings.PlaybackCacheHintFormat",
        FormatBytes(MusicPlaybackCache.Instance.UsedBytes()));

    /// <summary>清空播放缓存(在线歌的边播边存;本地曲库文件不受影响)。</summary>
    [RelayCommand]
    private void ClearPlaybackCache()
    {
        MusicPlaybackCache.Instance.Clear();
        Raise(nameof(PlaybackCacheHint));
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L * 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):0.#} GB",
        >= 1L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        >= 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes} B",
    };

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>键面刷新通知(设置行是绑定读取,清空/刷新后重算)。</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>桌面歌词开关键(未开启 ⇄ 已开启)。</summary>
    public CyclingOption<bool> DeskLyrics { get; }

    /// <summary>桌面歌词锁定键(解锁 ⇄ 已锁定)。</summary>
    public CyclingOption<bool> DeskLyricsLock { get; }

    /// <summary>桌面歌词字号键(小 → 中 → 大)。</summary>
    public CyclingOption<double> DeskLyricsSize { get; }

    /// <summary>进设置页时重读键面。</summary>
    public void Refresh()
    {
        PlayMode.Refresh();
        DeskLyrics.Refresh();
        DeskLyricsLock.Refresh();
        DeskLyricsSize.Refresh();
        Raise(nameof(PlaybackCacheHint));
    }

    private string LyricsSizeLabel(double size) => size switch
    {
        14 => Tr.R(Lang.Settings.SizeSmall),
        22 => Tr.R(Lang.Settings.SizeLarge),
        _ => Tr.R(Lang.Settings.SizeMedium),
    };

    // 播放条上的键改的是同一个播放中心:哪一项变了就刷哪一项的键面。
    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NowPlayingViewModel.Mode):
                PlayMode.Refresh();
                break;
            case nameof(NowPlayingViewModel.ShowDeskLyrics):
                DeskLyrics.Refresh();
                break;
            case nameof(NowPlayingViewModel.DeskLyricsLocked):
                DeskLyricsLock.Refresh();
                break;
            case nameof(NowPlayingViewModel.DeskLyricsFontSize):
                DeskLyricsSize.Refresh();
                break;
        }
    }

    public void Dispose() => _player.PropertyChanged -= OnPlayerChanged;
}
