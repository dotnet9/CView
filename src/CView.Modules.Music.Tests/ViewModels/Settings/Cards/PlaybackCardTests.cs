using CView.Modules.Music.Domain.Playback;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Settings.Cards;
using Xunit;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Tests.ViewModels.Settings.Cards;

/// <summary>设置页「播放」卡:四颗键都读写播放中心——与播放条同一状态源,谁改了另一边都跟。</summary>
public sealed class PlaybackCardTests : IDisposable
{
    private readonly MusicTestLibrary _library = new();

    [Fact]
    public void PlayMode_CyclesLoopOneLoopShuffle_AndWritesToThePlayer()
    {
        var card = new PlaybackCard(_library.NowPlaying);
        Assert.Equal(Tr.R(Lang.Player.ModeLoop), card.PlayMode.Label);

        card.PlayMode.CycleCommand.Execute(null);
        Assert.Equal(MusicPlayMode.OneLoop, _library.NowPlaying.Mode);
        Assert.Equal(Tr.R(Lang.Player.ModeOneLoop), card.PlayMode.Label);

        card.PlayMode.CycleCommand.Execute(null);
        Assert.Equal(Tr.R(Lang.Player.ModeShuffle), card.PlayMode.Label);

        card.PlayMode.CycleCommand.Execute(null);

        Assert.Equal(MusicPlayMode.Loop, card.PlayMode.Value); // 末档回头
    }

    [Fact]
    public void PlayMode_FollowsTheKeyOnThePlayerBar()
    {
        var card = new PlaybackCard(_library.NowPlaying);

        _library.NowPlaying.CycleModeCommand.Execute(null); // 播放条上那颗模式键

        Assert.Equal(MusicPlayMode.OneLoop, card.PlayMode.Value);
        Assert.Equal(Tr.R(Lang.Player.ModeOneLoop), card.PlayMode.Label);
    }

    [Fact]
    public void DeskLyrics_TogglesTheSameSwitchAsTheBar()
    {
        var card = new PlaybackCard(_library.NowPlaying);
        Assert.Equal(Tr.R(Lang.Settings.DeskLyricsOff), card.DeskLyrics.Label);

        card.DeskLyrics.CycleCommand.Execute(null);

        Assert.True(_library.NowPlaying.ShowDeskLyrics);
        Assert.Equal(Tr.R(Lang.Settings.DeskLyricsOn), card.DeskLyrics.Label);

        _library.NowPlaying.ToggleDeskLyricsCommand.Execute(null); // 播放条上的「词」键

        Assert.Equal(Tr.R(Lang.Settings.DeskLyricsOff), card.DeskLyrics.Label);
    }

    [Fact]
    public void DeskLyricsLock_Toggles()
    {
        var card = new PlaybackCard(_library.NowPlaying);

        card.DeskLyricsLock.CycleCommand.Execute(null);

        Assert.True(_library.NowPlaying.DeskLyricsLocked);
        Assert.Equal(Tr.R(Lang.Settings.DeskLyricsLocked), card.DeskLyricsLock.Label);
    }

    [Theory]
    [InlineData(14, "Localization.CView_Music.Settings.SizeSmall")]
    [InlineData(17, "Localization.CView_Music.Settings.SizeMedium")]
    [InlineData(22, "Localization.CView_Music.Settings.SizeLarge")]
    public void DeskLyricsSize_ShowsTheCurrentTier(int size, string expectedKey)
    {
        _library.NowPlaying.DeskLyricsFontSize = size;

        var label = new PlaybackCard(_library.NowPlaying).DeskLyricsSize.Label;

        Assert.Equal(Tr.R(expectedKey), label);
    }

    [Fact]
    public void DeskLyricsSize_CyclesSmallMediumLarge()
    {
        var card = new PlaybackCard(_library.NowPlaying);
        var player = _library.NowPlaying;
        Assert.Equal(17, player.DeskLyricsFontSize); // 缺省中号

        card.DeskLyricsSize.CycleCommand.Execute(null);
        Assert.Equal(22, player.DeskLyricsFontSize);
        card.DeskLyricsSize.CycleCommand.Execute(null);
        Assert.Equal(14, player.DeskLyricsFontSize);
        card.DeskLyricsSize.CycleCommand.Execute(null);

        Assert.Equal(17, player.DeskLyricsFontSize);
    }

    public void Dispose() => _library.Dispose();
}
