using System.Collections.ObjectModel;
using CView.Infrastructure.Messaging;
using CView.Infrastructure.Music;
using CView.Modules.Music.Domain.Radio;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.ViewModels.Contracts;
using CView.Modules.Music.Domain.Events;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Player;
using CView.Modules.Music.ViewModels.Rows;
using CodeWF.Toolkit.EventBus;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Radio;

/// <summary>
/// 在线电台页:站点墙(按来源范围/分组/站名过滤)、源芯片、分组芯片。
/// 源本身的增删与状态在 <see cref="MusicSourceListViewModel" />;这里只管「看哪些站」和「点了播哪个」。
/// 点播发总线的起播事件;点到搜歌源发换页事件;自己订阅换歌事件点亮当前电台卡。
/// </summary>
public sealed partial class MusicRadioViewModel : ObservableObject, IMusicPage, IDisposable
{
    private readonly IStationDirectory _directory;
    private readonly MusicSourceListViewModel _sources;
    private readonly IEventBus _eventBus;
    private readonly EventBusSubscriptions _subscriptions;

    public MusicRadioViewModel(IStationDirectory directory, MusicSourceListViewModel sources, IEventBus eventBus)
    {
        _directory = directory;
        _sources = sources;
        _eventBus = eventBus;
        _subscriptions = new EventBusSubscriptions(eventBus);
        _subscriptions.Add<NowPlayingChangedEvent>(e => Highlight(e.Item));
    }

    public bool Matches(string category) => category == MusicPageState.Radio;

    /// <summary>装站点墙(站清单在库;可达性探测后台自行进行)。</summary>
    public void Load(string category) => _ = ReloadAsync();

    /// <summary>解除总线订阅(容器销毁这棵对象图时调用)。</summary>
    public void Dispose() => _subscriptions.Dispose();

    /// <summary>源清单(「我的电台源」区绑定它的站点源行;增删/重拉经它)。</summary>
    public MusicSourceListViewModel Sources => _sources;

    /// <summary>电台页站点卡(当前来源范围/分组/过滤词下的结果)。</summary>
    public ObservableCollection<MusicStationRowViewModel> Stations { get; } = [];

    /// <summary>源芯片(全部来源 + 各站点源)。</summary>
    public ObservableCollection<CategoryChipViewModel> SourceChips { get; } = [];

    /// <summary>分组芯片(选中站点源后出现:全部 + 该源分组)。</summary>
    public ObservableCollection<CategoryChipViewModel> GroupChips { get; } = [];

    // —— 来源范围与分组 ——

    private MusicSourceRowViewModel? _selectedSource;

    /// <summary>当前选中的站点源(空 = 全部来源聚合)。</summary>
    public MusicSourceRowViewModel? SelectedSource
    {
        get => _selectedSource;
        private set => SelectSourceCore(value);
    }

    private string? _groupFilter;

    /// <summary>当前分组过滤(选中站点源后按归一化组名过滤;null = 该源全部站点)。</summary>
    public string? GroupFilter
    {
        get => _groupFilter;
        set
        {
            if (_groupFilter == value)
            {
                return;
            }

            _groupFilter = value;
            OnPropertyChanged(nameof(GroupFilter));
            OnPropertyChanged(nameof(RadioTitle));
            SyncGroupChipSelection();
        }
    }

    /// <summary>电台浏览范围名三态:全部来源 / 源名 / 源名 · 分组。</summary>
    public string RadioTitle
    {
        get
        {
            var baseName = SelectedSource?.Source.Name;
            if (string.IsNullOrEmpty(baseName))
            {
                return Tr.R(Lang.Sidebar.AllStations);
            }

            return GroupFilter is { } group ? $"{baseName} · {group}" : baseName;
        }
    }

    /// <summary>分组芯片行可见性(选中站点源且该源有分组才出)。</summary>
    public bool HasGroupChips => SelectedSource is not null && GroupChips.Count > 0;

    /// <summary>组名归一化:iptv-org 等源组名是分号串("Entertainment;Music"),取首段作展示与过滤键。</summary>
    public static string NormalizeGroupKey(string? group)
    {
        if (string.IsNullOrWhiteSpace(group))
        {
            return "未分组";
        }

        var first = group.Split(';')[0].Trim();
        return first.Length == 0 ? "未分组" : first;
    }

    // —— 站名过滤(原型 radio-toolbar) ——

    /// <summary>站名/分组过滤词(与顶栏搜索互不相干;逐字过滤,清空恢复全部)。</summary>
    [ObservableProperty]
    public partial string StationFilter { get; set; } = string.Empty;

    partial void OnStationFilterChanged(string value) => _ = ReloadAsync();

    // —— 装载 ——

