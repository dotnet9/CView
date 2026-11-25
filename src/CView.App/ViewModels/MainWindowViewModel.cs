using System.Collections.ObjectModel;
using CView.Core.Media;
using CView.Infrastructure.Data;
using CView.Infrastructure.Library;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Scanning;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>
/// 主窗口状态树:选库 → 扫描对账 → 按拍摄时间倒序分页窗口。
/// 大图库不整表拉取:每页 <see cref="PageSize" /> 条,滚近页尾再续载(窗口策略)。
/// </summary>
public partial class MainWindowViewModel : ObservableObject
{
    private const int PageSize = 300;

    private readonly ILibrarySessionFactory _sessionFactory;
    private readonly Func<VideoPlayerSession> _playerFactory;
    private readonly SettingsStore _settings;
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    private ILibrarySession? _session;
    private int _offset;
    private long _totalVisible;
    private bool _reachedEnd;

    // 排序/筛选(应用中的生效值)与待切换值。
    private PhotoSort _sort = PhotoSort.CapturedDesc;
    private AssetKind? _kindFilter;
    private bool? _favoriteFilter;
    private string _activeKeyword = string.Empty;

    public MainWindowViewModel(
        ILibrarySessionFactory sessionFactory,
        Func<VideoPlayerSession> playerFactory,
        SettingsStore settings)
    {
        _sessionFactory = sessionFactory;
        _playerFactory = playerFactory;
        _settings = settings;
    }

    public ObservableCollection<PhotoRowViewModel> Rows { get; } = new();

    /// <summary>查看会话就绪;视图据此弹出查看器窗口。</summary>
    public event EventHandler<ViewerViewModel>? ViewerReady;

    /// <summary>播放会话就绪;视频资产走这里。</summary>
    public event EventHandler<PlayerViewModel>? PlayerReady;

    /// <summary>当前图库的电视库;没开图库为 null。</summary>
    public CView.Infrastructure.TV.TVDatabase? TV => _session?.TV;

    /// <summary>当前图库的影院库;没开图库为 null。</summary>
    public CView.Infrastructure.Cinema.CinemaDatabase? Cinema => _session?.Cinema;

    /// <summary>当前图库的播放进度库;没开图库为 null。</summary>
    public CView.Infrastructure.Playback.PlaybackProgressStore? Playback => _session?.Playback;

    /// <summary>应用级设置存取(影院窗读 TMDB Key)。</summary>
    public SettingsStore Settings => _settings;

    [ObservableProperty]
    public partial string Title { get; set; } = "CView";

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "选择一个照片文件夹开始;元数据旁挂保存,不改你的照片。";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool HasLibrary { get; set; }

    [ObservableProperty]
    public partial string SortLabel { get; set; } = "排序:拍摄时间 ↓";

    [ObservableProperty]
    public partial string FilterLabel { get; set; } = "筛选:全部";

    [ObservableProperty]
    public partial string Keyword { get; set; } = string.Empty;

