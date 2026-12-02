using CView.Infrastructure.Music;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Playback;
using CView.Modules.Music.ViewModels;

using Xunit;

namespace CView.Modules.Music.Tests;

public sealed class GroupFilterProbe
{
    [Fact]
    public void SetterRoundTrip()
    {
        var vm = new MusicGroupTreeTests_Peer().CreateVm();
        vm.GroupFilter = "Music";
        Assert.Equal("Music", vm.GroupFilter); // 纯 setter 往返
    }

    internal sealed class MusicGroupTreeTests_Peer
    {
        public MusicViewModel CreateVm()
        {
            var dir = Path.Combine(Path.GetTempPath(), $"cview-probe-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            var db = new MusicDatabase(Path.Combine(dir, "library.db"));
            return new MusicViewModel(db, dir, new SettingsStore(Path.Combine(dir, "s.json")),
                new NowPlayingViewModel(() => null!, new SettingsStore(Path.Combine(dir, "p.json")),
                    new PlaybackProgressStore(Path.Combine(dir, "play.db"))));
        }
    }
}