    /// <summary>按当前范围/分组/过滤词装站点墙,并同步源芯片与选中态。</summary>
    public Task ReloadAsync()
    {
        Stations.Clear();
        var filter = StationFilter.Trim();
        var allStations = _directory.Stations();
        var sourceNames = _directory.Sources().ToDictionary(s => s.Id, s => s.Name);
        var selectedId = _selectedSource?.Source.Id;
        _sources.ReloadRows();
        // 选中的源已被删:先回落全部来源,再按范围装墙(否则会按一个不存在的源过滤出空墙)。
        if (selectedId is { } gone && _sources.StationRows.All(r => r.Source.Id != gone))
        {
            SelectSourceCore(null, clearGroupFilter: false);
            selectedId = null;
        }

        foreach (var station in allStations.Where(s => (selectedId is null || s.SourceId == selectedId)
                && (GroupFilter is null || NormalizeGroupKey(s.Group) == GroupFilter)
                && (filter.Length == 0
                    || s.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                    || s.Group.Contains(filter, StringComparison.OrdinalIgnoreCase))))
        {
            Stations.Add(StationRow(station, sourceNames.GetValueOrDefault(station.SourceId, string.Empty)));
        }

        // 源芯片行就是电台页的换源入口。
        SourceChips.Clear();
        SourceChips.Add(new CategoryChipViewModel("all", Tr.R(Lang.Sidebar.AllStations)) { Command = SelectSourceChipCommand });
        foreach (var row in _sources.StationRows)
        {
            SourceChips.Add(new CategoryChipViewModel(row.Source.Id.ToString(), row.Source.Name) { Command = SelectSourceChipCommand });
        }

        SyncSourceChipSelection();

        // 源行对象可能刚被源清单重建替换:按 id 找回选中(源已删则回落全部来源),组过滤保留。
        var selected = _sources.StationRows.FirstOrDefault(s => s.Source.Id == selectedId);
        if (!ReferenceEquals(_selectedSource, selected))
        {
            SelectSourceCore(selected, clearGroupFilter: false);
        }
        else
        {
            SyncSourceSelection();
        }

        RebuildGroupChips();
        OnPropertyChanged(nameof(RadioTitle));

        // 「我的电台源」状态行:没探测过的源后台探一次。
        _sources.ProbeUnknown(_sources.StationRows.Select(r => r.Source));
        Post(Tr.F(Lang.Status.RadioFormat, Stations.Count, SourceChips.Count - 1), notify: false);
        return Task.CompletedTask;
    }

    private MusicStationRowViewModel StationRow(MusicStation station, string sourceName)
    {
        var row = new MusicStationRowViewModel(station, r => PlayStation(r.Station), r => ToggleFavorite(r));
        row.SourceName = sourceName;
        return row;
    }

    private void PlayStation(MusicStation station)
    {
        _eventBus.Publish(new MusicPlayRequestedEvent(
            [new NowPlayingItem(station.Name, Kind: NowPlayingKinds.Station, PlayTarget: station.Url)], 0,
            Tr.F(Lang.Status.PlayingFormat, station.Name, station.Group)));
    }

    private bool ToggleFavorite(MusicStationRowViewModel row)
    {
        var now = _directory.SetFavorite(row.Station.Id, !row.Station.Favorite);
        row.Station = row.Station with { Favorite = now };
        row.RefreshFavorite();
        _eventBus.Publish(new StationFavoriteChangedEvent(row.Station.Id, now)); // 侧栏「收藏电台」分区随之增删
        return now;
    }

    /// <summary>侧栏「收藏电台」点击即播。</summary>
    public void PlayStationById(long stationId)
    {
        if (_directory.Stations().FirstOrDefault(st => st.Id == stationId) is { } station)
        {
            PlayStation(station);
        }
    }

    /// <summary>连播换歌/手动切歌时点亮当前电台卡。</summary>
    public void Highlight(NowPlayingItem? current)
    {
        foreach (var row in Stations)
        {
            row.IsCurrent = current is { Kind: NowPlayingKinds.Station }
                && row.Station.Url == current.PlayTarget;
        }
    }

    // —— 换源 ——

    /// <summary>源芯片点击:全部来源 = 清选中看聚合;其余按 id 选中该源(组过滤清零)。</summary>
    [RelayCommand]
    private async Task SelectSourceChip(string? key)
    {
        if (string.IsNullOrEmpty(key) || key == "all")
        {
            await ClearSourceSelectionAsync();
            return;
        }

        if (long.TryParse(key, out var id))
        {
            SelectSourceById(id);
            GroupFilter = null;
            await ReloadAsync();
        }
    }

    /// <summary>「我的电台源」行点击:把站点墙范围切到该源。</summary>
    [RelayCommand]
    private async Task SelectSourceRow(MusicSourceRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        if (row.IsSearchKind)
        {
            _eventBus.Publish(new MusicOpenSearchSourceEvent(row.Source.Id));
            return;
        }

        SelectedSource = row;
        GroupFilter = null;
        await ReloadAsync();
    }