    public async Task OpenLibraryAsync(string photoRoot)
    {
        IsBusy = true;
        try
        {
            SwitchLibrary(photoRoot);
            await ScanAsync();
            await LoadNextPageAsync();
            _settings.Save(new AppSettings(photoRoot));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>启动时静默恢复上次图库;失败不拦启动。</summary>
    public async Task OpenLastLibraryAsync()
    {
        var last = _settings.Load().LastLibraryPath;
        if (last is not null && Directory.Exists(last))
        {
            await OpenLibraryAsync(last);
        }
    }

    public async Task RescanAsync()
    {
        if (_session is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await ScanAsync();
            ResetWindow();
            await LoadNextPageAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>滚近页尾时由视图触发续载;栅栏防抖。</summary>
    public async void LoadMore()
    {
        if (_session is null || IsBusy || _reachedEnd)
        {
            return;
        }

        await _loadGate.WaitAsync();
        try
        {
            await LoadNextPageAsync();
        }
        finally
        {
            _loadGate.Release();
        }
    }

    /// <summary>全选可见窗口里的资产(⌘/Ctrl+A)。</summary>
    public void SelectAll()
    {
        foreach (var cell in VisibleCells())
        {
            cell.IsSelected = true;
        }
    }

    public void ClearSelection()
    {
        foreach (var cell in VisibleCells())
        {
            cell.IsSelected = false;
        }
    }

    /// <summary>选中项软删除进回收站并清掉其缩略图缓存,随后重载窗口。</summary>
    public async Task DeleteSelectedAsync()
    {
        var session = _session;
        var ids = SelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => session.Store.MarkDeleted(ids));
            foreach (var id in ids)
            {
                session.Thumbnails.Evict(id);
            }

            var removed = ids.Count;
            ResetWindow();
            _totalVisible = session.Store.CountVisibleAssets();
            StatusLine = $"已删除 {removed} 张进回收站,可见 {_totalVisible} 张";
            await LoadNextPageAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private IEnumerable<PhotoCellViewModel> VisibleCells() =>
        Rows.SelectMany(row => row.Cells).Where(cell => cell is not null).Select(cell => cell!);

    private IEnumerable<string> SelectedIds() =>
        VisibleCells().Where(cell => cell.IsSelected).Select(cell => cell.Asset.Id);

    private void SwitchLibrary(string photoRoot)
    {
        ResetWindow();
        _session = _sessionFactory.Create(photoRoot);
        HasLibrary = true;
        _reachedEnd = false;
    }

    private async Task ScanAsync()
    {
        var session = _session!;
        var progress = new Progress<ScanReport>(report =>
            StatusLine = $"扫描中… 已入库 {report.Upserted} 个");
        var report = await session.Scanner.ScanAsync(session.PhotoRoot, session.Store, progress);
        _totalVisible = session.Store.CountVisibleAssets();
        StatusLine = $"扫描完成:入库 {report.Upserted},移入回收站 {report.Removed},可见 {_totalVisible} 张";
    }

    private async Task LoadNextPageAsync()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        var page = await Task.Run(() => session.Store.QueryPage(new AssetQuery(
            _offset, PageSize, _kindFilter, _favoriteFilter,
            NullIfEmpty(_activeKeyword), _sort)));
        if (page.Count == 0)
        {
            _reachedEnd = true;
            return;
        }

        foreach (var asset in page)
        {
            var cell = new PhotoCellViewModel(asset);
            AppendCell(cell);
        }

        _offset += page.Count;
    }

    private void AppendCell(PhotoCellViewModel cell)
    {
        if (Rows.Count == 0 || Rows[^1].IsFull)
        {
            Rows.Add(new PhotoRowViewModel());
        }

        var row = Rows[^1];
        row.Append(cell);
        cell.LoadThumbnail(_session!.Thumbnails);
        cell.OpenRequested += (_, _) => _ = OpenViewerAsync(cell);
    }

    /// <summary>双击单元格:视频进播放窗口,照片进查看器(序号按当前排序/筛选)。</summary>
    public async Task OpenViewerAsync(PhotoCellViewModel cell)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        if (cell.Asset.Kind == AssetKind.Video)
        {
            var filePath = Path.Combine(session.PhotoRoot, cell.Asset.Id);
            var resume = session.Playback.GetResumable(filePath)?.PositionMs ?? 0;
            PlayerReady?.Invoke(this, new PlayerViewModel(
                _playerFactory(), cell.Asset.FileName, new Uri(filePath), resume,
                (position, duration) => session.Playback.Save(filePath, position, duration)));
            return;
        }

        var index = await Task.Run(() => session.Store.GetVisibleIndex(
            cell.Asset.Id, _sort, _kindFilter, _favoriteFilter, NullIfEmpty(_activeKeyword)));
        ViewerReady?.Invoke(this, new ViewerViewModel(session, index));
    }

    /// <summary>排序循环:拍摄↓ → 拍摄↑ → 名称 A-Z → 名称 Z-A → 大→小 → 小→大。</summary>
    public async Task CycleSortAsync()
    {
        _sort = _sort switch
        {
            PhotoSort.CapturedDesc => PhotoSort.CapturedAsc,
            PhotoSort.CapturedAsc => PhotoSort.TitleAsc,
            PhotoSort.TitleAsc => PhotoSort.TitleDesc,
            PhotoSort.TitleDesc => PhotoSort.SizeDesc,
            PhotoSort.SizeDesc => PhotoSort.SizeAsc,
            _ => PhotoSort.CapturedDesc,
        };
        SortLabel = _sort switch
        {
            PhotoSort.CapturedDesc => "排序:拍摄时间 ↓",
            PhotoSort.CapturedAsc => "排序:拍摄时间 ↑",
            PhotoSort.TitleAsc => "排序:名称 A-Z",
            PhotoSort.TitleDesc => "排序:名称 Z-A",
            PhotoSort.SizeDesc => "排序:体积 大→小",
            _ => "排序:体积 小→大",
        };
        await ReloadAsync();
    }

    /// <summary>类型筛选循环:全部 → 照片 → 视频 → 全部。</summary>
    public async Task CycleFilterAsync()
    {
        _kindFilter = _kindFilter switch
        {
            null => AssetKind.Image,
            AssetKind.Image => AssetKind.Video,
            _ => null,
        };
        FilterLabel = _kindFilter switch
        {
            AssetKind.Image => "筛选:照片",
            AssetKind.Video => "筛选:视频",
            _ => "筛选:全部",
        };
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ApplyFiltersAsync() => await ReloadAsync();

    private async Task ReloadAsync()
    {
        if (_session is null)
        {
            return;
        }

        _activeKeyword = Keyword.Trim();
        ResetWindow();
        _reachedEnd = false;
        IsBusy = true;
        try
        {
            await LoadNextPageAsync();
            _totalVisible = _session.Store.CountVisibleAssets(
                _kindFilter, _favoriteFilter, NullIfEmpty(_activeKeyword));
            StatusLine = $"当前 {_totalVisible} 张";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string? NullIfEmpty(string value) =>
        value.Length == 0 ? null : value;

    private void ResetWindow()
    {
        foreach (var row in Rows)
        {
            foreach (var cell in row.Cells)
            {
                cell?.Unload();
            }
        }

        Rows.Clear();
        _offset = 0;
        _totalVisible = 0;
    }
}
