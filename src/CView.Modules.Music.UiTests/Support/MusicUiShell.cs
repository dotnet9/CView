using System.ComponentModel;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels;
using CView.Modules.Music.ViewModels.Shell;
using CView.Modules.Music.ViewModels.Player;

namespace CView.Modules.Music.UiTests.Support;

/// <summary>
/// 测试壳的数据面:内容顶栏 + 页面区 + 播放页,与产品壳同一个走法——
/// 面包屑与「播放页占位」都取自真实的 <see cref="ShellContentState" />(产品外壳 VM 也只是把它的结果转发成通知)。
/// </summary>
public sealed class MusicUiShell : INotifyPropertyChanged
{
    private readonly ShellContentState _content = new();

    public MusicUiShell(MusicTestLibrary library)
    {
        MusicModule = library.Module;
        NowPlaying = library.NowPlaying;
        _content.SetPlayer(NowPlaying);
        _content.SetMusicPage(MusicModule.Page);
        _content.Changed += (_, _) =>
        {
            Raise(nameof(Crumb));
            Raise(nameof(ShowPlayerPage));
            Raise(nameof(ShowMusicPage));
        };
    }

    public MusicViewModel MusicModule { get; }

    public NowPlayingViewModel NowPlaying { get; }

    public string Crumb => _content.Crumb;

    public bool ShowPlayerPage => _content.IsPlayerPage;

    public bool ShowMusicPage => !ShowPlayerPage;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
