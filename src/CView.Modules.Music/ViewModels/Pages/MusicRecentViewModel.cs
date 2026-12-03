using System.Collections.ObjectModel;
using CView.Infrastructure.Music;
using CView.Modules.Music.Domain.Library;
using CView.Modules.Music.ViewModels.Contracts;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Rows;
using CodeWF.Toolkit.EventBus;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Pages;

/// <summary>
/// 最近播放页的页级状态:排序档(策略)、近 7 天摘要、可展开的播放明细(M111)。
/// 曲目行是本页自己的列表——排序一变就发重载事件,由门面按新顺序重装。
/// </summary>
public sealed partial class MusicRecentViewModel : ObservableObject, IMusicPage, IDisposable
{
    private readonly ITrackLibrary _library;
    private readonly IEventBus _eventBus;

    public MusicRecentViewModel(ITrackLibrary library, Func<MusicTrackListViewModel> trackLists, IEventBus eventBus)
    {
        _library = library;
        Tracks = trackLists();
        _eventBus = eventBus;
    }

    /// <summary>解除曲目行列表的总线订阅(容器销毁这棵对象图时调用)。</summary>
    public void Dispose() => Tracks.Dispose();

    /// <summary>排序档数(原型「⌁ 排序」键循环切换)。</summary>
    public const int SortCount = 3;

    /// <summary>最多列出多少首最近播放(与库层默认口径一致)。</summary>
    private const int HistoryLimit = 200;

    private int _sort;

    /// <summary>排序档:0 按最近播放时间 ↓ / 1 按播放次数 ↓ / 2 按歌名。</summary>
    public int Sort
    {
        get => _sort;
        set
        {
            if (SetProperty(ref _sort, value))
            {
                OnPropertyChanged(nameof(SortLabel));
                _eventBus.Publish(new MusicReloadRequestedEvent());
            }
        }
    }

    /// <summary>排序键文案(随档位变)。</summary>
    public string SortLabel => Sort switch
    {
        1 => Tr.R(Lang.Recent.SortByPlays),
        2 => Tr.R(Lang.Recent.SortByTitle),
        _ => Tr.R(Lang.Recent.SortByRecent),
    };

    public bool Matches(string category) => category == MusicPageState.Recent;

    /// <summary>本页的曲目行(本页自己的列表)。</summary>
    public MusicTrackListViewModel Tracks { get; }

    [RelayCommand]
    private void CycleSort() => Sort = (Sort + 1) % SortCount;

    /// <summary>按当前排序档排一批最近播放的曲目(策略:时间 / 次数 / 歌名)。</summary>
    public IReadOnlyList<MusicTrack> SortTracks(IReadOnlyList<MusicTrack> tracks) => Sort switch
    {
        1 => tracks.OrderByDescending(t => t.PlayCount).ThenByDescending(t => t.LastPlayedAt).ToList(),
        2 => tracks.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList(),
        _ => tracks,
    };

    /// <summary>页头摘要:近 7 天播放次数与去重曲目数(M105 数据面首用;没播过为空)。</summary>
    public string Summary
    {
        get
        {
            var plays = _library.CountPlays(7);
            return plays == 0 ? string.Empty : Tr.F(Lang.Summary.RecentSummaryFormat, plays, TrackCount);
        }
    }

    private int _trackCount;

    /// <summary>摘要里的去重曲目数(装完曲目行后回填)。</summary>
    public int TrackCount
    {
        get => _trackCount;
        private set
        {
            if (SetProperty(ref _trackCount, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    /// <summary>装最近播放:按当前排序档填本页的曲目行;离开重进明细收起(M111)。</summary>
    public void Load(string category)
    {
        Tracks.Fill(SortTracks(_library.RecentlyPlayed(HistoryLimit)));
        TrackCount = Tracks.Rows.Count;
        CollapseHistory();
        _eventBus.Publish(new MusicStatusEvent(
            Tr.F(Lang.Status.ListFormat, Tr.R(Lang.Category.RecentlyPlayed), TrackCount), notify: false));
    }

    /// <summary>近 7 天播放明细(展开时装载)。</summary>
    public ObservableCollection<HistoryDetailRow> HistoryDetails { get; } = [];

    /// <summary>明细展开态(默认收起;离开页面重进也收起)。</summary>
    [ObservableProperty]
    public partial bool ShowHistoryDetails { get; set; }

    /// <summary>展开/收起明细(展开时从 play_history 取数并映射曲目行)。</summary>
    [RelayCommand]
    private void ToggleHistoryDetails()
    {
        ShowHistoryDetails = !ShowHistoryDetails;
        if (!ShowHistoryDetails)
        {
            return;
        }

        var metas = _library.All().ToDictionary(t => t.FilePath, t => (t.Title, t.Artist));
        HistoryDetails.Clear();
        foreach (var (filePath, playedAt) in _library.PlayHistory(7, 200))
        {
            var (title, artist) = metas.TryGetValue(filePath, out var meta)
                ? meta
                : (Path.GetFileNameWithoutExtension(filePath), string.Empty);
            HistoryDetails.Add(new HistoryDetailRow(
                MusicTrackRowViewModel.FormatLastPlayed(playedAt), title, artist));
        }
    }

    /// <summary>离开页面时收起明细(重进默认收起)。</summary>
    public void CollapseHistory() => ShowHistoryDetails = false;
}
