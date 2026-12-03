using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Player;

/// <summary>播放队列行(包 NowPlayingItem;移除命令回调宿主按即时索引删)。</summary>
public sealed partial class QueueRowViewModel : ObservableObject
{
    public QueueRowViewModel(NowPlayingItem item, Action<QueueRowViewModel> remove)
    {
        Item = item;
        _remove = remove;
    }

    /// <summary>在线条目起播时补全详情(封面 URL/歌词)后回写队列,播放页立即呈现。</summary>
    public void Enrich(NowPlayingItem enriched) => Item = enriched;

    public NowPlayingItem Item { get; private set; }

    private readonly Action<QueueRowViewModel> _remove;

    public string Title => Item.Title;
    public string Artist => Item.Artist;

    /// <summary>队列位次两位序号(原型 queue-item 首列「01」)。</summary>
    [ObservableProperty]
    public partial string Number { get; set; } = string.Empty;

    /// <summary>正在播放的行(显「正在播放」替代移除键;宿主随 CurrentIndex 同步)。</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>类型徽标:电台 Radio / 在线 Globe / 本地 Music(QQ 音乐式弱化小图标,视图经转换器渲染)。</summary>
    public string KindIcon => Item.Kind switch
    {
        NowPlayingKinds.Station => "Radio",
        NowPlayingKinds.Online => "Globe",
        _ => "Music2",
    };

    /// <summary>当前行文案(原型 queue-item 的「正在播放」标签)。</summary>
    public string CurrentLabel => Tr.R(Lang.Player.NowPlayingLabel);

    [RelayCommand]
    private void Remove() => _remove(this);
}
