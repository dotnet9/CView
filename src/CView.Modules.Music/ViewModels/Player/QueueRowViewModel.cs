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

    /// <summary>正在播放的行(行尾显「正在播放」替代移除键;宿主随 CurrentIndex 同步)。</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>类型徽标(原型 .qk,紧跟序号):本地 ♪ / 在线 ☁ / 电台 ◉。</summary>
    public string KindGlyph => Item.Kind switch
    {
        NowPlayingKinds.Station => "◉",
        NowPlayingKinds.Online => "☁",
        _ => "♪",
    };

    /// <summary>类型徽标的说明(悬停提示):本地 / 在线 / 电台。</summary>
    public string KindLabel => Tr.R(Item.Kind switch
    {
        NowPlayingKinds.Station => Lang.Player.KindStation,
        NowPlayingKinds.Online => Lang.Player.KindOnline,
        _ => Lang.Player.KindLocal,
    });

    /// <summary>当前行文案(原型 queue-item 的「正在播放」标签)。</summary>
    public string CurrentLabel => Tr.R(Lang.Player.NowPlayingLabel);

    [RelayCommand]
    private void Remove() => _remove(this);
}
