using CView.Infrastructure.Music;
using CView.Modules.Music.Infrastructure.Sources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Radio;

/// <summary>
/// 源行(电台页「我的电台源」与设置页「在线音源」共用同一批行对象,状态变化两处同步)。
/// 行只承载展示态与重拉命令;拉取/探测由拥有它的 <see cref="MusicSourceListViewModel" /> 做。
/// </summary>
public sealed partial class MusicSourceRowViewModel : ObservableObject
{
    public MusicSourceRowViewModel(MusicSource source, Func<MusicSourceRowViewModel, Task>? repull = null,
        int stationCount = 0)
    {
        Source = source;
        _repull = repull;
        _stationCount = stationCount;
    }

    private readonly Func<MusicSourceRowViewModel, Task>? _repull;

    public MusicSource Source { get; }

    public string Name => Source.Name;

    /// <summary>是否搜歌源(GD/自建 API):电台页不列,搜歌页经来源芯片可达。</summary>
    public bool IsSearchKind => MusicSourceKinds.IsSearchKind(Source.Kind);

    /// <summary>源类型说明(原型 .source-row small 的类型段;电台 M3U / 电台检索 / GD 搜歌 / 自建 API 搜歌)。</summary>
    public string KindLabel => Source.Kind switch
    {
        MusicSourceKinds.RadioBrowser => Tr.R(Lang.Sidebar.KindRadioBrowser),
        MusicSourceKinds.GdMusic => Tr.R(Lang.Sidebar.KindGdMusic),
        MusicSourceKinds.MusicApi => Tr.R(Lang.Sidebar.KindMusicApi),
        _ => Tr.R(Lang.Sidebar.KindM3u),
    };

    private int _stationCount;

    /// <summary>该源已入库的站点数(电台源显示;搜歌源为 0)。</summary>
    public int StationCount
    {
        get => _stationCount;
        set
        {
            if (SetProperty(ref _stationCount, value))
            {
                OnPropertyChanged(nameof(Description));
            }
        }
    }

    /// <summary>源说明行:「类型 · N 个站点」或「类型」(搜歌源)。</summary>
    public string Description => IsSearchKind
        ? KindLabel
        : Tr.F(Lang.Sidebar.SourceStationsFormat, KindLabel, StationCount);

    private MusicSourceStatus _status;

    /// <summary>在线状态(原型「已连接 / 上次拉取失败 + 重拉」;探测与拉取结果共用)。</summary>
    public MusicSourceStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(ShowRepull));
                OnPropertyChanged(nameof(ShowStatus));
                OnPropertyChanged(nameof(IsOnline));
            }
        }
    }

    /// <summary>状态文案(未知/探测中不显文字,只显灰点)。</summary>
    public string StatusText => Status switch
    {
        MusicSourceStatus.Online => Tr.R(Lang.Sidebar.SourceConnected),
        MusicSourceStatus.Failed => Tr.R(Lang.Sidebar.SourceFailed),
        _ => string.Empty,
    };

    /// <summary>状态文字可见(已连接/失败才有)。</summary>
    public bool ShowStatus => StatusText.Length > 0;

    /// <summary>失败源出「重拉」键(原型 .source-action)。</summary>
    public bool ShowRepull => Status == MusicSourceStatus.Failed;

    /// <summary>已知可达的状态点才点亮,其余压灰。</summary>
    public bool IsOnline => Status == MusicSourceStatus.Online;

    private long _currentSelectedId;

    /// <summary>选中态(电台页源行)。</summary>
    public bool IsSelected => Source.Id == _currentSelectedId;

    /// <summary>拥有它的源清单通知当前选中源已变,刷新选中高亮。</summary>
    public void RefreshSelection(long selectedId)
    {
        _currentSelectedId = selectedId;
        OnPropertyChanged(nameof(IsSelected));
    }

    /// <summary>重拉本源(站点源拉清单;结果回写状态)。失败态才显示这把键。</summary>
    [RelayCommand]
    private async Task Repull()
    {
        if (_repull is { } repull)
        {
            await repull(this);
        }
    }
}
