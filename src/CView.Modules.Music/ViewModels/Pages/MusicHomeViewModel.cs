using System.Collections.ObjectModel;
using CView.Infrastructure.Music;
using CView.Modules.Music.Domain.Favorites;
using CView.Modules.Music.Domain.Library;
using CView.Modules.Music.ViewModels.Contracts;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Player;
using CView.Modules.Music.ViewModels.Rows.Cards;
using CView.Modules.Music.ViewModels.Rows;
using CodeWF.Toolkit.EventBus;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Pages;

/// <summary>
/// 音乐馆(首页):Hero(精选唱盘 + 随机播放/搜索)、为你精选专辑、最近在听。
/// 只认数据库与一个共用的曲库统计;起播与换页发总线事件,由门面编排。
/// 「最近在听」的曲目列表是本页自己拥有的子对象(随本页一起销毁、解除订阅)。
/// </summary>
public sealed partial class MusicHomeViewModel : ObservableObject, IMusicPage, IDisposable
{
    private readonly ITrackLibrary _library;
    private readonly MusicLibraryRoot _root;
    private readonly IEventBus _eventBus;

    public MusicHomeViewModel(ITrackLibrary library, MusicLibraryRoot root, MusicLibraryStats stats,
        IMusicFavorites favorites, IMusicCardActions cards, IEventBus eventBus)
    {
        _library = library;
        _root = root;
        Stats = stats;
        Cards = cards;
        Recent = new MusicTrackListViewModel(root, eventBus, favorites);
        _eventBus = eventBus;
    }

    public void Dispose() => Recent.Dispose();

    public bool Matches(string category) => category == MusicPageState.Home;

    public MusicLibraryStats Stats { get; }

    /// <summary>精选专辑卡点击进详情。</summary>
    public IMusicCardActions Cards { get; }

    /// <summary>「最近在听」的曲目列表(最多 6 首;首页的行不带库动作菜单)。</summary>
    public MusicTrackListViewModel Recent { get; }

    /// <summary>快速进入四卡(每次装载按当前语言重建)。</summary>
    public ObservableCollection<QuickLink> QuickLinks { get; } = [];

    /// <summary>为你精选(专辑按曲目数降序取前 5;悬停播放键整张入队)。</summary>
    public ObservableCollection<AlbumCardViewModel> Albums { get; } = [];

    private AlbumCardViewModel? _featureAlbum;

    /// <summary>Hero 右侧「EDITOR'S PICK」唱盘专辑(最近在听那首所在的专辑优先;空库 null)。</summary>
    public AlbumCardViewModel? FeatureAlbum
    {
        get => _featureAlbum;
        private set => SetProperty(ref _featureAlbum, value);
    }

    /// <summary>首页空态(整库无曲目)。</summary>
    public bool IsEmpty => Stats.Tracks == 0;

    /// <summary>装首页:统计、最近在听、精选专辑、Hero 唱盘。</summary>
    public void Load(string category)
    {
        Stats.Refresh();
        var recent = _library.RecentlyPlayed(6);
        Recent.Fill(recent);
        Albums.Clear();
        foreach (var album in _library.Albums().OrderByDescending(a => a.Tracks).Take(5))
        {
            Albums.Add(AlbumCardViewModel.From(album));
        }

        QuickLinks.Clear();
        foreach (var link in QuickLink.Standard())
        {
            QuickLinks.Add(link);
        }

        var recentKey = recent.Count > 0 ? recent[0].AlbumKey : null;
        FeatureAlbum = Albums.FirstOrDefault(a => a.Key == recentKey) ?? Albums.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>整库随机播放(Hero 主键):全部曲目洗牌入队从头起播,随机一首计一次播放。</summary>
    [RelayCommand]
    private void ShuffleAll()
    {
        var tracks = _library.All();
        if (tracks.Count == 0)
        {
            return;
        }

        var items = MusicQueueItems.FromTracks(_root, tracks).ToList();
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }

        _eventBus.Publish(new MusicPlayRequestedEvent(items, 0,
            Tr.R(Lang.Home.ShuffleStarted), tracks[Random.Shared.Next(tracks.Count)].FilePath));
    }

    /// <summary>精选专辑悬停播放:整张入队。</summary>
    [RelayCommand]
    private void PlayAlbum(AlbumCardViewModel? album)
    {
        if (album is not null && _library.InAlbum(album.Key) is { Count: > 0 } tracks)
        {
            _eventBus.Publish(new MusicPlayRequestedEvent(MusicQueueItems.FromTracks(_root, tracks), 0,
                Tr.F(Lang.Status.PlayingFormat, album.Album, album.Artist), tracks[0].FilePath));
        }
    }

    /// <summary>Hero「⌕ 搜索音乐」:进在线搜歌页。</summary>
    [RelayCommand]
    private void SearchMusic() => Navigate(MusicPageState.Search);

    /// <summary>快速进入卡片 / 「查看全部」:按稳定键换页。</summary>
    [RelayCommand]
    private void Navigate(string? key)
    {
        if (key is not null)
        {
            _eventBus.Publish(new MusicNavigationRequestedEvent(key));
        }
    }
}