    /// <summary>回「全部来源」:清除源选中与分组过滤,站点墙重装为全源聚合。</summary>
    public Task ClearSourceSelectionAsync()
    {
        SelectSourceCore(null);
        return ReloadAsync();
    }

    private void SelectSourceCore(MusicSourceRowViewModel? value, bool clearGroupFilter = true)
    {
        if (ReferenceEquals(_selectedSource, value))
        {
            return;
        }

        _selectedSource = value;
        if (clearGroupFilter)
        {
            GroupFilter = null; // 换源默认看全部。
        }

        OnPropertyChanged(nameof(SelectedSource));
        OnPropertyChanged(nameof(RadioTitle));
        OnPropertyChanged(nameof(HasGroupChips));
        SyncSourceSelection();
        SyncSourceChipSelection();
    }

    private void SelectSourceById(long id)
    {
        var row = _sources.StationRows.FirstOrDefault(s => s.Source.Id == id);
        if (row is not null)
        {
            SelectedSource = row;
        }
    }

    /// <summary>
    /// 把站点墙范围切到某源:搜歌源 → 请门面转搜歌页;站点源 → 本页选中该源(组过滤清除)。
    /// 跨页导航由门面负责先切到电台页再调这里。
    /// </summary>
    public void OpenSourceById(long id)
    {
        if (_directory.Sources().FirstOrDefault(s => s.Id == id) is not { } source)
        {
            return;
        }

        if (MusicSourceKinds.IsSearchKind(source.Kind))
        {
            _eventBus.Publish(new MusicOpenSearchSourceEvent(id));
            return;
        }

        SelectSourceById(id);
        GroupFilter = null;
        _ = ReloadAsync();
    }

    /// <summary>选中站点源 + 按组过滤站点墙(分组直达入口)。</summary>
    public void OpenSourceGroup(long id, string group)
    {
        // 组过滤在选中之后应用:换源会清组过滤,顺序敏感。
        if (SelectedSource?.Source.Id != id)
        {
            SelectSourceById(id);
        }

        GroupFilter = group;
        _ = ReloadAsync();
    }

    private void SyncSourceSelection()
    {
        var id = _selectedSource?.Source.Id ?? 0;
        foreach (var row in _sources.StationRows)
        {
            row.RefreshSelection(id);
        }
    }

    private void SyncSourceChipSelection()
    {
        var id = _selectedSource?.Source.Id.ToString();
        foreach (var chip in SourceChips)
        {
            chip.IsCurrent = chip.Key == "all" ? id is null : chip.Key == id;
        }
    }

    // —— 分组 ——

    /// <summary>分组芯片点击:按归一化组键过滤站点(null/空 = 该源全部)。</summary>
    [RelayCommand]
    private async Task ApplyGroupFilter(string? key)
    {
        GroupFilter = string.IsNullOrEmpty(key) || key == "all" ? null : key;
        SyncGroupChipSelection();
        await ReloadAsync();
    }

    private void SyncGroupChipSelection()
    {
        foreach (var chip in GroupChips)
        {
            chip.IsCurrent = chip.Key == "all"
                ? GroupFilter is null
                : chip.Key == GroupFilter;
        }
    }

    /// <summary>「未分组」键走资源翻译,其余组名原样(键稳定与显示解耦)。</summary>
    private static string GroupLabel(string key) =>
        key == "未分组" ? Tr.R(Lang.Category.Ungrouped) : key;

    /// <summary>选中源变化后重建分组芯片(该源站点按归一化组聚合,组数上限 40,站点数降序)。</summary>
    private void RebuildGroupChips()
    {
        GroupChips.Clear();
        var sourceId = _selectedSource?.Source.Id;
        if (sourceId is null)
        {
            OnPropertyChanged(nameof(HasGroupChips));
            return;
        }

        GroupChips.Add(new CategoryChipViewModel("all", Tr.R(Lang.Category.All)) { Command = ApplyGroupFilterCommand });
        foreach (var group in _directory.Stations()
            .Where(s => s.SourceId == sourceId)
            .GroupBy(s => NormalizeGroupKey(s.Group))
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Take(40))
        {
            GroupChips.Add(new CategoryChipViewModel(group.Key, GroupLabel(group.Key)) { Command = ApplyGroupFilterCommand });
        }

        SyncGroupChipSelection();
        OnPropertyChanged(nameof(HasGroupChips));
    }

    /// <summary>「搜索电台」键(过滤已随输入逐字生效,这里只是给习惯点按钮的人一个确认)。</summary>
    [RelayCommand]
    private Task SearchStations() => ReloadAsync();

    private void Post(string text, bool notify = true) =>
        _eventBus.Publish(new MusicStatusEvent(text, notify));
}
