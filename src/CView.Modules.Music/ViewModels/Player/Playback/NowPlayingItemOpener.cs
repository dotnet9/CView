using CView.Infrastructure.Playback;
using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Playback.Engine;
using CView.Shell.ViewModels;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Player.Playback;

/// <summary>
/// 打开一条队列条目,产出可播的会话:在线先解析直链(带时效,连播时重新解析),本地带续播与进度落盘,电台保持直播态;
/// 尾部统一挂歌词、音量与连播钩子,再起播。
/// 测试 / 自定义打开器从构造函数注入:会话由外部造,尾部照常生效。
/// </summary>
public sealed class NowPlayingItemOpener(
    Func<VideoPlayerSession> playerFactory,
    PlaybackProgressStore playback,
    Func<NowPlayingItem, Uri, bool, Task<PlayerViewModel>>? externalOpener = null)
{
    /// <param name="nextTitle">连播提示里显示的下一首名字(不推进游标)。</param>
    /// <param name="onNext">播到尾部触发的动作(切下一首,或单曲循环时重播)。</param>
    public async Task<PlayerViewModel> OpenAsync(
        NowPlayingItem item, double volume, string nextTitle, Func<Task> onNext)
    {
        PlayerViewModel player;
        if (externalOpener is { } opener)
        {
            player = await opener(item, new Uri(item.PlayTarget), !item.IsSeekable);
        }
        else
        {
            player = await OpenRealAsync(item);
        }

        // —— 共同尾部 ——
        player.ExternalLyricsText = item.LyricsText;
        player.Volume = volume;
        if (item.IsSeekable)
        {
            // 连播挂 TickAutoNext(尾前 800ms 触发)。
            player.AttachNext(nextTitle, onNext);
        }

        player.Open(player.Source);
        return player;
    }

    /// <summary>真打开:解析地址 → 续播 / 落盘钩子 → 建会话。</summary>
    private async Task<PlayerViewModel> OpenRealAsync(NowPlayingItem item)
    {
        var target = item.PlayTarget;
        if (item.OnlineRef is { } song && item.OnlineSource is { } config)
        {
            var provider = MusicSourceProviders.Resolve(config.Kind)
                ?? throw new MusicSourceException(Tr.F(Lang.Player.UnknownSourceKindFormat, config.Kind));
            target = await provider.ResolvePlayUrlAsync(config, song);
        }

        var uri = new Uri(target);
        string? persistPath = null;
        long resume = 0;
        Action<long, long>? persist = null;
        if (item.Kind == NowPlayingKinds.Local && uri.IsFile)
        {
            persistPath = uri.LocalPath;
            resume = playback.GetResumable(persistPath)?.PositionMs ?? 0;
            persist = (position, duration) => playback.Save(persistPath, position, duration);
        }

        return await PlayerViewModel.CreateAsync(playerFactory, item.Title, uri,
            resume, persist, isLive: !item.IsSeekable, autoNext: false);
    }
}
