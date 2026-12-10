using System.Collections.ObjectModel;
using CView.Core.Media;
using CView.Infrastructure.Data;
using CView.Infrastructure.Library;
using CView.Infrastructure.Interop;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Scanning;
using CView.Playback.Engine;
using CView.Playback.Ffmpeg;
using CView.Modules.Gallery.MemoryMovie;
using CView.Shell.ViewModels;
using CView.Shell.ViewModels.Ai;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;
using ShellLang = CView.Shell.Localization.Language;
using ShellTr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>
/// 图库产品外壳:网格状态/撤销重做/相簿/体检/人物/场景/端侧识别管线;
/// 壳层导航与播放管线在 <see cref="ShellViewModel"/>,模块装配在这里。
/// </summary>
public partial class GalleryAppViewModel : ShellViewModel
{
    private const int PageSize = 300;

    private readonly SemaphoreSlim _loadGate = new(1, 1);

    private int _offset;
    private long _totalVisible;
    private bool _reachedEnd;

    // 文件监听:图库根目录变动自动增量重扫(去抖在适配器内)。
    private CView.Infrastructure.Platform.IFileWatcher? _watcher;
    private int _autoRescanning;

    // 排序/筛选:生效值在每次重载时从待切换值提交。
    private PhotoSort _sort = PhotoSort.CapturedDesc;
    private AssetKind? _kindFilter;
    private bool? _favoriteFilter;
    private string _activeKeyword = string.Empty;
    private string? _activeMonth;
    private string? _activeDay;
    private long _searchFrom;
    private long _searchTo;
    private string? _activeAlbumId;
    private int? _ratingMin;
    private int? _flagFilter;
    private string? _labelFilter;
    private List<string>? _pendingSelectionIds;
    private string? _lastHeaderMonth;
    private bool _trashMode;
    private bool _hiddenMode;
    private PhotoCellViewModel? _anchor;

    // 图库级撤销/重做:删除/恢复/收藏/关键词四类操作入栈。
    private sealed record UndoEntry(string Description, Action Undo, Action Redo);
    private readonly List<UndoEntry> _undoStack = [];
    private readonly List<UndoEntry> _redoStack = [];

    public GalleryAppViewModel(
        ShellProduct product,
        ILibrarySessionFactory sessionFactory,
        Func<VideoPlayerSession> playerFactory,
        SettingsStore settings)
        : base(product, sessionFactory, playerFactory, settings)
    {
    }

    /// <summary>CViewer 工具箱:只暴露图库模块。</summary>
    /// <summary>产品配置的 AI 欢迎案例(product.json 的 welcomeCases);未配置返回 null 走默认集。</summary>
    public IReadOnlyList<WelcomeCaseViewModel>? ProductWelcomeCases() =>
        Product.WelcomeCases.Count == 0
            ? null
            : Product.WelcomeCases.Select(w => new WelcomeCaseViewModel(
                w.Title, w.Detail, w.Prompt, w.TitleEn, w.DetailEn, w.PromptEn)).ToList();

    public override IReadOnlySet<CView.Infrastructure.Intelligence.AiToolModule>? ProductToolModules() =>
    new HashSet<CView.Infrastructure.Intelligence.AiToolModule>
        { CView.Infrastructure.Intelligence.AiToolModule.Gallery };

    /// <summary>侧栏「全部照片」行的数量徽标(在库总数;扫描/增删后刷新)。</summary>
    private string? _navGalleryCount;

    /// <summary>「全部照片」徽标 = 在库资产总数;扫描/增删/语言切换后经 RebuildNavItems 刷新。</summary>
    private void RefreshNavCount()
    {
        _navGalleryCount = _session is null ? null : _session.Store.CountVisibleAssets().ToString();
        RebuildNavItems();
    }

    /// <summary>侧栏隐私卡(CViewer 原型 .privacy):本地优先说明。</summary>
    public override string? SidebarPrivacyTitle => Tr.R(Lang.Main.PrivacyTitle);

    public override string? SidebarPrivacyNote => Tr.R(Lang.Main.PrivacyNote);

    /// <summary>
    /// CViewer 侧栏(对齐 CViewer.html 原型信息架构):
    /// 媒体区(全部照片/欢迎页/重扫)→ 照片浏览(时间轴/人物/场景/相簿/收藏)→ 整理与保护(体检/保险库/回收站)。
    /// </summary>
    protected override List<ShellNavItem> BuildNavItems() =>
    [
        new("", ShellTr.R(ShellLang.Nav.SectionMedia), "", isSection: true, accent: "CViewModeGallery"),
        new("gallery", ShellTr.R(ShellLang.Nav.Gallery), "Images", count: _navGalleryCount),
        new("welcome", ShellTr.R(ShellLang.Nav.Welcome), "DoorOpen", isSub: true),
        new("rescan", ShellTr.R(ShellLang.Nav.Rescan), "RefreshCw", isSub: true),
        new("", Tr.R(Lang.Main.SidebarBrowse), "", isSection: true, accent: "CViewModeGallery"),
        new("action:sidebar-timeline", Tr.R(Lang.Main.Timeline), "Clock", isSub: true),
        new("action:sidebar-people", Tr.R(Lang.Main.PeopleChip), "Users", isSub: true),
        new("action:sidebar-scenes", Tr.R(Lang.Main.SceneChip), "LayoutGrid", isSub: true),
        new("action:sidebar-albums", Tr.R(Lang.Main.AlbumsNav), "FolderOpen", isSub: true),
        new("action:sidebar-favorites", Tr.R(Lang.Main.FilterFavorites), "Heart", isSub: true),
        new("", Tr.R(Lang.Main.SidebarProtect), "", isSection: true, accent: "CViewModeGallery"),
        new("action:sidebar-checkup", Tr.R(Lang.Main.HealthLabel), "HeartPulse", isSub: true),
        new("action:sidebar-vault", Tr.R(Lang.Main.VaultNav), "Lock", isSub: true),
        new("action:sidebar-trash", Tr.R(Lang.Main.FilterTrash), "Trash2", isSub: true),
        ..base.BuildNavItems(),
    ];

    /// <summary>退出全部浏览型覆盖层(时间轴/人物/场景/相簿/体检/保险库),回常规网格。</summary>
    private void ExitBrowseModes()
    {
        if (InPeopleMode)
        {
            ExitPeople();
        }

        if (InSceneMode)
        {
            CloseScenes();
        }

        if (InAlbumsMode)
        {
            CloseAlbums();
        }

        if (InHealthSummary)
        {
            CloseHealthSummary();
        }

        if (IsTimelineMode)
        {
            _ = CloseTimelineAsync();
        }

        CloseVault();
    }

    /// <summary>侧栏动作:浏览轴切换 / 相簿 / 收藏 / 保险库 / 回收站。</summary>
    public override void RunSidebarAction(string action)
    {
        if (_session is null)
        {
            StatusLine = Tr.R(Lang.Main.EmptyHint);
            return;
        }

        switch (action)
        {
            case "sidebar-timeline":
                ExitBrowseModes();
                _ = EnterTimelineAsync();
                break;
            case "sidebar-people":
                ExitBrowseModes();
                _ = OpenPeopleAsync();
                break;
            case "sidebar-scenes":
                ExitBrowseModes();
                _ = OpenScenesAsync();
                break;
            case "sidebar-albums":
                _ = OpenAlbumsAsync();
                break;
            case "sidebar-favorites":
                ExitBrowseModes();
                _ = SetFilterAsync(null, favorite: true, trash: false);
                break;
            case "sidebar-checkup":
                _ = OpenHealthSummaryAsync();
                break;
            case "sidebar-vault":
                ExitBrowseModes();
                _ = OpenVaultAsync();
                break;
            case "sidebar-trash":
                ExitBrowseModes();
                _ = SetFilterAsync(null, null, trash: true);
                break;
        }
    }

    public ObservableCollection<PhotoRowViewModel> Rows { get; } = new();

    /// <summary>回收站列表行(网格单元镜像,原型 .issue-list 逐项恢复/永久删除)。</summary>
    public ObservableCollection<PhotoCellViewModel> TrashListItems { get; } = new();

    /// <summary>回收站有内容(空态文案切换)。</summary>
    public bool HasTrashItems => TrashListItems.Count > 0;

    /// <summary>常规网格可见:回收站态改用列表浏览,不再显示网格。</summary>
    public bool ShowPhotoGridNormal => ShowPhotoGrid && !IsTrashMode;

    /// <summary>ShowPhotoGrid 的衍生值,状态切换时一并通知。</summary>
    private void NotifyGridVisibility()
    {
        OnPropertyChanged(nameof(ShowPhotoGrid));
        OnPropertyChanged(nameof(ShowPhotoGridNormal));
        UpdateHead();
    }

    /// <summary>查看会话就绪;视图据此弹出查看器窗口。</summary>
    public event EventHandler<ViewerViewModel>? ViewerReady;

    /// <summary>AI 助手模块(开库后创建,工具操作当前图库)。</summary>
    public override AiViewModel? AiModule { get; set; }

    [ObservableProperty]
    public partial string SortLabel { get; set; } = Tr.R(Lang.Vm.SortCapturedDesc);

    [ObservableProperty]
    public partial string FilterLabel { get; set; } = Tr.R(Lang.Vm.FilterAllLabel);

    [ObservableProperty]
    public partial string Keyword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthLabel { get; set; } = Tr.R(Lang.Vm.TimeAll);

    [ObservableProperty]
    public partial string GridModeLabel { get; set; } = Tr.R(Lang.Vm.GridSquareLabel);

    [ObservableProperty]
    public partial string UndoLabel { get; set; } = Tr.R(Lang.Vm.Undo);

    [ObservableProperty]
    public partial string RedoLabel { get; set; } = Tr.R(Lang.Vm.Redo);

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    [ObservableProperty]
    public partial bool IsTrashMode { get; set; }

    partial void OnIsTrashModeChanged(bool value) => OnPropertyChanged(nameof(ShowPhotoGridNormal));

    /// <summary>正浏览「已隐藏」筛选(M39e)。</summary>
    [ObservableProperty]
    public partial bool IsHiddenMode { get; set; }

    /// <summary>右键/工具条复用的「新关键词」输入。</summary>
    [ObservableProperty]
    public partial string NewKeyword { get; set; } = string.Empty;

    private void PushUndo(UndoEntry entry)
    {
        _undoStack.Add(entry);
        _redoStack.Clear();
        RefreshUndoLabels();
    }

    /// <summary>标题栏功能搜索:落到图库关键词筛选。</summary>
    /// <summary>统一搜索路由:自然语言日期(「2024」「去年」「2024年3月」)转拍摄时间筛选,其余回落关键词(M40)。</summary>
    public override async Task RouteSearchAsync(string query)
    {
        await NavigateToAsync("gallery");
        if (CView.Core.Media.SearchDateParser.TryParse(query, DateTimeOffset.Now, out var range))
        {
            _searchFrom = range.FromUnix;
            _searchTo = range.ToUnix;
            _activeMonth = null;
            _activeDay = null;
            _monthCursor = -1;
            Keyword = string.Empty;
            MonthLabel = Tr.R(Lang.Vm.TimeAll);
            FilterLabel = Tr.F(Lang.Vm.SearchDateFormat, range.Label);
            await ReloadAsync();
            return;
        }

        _searchFrom = 0;
        _searchTo = 0;
        Keyword = query;
        await ApplyFiltersCommand.ExecuteAsync(null);
    }

    private void RefreshUndoLabels()
    {
        UndoLabel = _undoStack.Count > 0 ? Tr.F(Lang.Vm.UndoFormat, _undoStack[^1].Description) : Tr.R(Lang.Vm.Undo);
        RedoLabel = _redoStack.Count > 0 ? Tr.F(Lang.Vm.RedoFormat, _redoStack[^1].Description) : Tr.R(Lang.Vm.Redo);
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    [RelayCommand]
    private async Task UndoAsync()
    {
        if (_undoStack.Count == 0)
        {
            return;
        }

        var entry = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        entry.Undo();
        _redoStack.Add(entry);
        RefreshUndoLabels();
        await ReloadAfterMutationAsync();
        StatusLine = Tr.F(Lang.Vm.UndoneFormat, entry.Description);
    }

    [RelayCommand]
    private async Task RedoAsync()
    {
        if (_redoStack.Count == 0)
        {
            return;
        }

        var entry = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        entry.Redo();
        _undoStack.Add(entry);
        RefreshUndoLabels();
        await ReloadAfterMutationAsync();
        StatusLine = Tr.F(Lang.Vm.RedoneFormat, entry.Description);
    }

    /// <summary>增删改后的窗口重载(月份条也随可见集刷新);体检浏览时刷新体检窗口。</summary>
    private async Task ReloadAfterMutationAsync()
    {
        if (_session is null)
        {
            return;
        }

        RefreshMonths();
        if (_activeHealthIds is not null)
        {
            await LoadHealthWindowAsync();
            return;
        }

        ResetWindow();
        _reachedEnd = false;
        await LoadNextPageAsync();
        _totalVisible = _trashMode
            ? _session.Store.CountDeleted()
            : _session.Store.CountVisibleAssets();
        RefreshNavCount();
        StatusLine = Tr.F(_trashMode ? Lang.Vm.CountInTrashFormat : Lang.Vm.CountFormat, _totalVisible);
    }

    private GridMode _gridMode = GridMode.Square;

    // 密度偏移:紧凑 -2 / 标准 0 / 宽松 +2,叠加在各网格形态的基础列数上。
    private int _densityOffset;

    private static int ColumnsFor(GridMode mode, int densityOffset) => Math.Max(1,
        (mode switch
        {
            GridMode.Aspect => 4,
            GridMode.Waterfall => 4,
            GridMode.List => 1,
            _ => 4, // 方形网格默认 4 列(原型 .grid 舒适密度;紧凑/宽松经密度循环 ±2)
        }) + (mode == GridMode.List ? 0 : densityOffset));

    private static int ColumnsFor(GridMode mode) => ColumnsFor(mode, 0);

    /// <summary>时间轴月份(yyyy-MM → 张数),倒序;空 = 还没扫过。</summary>
    public ObservableCollection<(string Month, int Count)> Months { get; } = new();

    private int _monthCursor = -1; // -1 = 全部;0 = 最新月

    /// <summary>相簿芯片。</summary>
    public ObservableCollection<AlbumItemViewModel> Albums { get; } = new();

    /// <summary>智能相簿芯片。</summary>
    public ObservableCollection<SmartAlbumItemViewModel> SmartAlbums { get; } = new();

    [ObservableProperty]
    public partial string SmartAlbumName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewSmartAlbumName { get; set; } = string.Empty;


    [ObservableProperty]
    public partial string? SelectedAlbumId { get; set; }

    [ObservableProperty]
    public partial string NewAlbumName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AlbumLabel { get; set; } = Tr.R(Lang.Vm.AlbumAllLabel);

    // —— AI:模型安装与端侧识别 ——

    /// <summary>本地模型仓库(用户目录,不随图库迁移)。</summary>
    private readonly CView.Infrastructure.Intelligence.ModelStore _models = new();

    public bool ModelInstalled => _models.IsInstalled;

    public string ModelPath => _models.ModelPath;

    /// <summary>从目录导入 ONNX 模型(设置页按钮)。</summary>
    public bool ImportModelFromFolder(string folder)
    {
        var ok = _models.ImportFromDirectory(folder) is not null;
        OnPropertyChanged(nameof(ModelInstalled));
        return ok;
    }

    public void UninstallModel()
    {
        _models.Uninstall();
        OnPropertyChanged(nameof(ModelInstalled));
    }

    /// <summary>识别未分析照片:嵌入 → 零样本中文标签 → 分析表 + 关键词。</summary>
    [RelayCommand]
    public async Task AnalyzeAssetsAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstAnalyze);
            return;
        }

        if (!_models.IsInstalled)
        {
            StatusLine = Tr.R(Lang.Vm.ImportSiglipFirst);
            return;
        }

        IsBusy = true;
        try
        {
            var embedder = CView.Infrastructure.Intelligence.ImageEmbedder.TryCreate(_models.ModelPath);
            if (embedder is null)
            {
                StatusLine = Tr.R(Lang.Vm.ModelLoadFailed);
                return;
            }

            using (embedder)
            {
                var assetsDir = FindTagAssetsDir();
                var tagIndex = CView.Core.Matching.TagIndex.Load(
                    File.OpenRead(Path.Combine(assetsDir, "tags.json")),
                    File.OpenRead(Path.Combine(assetsDir, "tag_embeddings.bin")));
                var pending = await Task.Run(() => session.Store.GetUnanalyzedAssets(200));
                StatusLine = Tr.F(Lang.Vm.AnalyzePendingFormat, pending.Count);
                var done = await Task.Run(() =>
                    CView.Infrastructure.Intelligence.AssetAnalyzer.AnalyzeBatch(
                        embedder, tagIndex, session.Store, session.PhotoRoot, pending.Count));
                StatusLine = Tr.F(Lang.Vm.AnalyzeDoneFormat, done, session.Store.CountAnalyzedAssets());
            }
        }
        catch (Exception ex)
        {
            StatusLine = Tr.F(Lang.Vm.FailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // —— OCR:模型安装与端侧文字识别 ——

    private readonly CView.Infrastructure.Intelligence.OcrModelStore _ocrModels = new();

    public bool OcrModelInstalled => _ocrModels.IsInstalled;

    /// <summary>OCR 模型落位目录(设置页展示)。</summary>
    public string OcrModelPath => _ocrModels.DetModelPath;

    /// <summary>从目录导入 OCR 三件套(两个 ONNX + 字典);返回失败原因,null = 成功。</summary>
    public string? ImportOcrModelFromFolder(string folder)
    {
        var error = _ocrModels.ImportFromDirectory(folder);
        OnPropertyChanged(nameof(OcrModelInstalled));
        return error;
    }

    public void UninstallOcrModel()
    {
        _ocrModels.Uninstall();
        OnPropertyChanged(nameof(OcrModelInstalled));
    }

    /// <summary>
    /// 识别未 OCR 的图片:PP-OCR 检测 + 识别,文本入派生缓存,
    /// 词元并入关键词列 → 图库搜索/智能相簿直接命中。
    /// </summary>
    [RelayCommand]
    public async Task OcrAssetsAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstOcr);
            return;
        }

        if (!_ocrModels.IsInstalled)
        {
            StatusLine = Tr.R(Lang.Vm.ImportOcrFirst);
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var engine = CView.Infrastructure.Intelligence.OcrEngine.TryCreate(
                _ocrModels.DetModelPath, _ocrModels.RecModelPath, _ocrModels.DictPath);
            if (engine is null)
            {
                StatusLine = Tr.R(Lang.Vm.OcrModelLoadFailed);
                return;
            }

            using (engine)
            {
                var done = session.OcrTexts.DoneIds();
                var images = session.Store.GetVisibleAssets()
                    .Where(a => a.Kind == AssetKind.Image && !done.Contains(a.Id))
                    .Take(100)
                    .ToList();
                if (images.Count == 0)
                {
                    StatusLine = Tr.F(Lang.Vm.OcrNothingPendingFormat, session.OcrTexts.CountAll());
                    return;
                }

                StatusLine = Tr.F(Lang.Vm.OcrStartingFormat, images.Count);
                var processed = 0;
                foreach (var asset in images)
                {
                    var file = Path.Combine(session.PhotoRoot, asset.Id);
                    if (!File.Exists(file))
                    {
                        continue;
                    }

                    IReadOnlyList<CView.Core.Imaging.OcrLine> lines;
                    try
                    {
                        lines = await Task.Run(() => engine.Recognize(File.ReadAllBytes(file)));
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException
                        or InvalidOperationException)
                    {
                        continue; // 解码失败的单张跳过,不炸整批。
                    }

                    var text = string.Join(' ', lines.Select(l => l.Text.Trim()));
                    session.OcrTexts.Save(asset.Id, text, lines.Count);
                    if (text.Length > 0)
                    {
                        var keywords = session.Store.GetKeywords(asset.Id).ToList();
                        var tokens = text.Split(' ',
                            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6);
                        foreach (var token in tokens)
                        {
                            if (token.Length >= 2 && !keywords.Contains(token, StringComparer.OrdinalIgnoreCase))
                            {
                                keywords.Add(token);
                            }
                        }

                        session.Store.SetKeywords(asset.Id, keywords);
                    }

                    processed++;
                    if (processed % 5 == 0 || processed == images.Count)
                    {
                        StatusLine = Tr.F(Lang.Vm.OcrProgressFormat, processed, images.Count);
                    }
                }

                StatusLine = Tr.F(Lang.Vm.OcrDoneFormat, processed, session.OcrTexts.CountAll());
            }
        }
        catch (Exception ex) when (ex is IOException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or InvalidOperationException)
        {
            StatusLine = Tr.F(Lang.Vm.FailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // —— 人脸聚类:YuNet 检测 + SFace 嵌入,贪心余弦聚类,命名/合并/忽略在人物面板 ——

    private readonly CView.Infrastructure.Intelligence.FaceModelStore _faceModels = new();

    /// <summary>人脸页激活(覆盖层显示人物分组)。</summary>
    [ObservableProperty]
    public partial bool InPeopleMode { get; set; }

    /// <summary>合并流程:点「合并」记住来源,再点另一组完成合并;null = 没有进行中。</summary>
    [ObservableProperty]
    public partial CView.Modules.Gallery.ViewModels.PersonGroupViewModel? PendingMerge { get; set; }

    partial void OnPendingMergeChanged(CView.Modules.Gallery.ViewModels.PersonGroupViewModel? value)
        => RefreshMergeLabels();

    public ObservableCollection<CView.Modules.Gallery.ViewModels.PersonGroupViewModel> PeopleGroups { get; } = new();

    public bool FaceModelInstalled => _faceModels.IsInstalled;

    /// <summary>人脸模型落位目录(设置页展示)。</summary>
    public string FaceModelPath => _faceModels.DetModelPath;

    /// <summary>从目录导入人脸双 ONNX(小者检测、大者识别);返回失败原因,null = 成功。</summary>
    public string? ImportFaceModelFromFolder(string folder)
    {
        var error = _faceModels.ImportFromDirectory(folder);
        OnPropertyChanged(nameof(FaceModelInstalled));
        return error;
    }

    public void UninstallFaceModel()
    {
        _faceModels.Uninstall();
        OnPropertyChanged(nameof(FaceModelInstalled));
    }

    /// <summary>扫描图片人脸并对全部嵌入重新聚类(含命名回填);人物页开着就刷新分组。</summary>
    [RelayCommand]
    public async Task FaceAssetsAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstFace);
            return;
        }

        if (!_faceModels.IsInstalled)
        {
            StatusLine = Tr.R(Lang.Vm.ImportFaceFirst);
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var engine = CView.Infrastructure.Intelligence.FaceEngine.TryCreate(
                _faceModels.DetModelPath, _faceModels.RecModelPath);
            if (engine is null)
            {
                StatusLine = Tr.R(Lang.Vm.FaceModelLoadFailed);
                return;
            }

            using (engine)
            {
                var faces = session.Faces;
                var visible = session.Store.GetVisibleAssets()
                    .Where(a => a.Kind == AssetKind.Image)
                    .Select(a => a.Id)
                    .ToHashSet();
                faces.DeleteByAssets(faces.DoneIds().Where(id => !visible.Contains(id)).ToList());

                var done = faces.DoneIds();
                var images = session.Store.GetVisibleAssets()
                    .Where(a => a.Kind == AssetKind.Image && !done.Contains(a.Id))
                    .Take(150)
                    .ToList();
                var cropDir = Path.Combine(session.PhotoRoot, "CloudCache", "Faces");
                var processed = 0;
                foreach (var asset in images)
                {
                    var file = Path.Combine(session.PhotoRoot, asset.Id);
                    if (!File.Exists(file))
                    {
                        continue;
                    }

                    IReadOnlyList<CView.Infrastructure.Intelligence.DetectedFace> found;
                    try
                    {
                        found = await Task.Run(() =>
                        {
                            using var bitmap = SkiaSharp.SKBitmap.Decode(File.ReadAllBytes(file));
                            return bitmap is null
                                ? []
                                : engine.Process(bitmap, cropDir);
                        });
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException
                        or InvalidOperationException or Microsoft.ML.OnnxRuntime.OnnxRuntimeException)
                    {
                        continue; // 单张解码失败跳过,不炸整批。
                    }

                    faces.SaveFaces(asset.Id, found);
                    processed++;
                    if (processed % 5 == 0 || processed == images.Count)
                    {
                        StatusLine = Tr.F(Lang.Vm.FaceProgressFormat, processed, images.Count);
                    }
                }

                // 全量重新聚类(增量图省事且簇号稳定问题一并解决),再按簇内多数派回填命名。
                var embeddings = faces.GetAllEmbeddings();
                var labels = CView.Core.Imaging.FaceDecode.GreedyCluster(
                    embeddings.Select(e => e.Embedding).ToList(),
                    CView.Infrastructure.Intelligence.FaceEngine.ClusterThreshold);
                faces.SetClusters(embeddings.Zip(labels).Select(p => (p.First.Id, (int)p.Second)).ToList());
                faces.RelinkPersons();
                var named = faces.GetPeople().Count;
                // M53:合并建议——阈值边缘的簇对提示人工确认。
                var suggestions = CView.Core.Imaging.FaceDecode.MergeSuggestions(
                    embeddings.Select(e => e.Embedding).ToList(), labels,
                    CView.Infrastructure.Intelligence.FaceEngine.ClusterThreshold);
                StatusLine = Tr.F(Lang.Vm.FaceReadyFormat, processed, embeddings.Count, named)
                    + (images.Count == 0 ? Tr.R(Lang.Vm.FaceAllScanned) : Tr.R(Lang.Vm.FaceMoreRemaining))
                    + (suggestions.Count > 0
                        ? Tr.F(Lang.Vm.FaceMergeHintFormat, suggestions.Count)
                        : string.Empty);
            }

            if (InPeopleMode)
            {
                await OpenPeopleAsync();
            }
        }
        catch (Exception ex) when (ex is IOException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or InvalidOperationException)
        {
            StatusLine = Tr.F(Lang.Vm.FaceFailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>人物页打开/刷新:命名人物 + 未命名簇(≥2 张)。</summary>
    [RelayCommand]
    public async Task OpenPeopleAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirst);
            return;
        }

        if (session.Faces.CountAll() == 0)
        {
            InPeopleMode = true;
            PeopleGroups.Clear();
            OnPropertyChanged(nameof(HasPeopleGroups));
            StatusLine = Tr.R(Lang.Vm.NoFacesYet);
            return;
        }

        InPeopleMode = true;
        PendingMerge = null;
        PeopleGroups.Clear();
        foreach (var person in session.Faces.GetPeople())
        {
            var group = new CView.Modules.Gallery.ViewModels.PersonGroupViewModel(
                person.Id, -1, person.Name, person.FaceCount,
                g => _ = RenamePersonAsync(g), g => MergeStep(g), g => _ = RemovePersonAsync(g));
            FillFaces(group, session.Faces.GetFacesByPerson(person.Id));
            PeopleGroups.Add(group);
        }

        foreach (var (cluster, count, cover) in session.Faces.GetUnnamedClusters())
        {
            var group = new CView.Modules.Gallery.ViewModels.PersonGroupViewModel(
                null, cluster, Tr.F(Lang.Vm.UnnamedClusterFormat, cluster), count,
                g => _ = RenamePersonAsync(g), g => MergeStep(g), g => _ = RemovePersonAsync(g));
            FillFaces(group, session.Faces.GetFacesByCluster(cluster));
            PeopleGroups.Add(group);
        }

        OnPropertyChanged(nameof(HasPeopleGroups));
        StatusLine = PeopleGroups.Count == 0
            ? Tr.R(Lang.Vm.FaceNoGroups)
            : Tr.F(Lang.Vm.FaceGroupsHintFormat, PeopleGroups.Count);
    }

    public bool HasPeopleGroups => PeopleGroups.Count > 0;

    public void ExitPeople()
    {
        InPeopleMode = false;
        PendingMerge = null;
    }

    /// <summary>命名:未命名簇建人物;命名人物改名字。</summary>
    public async Task RenamePersonAsync(CView.Modules.Gallery.ViewModels.PersonGroupViewModel group)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        var name = group.IsNamed ? group.NameInput.Trim() : (group.NameInput.Trim().Length > 0
            ? group.NameInput.Trim()
            : group.Name.Trim());
        if (name.Length == 0)
        {
            StatusLine = Tr.R(Lang.Vm.EnterNameFirst);
            return;
        }

        if (group.IsNamed)
        {
            session.Faces.RenamePerson(group.PersonId!.Value, name);
        }
        else
        {
            session.Faces.NameCluster(group.ClusterId, name);
        }

        await OpenPeopleAsync();
        StatusLine = Tr.F(Lang.Vm.NamedFormat, name);
    }

    /// <summary>合并两步:第一次记住来源,第二次落到目标。</summary>
    public void MergeStep(CView.Modules.Gallery.ViewModels.PersonGroupViewModel group)
    {
        if (!group.IsNamed)
        {
            StatusLine = Tr.R(Lang.Vm.NameBeforeMerge);
            return;
        }

        if (PendingMerge is null)
        {
            PendingMerge = group;
            StatusLine = Tr.F(Lang.Vm.MergeSelectedFormat, group.Name);
            return;
        }

        if (PendingMerge.PersonId == group.PersonId)
        {
            PendingMerge = null;
            StatusLine = Tr.R(Lang.Vm.MergeCancelled);
            return;
        }

        _session?.Faces.MergePersons(PendingMerge.PersonId!.Value, group.PersonId!.Value);
        PendingMerge = null;
        StatusLine = Tr.R(Lang.Vm.Merged);
        _ = OpenPeopleAsync();
    }

    public async Task RemovePersonAsync(CView.Modules.Gallery.ViewModels.PersonGroupViewModel group)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        if (group.IsNamed)
        {
            session.Faces.DeletePerson(group.PersonId!.Value);
        }
        else
        {
            // 忽略未命名簇:全部脸打负簇号,不再成组。
            session.Faces.SetClusters(session.Faces.GetFacesByCluster(group.ClusterId)
                .Select(f => (f.Id, -1)).ToList());
        }

        await OpenPeopleAsync();
        StatusLine = group.IsNamed ? Tr.F(Lang.Vm.RemovedPersonFormat, group.Name) : Tr.R(Lang.Vm.ClusterIgnored);
    }

    private void FillFaces(
        CView.Modules.Gallery.ViewModels.PersonGroupViewModel group,
        IReadOnlyList<CView.Infrastructure.Intelligence.FaceRecord> faces)
    {
        foreach (var face in faces.Take(12))
        {
            group.Faces.Add(new CView.Modules.Gallery.ViewModels.FaceCropItemViewModel(
                face.Crop, face.AssetId, id => _ = OpenFaceAssetAsync(id)));
        }
    }

    /// <summary>点人脸小图:原图进查看器(默认全库序,不受当前筛选影响)。</summary>
    private async Task OpenFaceAssetAsync(string assetId)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        var asset = session.Store.GetAssetsByIds([assetId]).FirstOrDefault();
        if (asset is null)
        {
            return;
        }

        var index = await Task.Run(() => session.Store.GetVisibleIndex(asset.Id));
        ViewerReady?.Invoke(this, new ViewerViewModel(session, index));
    }

    /// <summary>合并进行中的提示行(面板顶部)。</summary>
    [ObservableProperty]
    public partial string MergeHint { get; set; } = string.Empty;

    private void RefreshMergeLabels() =>
        MergeHint = PendingMerge is null ? string.Empty : Tr.F(Lang.Vm.MergeHintFormat, PendingMerge.Name);

    // —— 保险库备份:照片原件 SHA-256 清单增量拷贝(不加密,清单可校验) ——

    /// <summary>
    /// 批量识别二维码/条码(ZXing 全离线,无模型):未识别的图片逐一解码,
    /// 内容入库并截短并入关键词 → 截图里的码可搜索。
    /// </summary>
    [RelayCommand]
    public async Task ScanBarcodesAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstBarcode);
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var service = new CView.Infrastructure.Intelligence.BarcodeService();
            var done = session.Barcodes.DoneIds();
            var images = session.Store.GetVisibleAssets()
                .Where(a => a.Kind == AssetKind.Image && !done.Contains(a.Id))
                .Take(300)
                .ToList();
            var hits = 0;
            var processed = 0;
            foreach (var asset in images)
            {
                var file = Path.Combine(session.PhotoRoot, asset.Id);
                if (!File.Exists(file))
                {
                    continue;
                }

                CView.Infrastructure.Intelligence.BarcodeHit? hit;
                try
                {
                    hit = await Task.Run(() => service.Decode(File.ReadAllBytes(file)));
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException
                    or InvalidOperationException or ArgumentException)
                {
                    continue;
                }

                processed++;
                if (hit is null)
                {
                    continue;
                }

                session.Barcodes.Save(asset.Id, hit.Text, hit.Format);
                var token = hit.Text.Length > 60 ? hit.Text[..60] : hit.Text;
                var keywords = session.Store.GetKeywords(asset.Id).ToList();
                if (token.Length >= 2 && !keywords.Contains(token, StringComparer.OrdinalIgnoreCase))
                {
                    keywords.Add(token);
                    session.Store.SetKeywords(asset.Id, keywords);
                }

                hits++;
                if (hits % 10 == 0)
                {
                    StatusLine = Tr.F(Lang.Vm.BarcodeProgressFormat, processed, images.Count, hits);
                }
            }

            StatusLine = Tr.F(Lang.Vm.BarcodeDoneFormat, processed, hits, session.Barcodes.CountAll());
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            StatusLine = Tr.F(Lang.Vm.BarcodeFailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // —— YOLO 物体检测(用户自备单 ONNX,80 类 COCO) ——

    private readonly CView.Infrastructure.Intelligence.YoloModelStore _yoloModels = new();

    public bool YoloModelInstalled => _yoloModels.IsInstalled;

    /// <summary>从目录导入检测模型(取最大 .onnx);返回失败原因,null = 成功。</summary>
    public string? ImportYoloModelFromFolder(string folder)
    {
        var error = _yoloModels.ImportFromDirectory(folder);
        OnPropertyChanged(nameof(YoloModelInstalled));
        return error;
    }

    public void UninstallYoloModel()
    {
        _yoloModels.Uninstall();
        OnPropertyChanged(nameof(YoloModelInstalled));
    }

    /// <summary>批量物体检测:未检过的图片检出 80 类 COCO 物体,「物体-{类名}」并入关键词可搜索。</summary>
    [RelayCommand]
    public async Task ScanObjectsAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstYolo);
            return;
        }

        if (!_yoloModels.IsInstalled)
        {
            StatusLine = Tr.R(Lang.Vm.ImportYoloFirst);
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var engine = CView.Infrastructure.Intelligence.YoloEngine.TryCreate(_yoloModels.ModelPath);
            if (engine is null)
            {
                StatusLine = Tr.R(Lang.Vm.YoloModelLoadFailed);
                return;
            }

            using (engine)
            {
                // 无独立完成表:重跑只会补新类不重复(token 去重),每批 200 张。
                var images = session.Store.GetVisibleAssets()
                    .Where(a => a.Kind == AssetKind.Image)
                    .Take(200)
                    .ToList();
                var hitCount = 0;
                var processed = 0;
                foreach (var asset in images)
                {
                    var file = Path.Combine(session.PhotoRoot, asset.Id);
                    if (!File.Exists(file))
                    {
                        continue;
                    }

                    IReadOnlyList<CView.Core.Imaging.YoloDetection> found;
                    try
                    {
                        found = await Task.Run(() => engine.Detect(File.ReadAllBytes(file)));
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException
                        or InvalidOperationException or Microsoft.ML.OnnxRuntime.OnnxRuntimeException)
                    {
                        continue;
                    }

                    processed++;
                    if (found.Count == 0)
                    {
                        continue;
                    }

                    // 只有检出才读关键词列,省掉无检出的逐图查询。
                    var keywords = session.Store.GetKeywords(asset.Id).ToList();
                    var changed = false;
                    foreach (var name in found.Select(f => f.Class).Distinct())
                    {
                        var token = Tr.F(Lang.Vm.ObjectTagFormat, name);
                        if (!keywords.Contains(token, StringComparer.OrdinalIgnoreCase))
                        {
                            keywords.Add(token);
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        session.Store.SetKeywords(asset.Id, keywords);
                    }

                    hitCount++;
                    if (hitCount % 10 == 0)
                    {
                        StatusLine = Tr.F(Lang.Vm.YoloProgressFormat, processed, images.Count, hitCount);
                    }
                }

                StatusLine = Tr.F(Lang.Vm.YoloDoneFormat, processed, hitCount);
            }
        }
        catch (Exception ex) when (ex is IOException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or InvalidOperationException)
        {
            StatusLine = Tr.F(Lang.Vm.YoloFailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>场景·时段覆盖层开关。</summary>
    [ObservableProperty]
    public partial bool InSceneMode { get; set; }

    /// <summary>保险库覆盖层开关(备份/校验入口,对齐原型「保险库」页)。</summary>
    [ObservableProperty]
    public partial bool InVaultMode { get; set; }

    /// <summary>相簿总览页开关(封面卡片网格,对齐原型「相簿」页)。</summary>
    [ObservableProperty]
    public partial bool InAlbumsMode { get; set; }

    /// <summary>体检汇总页开关(结果卡片,对齐原型「图库体检」页)。</summary>
    [ObservableProperty]
    public partial bool InHealthSummary { get; set; }

    /// <summary>照片网格可见:任一覆盖层激活时隐藏,避免月份表头透过覆盖层文字重叠。</summary>
    public bool ShowPhotoGrid => !(InPeopleMode || InSceneMode || InVaultMode || InAlbumsMode || InHealthSummary);

    partial void OnInPeopleModeChanged(bool value) => NotifyGridVisibility();

    partial void OnInSceneModeChanged(bool value) => NotifyGridVisibility();

    partial void OnInVaultModeChanged(bool value) => NotifyGridVisibility();

    partial void OnInAlbumsModeChanged(bool value) => NotifyGridVisibility();

    partial void OnInHealthSummaryChanged(bool value) => NotifyGridVisibility();

    public ObservableCollection<SceneGroupViewModel> SceneGroups { get; } = new();

    public ObservableCollection<TripGroupViewModel> TripGroups { get; } = new();

    /// <summary>打开场景·时段页:端侧标签聚场景,拍摄日期连续段聚出行。</summary>
    [RelayCommand]
    public Task OpenScenesAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirst);
            return Task.CompletedTask;
        }

        InSceneMode = true;
        foreach (var group in SceneGroups)
        {
            group.UnloadCover();
        }

        SceneGroups.Clear();
        TripGroups.Clear();

        var visible = session.Store.GetVisibleAssets().Select(a => a.Id).ToHashSet();
        var tops = session.Store.GetAllAnalysis()
            .Where(a => visible.Contains(a.AssetId))
            .GroupBy(a => a.AssetId)
            .Select(group => (group.Key, group.OrderByDescending(x => x.Score).First().TagId))
            .ToList();
        // 每个标签取首张作代表封面(对齐原型 .scene 卡)。
        var coverByTag = tops
            .GroupBy(t => t.TagId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Key, StringComparer.OrdinalIgnoreCase);
        foreach (var (tag, count) in CView.Core.Media.GalleryGrouping.SceneClusters(tops))
        {
            AssetRecord? cover = coverByTag.TryGetValue(tag, out var coverId)
                ? session.Store.GetAssetsByIds([coverId]).FirstOrDefault()
                : null;
            var group = new SceneGroupViewModel(tag, count, cover);
            group.LoadCover(session.Thumbnails);
            SceneGroups.Add(group);
        }

        var captured = session.Store.GetVisibleAssets()
            .Where(a => a.Kind == AssetKind.Image && a.CapturedAt > 0)
            .Select(a => a.CapturedAt);
        foreach (var (start, end, count) in CView.Core.Media.GalleryGrouping.TripClusters(captured, 2, 6))
        {
            // CapturedAt 全库统一秒级(扫描入库 ToUnixTimeSeconds),渲染也按秒。
            var startText = DateTimeOffset.FromUnixTimeSeconds(start).ToString("yyyy-MM-dd");
            var endText = DateTimeOffset.FromUnixTimeSeconds(end).ToString("yyyy-MM-dd");
            TripGroups.Add(new TripGroupViewModel(
                start == end ? startText : $"{startText} ~ {endText}", count, start, end));
        }

        StatusLine = SceneGroups.Count == 0 && TripGroups.Count == 0
            ? Tr.R(Lang.Vm.NoGroupsYet)
            : Tr.F(Lang.Vm.SceneGroupsHintFormat, SceneGroups.Count, TripGroups.Count);
        return Task.CompletedTask;
    }

    /// <summary>点场景组:退出覆盖层,按该标签进关键词墙。</summary>
    public void OpenSceneGroup(string tag)
    {
        var count = SceneGroups.FirstOrDefault(g => g.Tag == tag)?.Count;
        CloseScenes();
        Keyword = tag;
        ApplyFiltersCommand.Execute(null);
        StatusLine = Tr.F(Lang.Vm.SceneEnteredFormat, tag, count);
    }

    public void CloseScenes()
    {
        InSceneMode = false;
        foreach (var group in SceneGroups)
        {
            group.UnloadCover();
        }

        SceneGroups.Clear();
    }

    /// <summary>保险库页最近一次备份/校验结果(覆盖层内展示;空 = 未操作)。</summary>
    [ObservableProperty]
    public partial string VaultReportText { get; set; } = string.Empty;

    /// <summary>打开保险库页(侧栏「保险库」):退出其他覆盖层,展示备份/校验入口。</summary>
    [RelayCommand]
    public Task OpenVaultAsync()
    {
        if (_session is null)
        {
            StatusLine = Tr.R(Lang.Main.NeedLibrary);
            return Task.CompletedTask;
        }

        ExitPeople();
        CloseScenes();
        if (IsTimelineMode)
        {
            _ = CloseTimelineAsync();
        }

        InVaultMode = true;
        VaultReportText = string.Empty;
        return Task.CompletedTask;
    }

    public void CloseVault() => InVaultMode = false;

    /// <summary>备份到所选目录并把结果写进保险库页报告(异常不打断页面)。</summary>
    public async Task RunVaultBackupAsync(string backupRoot)
    {
        try
        {
            var (copied, total) = await BackupVaultAsync(backupRoot);
            VaultReportText = Tr.F(Lang.Main.VaultDoneFormat, copied, total, backupRoot);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException
            or UnauthorizedAccessException)
        {
            VaultReportText = Tr.F(Lang.SettingsDialog.VaultBackupFailedFormat, ex.Message);
        }
    }

    /// <summary>校验所选备份目录并把结果写进保险库页报告。</summary>
    public async Task RunVaultVerifyAsync(string backupRoot)
    {
        try
        {
            var report = await VerifyVaultAsync(backupRoot);
            VaultReportText = report.Missing == 0 && report.SizeMismatch == 0
                ? Tr.F(Lang.Main.VaultOkFormat, report.Total)
                : Tr.F(Lang.Main.VaultIssueFormat, report.Total, report.Missing, report.SizeMismatch);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException
            or UnauthorizedAccessException)
        {
            VaultReportText = Tr.F(Lang.SettingsDialog.VaultVerifyFailedFormat, ex.Message);
        }
    }

    /// <summary>备份到目录(增量:同路径同 SHA 跳过);返回(本次拷贝数,清单条数)。</summary>
    public async Task<(int Copied, int Total)> BackupVaultAsync(string backupRoot)
    {
        var session = _session;
        if (session is null)
        {
            throw new InvalidOperationException(Tr.R(Lang.Vm.OpenGalleryFirstBackup));
        }

        var (copied, total) = await Task.Run(() =>
        {
            var vault = new CView.Infrastructure.Backup.VaultBackup(session.PhotoRoot);
            var copiedCount = vault.BackupTo(backupRoot);
            return (copiedCount, vault.Scan().Count);
        });
        StatusLine = Tr.F(Lang.Vm.BackupDoneFormat, copied, total, backupRoot);
        return (copied, total);
    }

    /// <summary>校验备份目录(存在性 + 体积,秒级)。</summary>
    public async Task<CView.Infrastructure.Backup.VaultVerifyReport> VerifyVaultAsync(string backupRoot)
    {
        var session = _session;
        if (session is null)
        {
            throw new InvalidOperationException(Tr.R(Lang.Vm.OpenGalleryFirstVerify));
        }

        var report = await Task.Run(() =>
            new CView.Infrastructure.Backup.VaultBackup(session.PhotoRoot).Verify(backupRoot));
        StatusLine = report.Missing == 0 && report.SizeMismatch == 0
            ? Tr.F(Lang.Vm.BackupOkFormat, report.Total)
            : Tr.F(Lang.Vm.BackupIssuesFormat, report.Total, report.Missing, report.SizeMismatch);
        return report;
    }

    /// <summary>标签资源定位:优先应用输出,开发期 dotnet run 回退向上找仓库 Resources。</summary>
    private static string FindTagAssetsDir()
    {
        var candidate = Path.Combine(AppContext.BaseDirectory, "Resources", "Models", "SigLIP2");
        if (Directory.Exists(candidate))
        {
            return candidate;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && directory is not null; i++)
        {
            candidate = Path.Combine(directory.FullName, "Resources", "Models", "SigLIP2");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(Tr.R(Lang.Vm.TagAssetsMissing));
    }

    /// <summary>开库首扫:扫一遍入库 + 装首页窗口。</summary>
    protected override async Task OnLibraryOpenedAsync()
    {
        await ScanAsync();
        RefreshNavCount();
        await LoadNextPageAsync();
    }

    public override async Task RescanAsync()
    {
        if (_session is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await ScanAsync();
            RefreshNavCount();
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

    /// <summary>全选可见窗口里的资产(⌘/Ctrl+A);快照留档供跨重载的「加入相簿」。</summary>
    public void SelectAll()
    {
        _pendingSelectionIds = VisibleCells().Select(c => c.Asset.Id).ToList();
        foreach (var cell in VisibleCells())
        {
            cell.IsSelected = true;
        }
    }

    /// <summary>回忆影片:当前选中(或可见前 30 张)拼成交叉淡化 MP4,完成后自动起播。</summary>
    [RelayCommand]
    public async Task GenerateMemoryMovieAsync()
    {
        if (_session is null)
        {
            StatusLine = Tr.R(Lang.Main.NeedLibrary);
            return;
        }

        var ffmpegPath = FfmpegPaths.Resolve()?.Ffmpeg;
        if (ffmpegPath is null)
        {
            StatusLine = Tr.R(Lang.Main.MemoryNoFfmpeg);
            return;
        }

        // 选 ≥2 张用选中;否则按可见时间序取前 30 张。
        var cells = VisibleCells();
        var selected = cells.Where(c => c.IsSelected).ToList();
        var sources = (selected.Count >= 2 ? selected : cells)
            .OrderBy(c => c.Asset.CapturedAt)
            .Take(30)
            .Select(c => Path.Combine(_session.PhotoRoot, c.Asset.Id))
            .Where(File.Exists)
            .ToList();
        if (sources.Count < 1)
        {
            StatusLine = Tr.R(Lang.Main.MemoryNeedTwo);
            return;
        }

        var outputDir = Path.Combine(_session.PhotoRoot, ".cview", "exports");
        Directory.CreateDirectory(outputDir);
        var output = Path.Combine(outputDir, $"memory-{DateTime.Now:yyyyMMdd-HHmmss}.mp4");

        IsBusy = true;
        try
        {
            var plan = MemoryMovieBuilder.BuildPlan(sources, output);
            var progress = new Progress<double>(p =>
            {
                StatusLine = Tr.F(Lang.Main.MemoryProgress, (int)Math.Round(p * 100));
            });
            StatusLine = Tr.R(Lang.Main.MemoryRunning);
            await MemoryMovieRunner.RunAsync(ffmpegPath, MemoryMovieBuilder.BuildArgs(plan), plan,
                progress, CancellationToken.None);
            StatusLine = Tr.R(Lang.Main.MemoryDone);
            PlayFile(Tr.R(Lang.Main.MemoryTitle), output);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException
            or OperationCanceledException)
        {
            StatusLine = $"回忆影片失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public void ClearSelection()
    {
        _pendingSelectionIds = null;
        foreach (var cell in VisibleCells())
        {
            cell.IsSelected = false;
        }

        RefreshSelectionState();
    }

    /// <summary>框选/键盘导航共同维护的锚点(方向键从锚点出发)。</summary>
    public void SetAnchor(PhotoCellViewModel cell) => _anchor = cell;

    /// <summary>方向键移动:dx/dy 为格数;Shift 延伸选择,否则清掉旧选。</summary>
    public void MoveSelection(int dx, int dy, bool extend)
    {
        var cells = VisibleCells().ToList();
        if (cells.Count == 0)
        {
            return;
        }

        var index = _anchor is not null ? cells.IndexOf(_anchor) : -1;
        if (index < 0)
        {
            index = 0;
        }

        var columns = Math.Max(1, ColumnsFor(_gridMode, _densityOffset));
        var next = Math.Clamp(index + dx + dy * columns, 0, cells.Count - 1);
        var target = cells[next];
        _anchor = target;
        if (!extend)
        {
            ClearSelection();
        }

        target.IsSelected = true;
        _pendingSelectionIds = null;
    }

    /// <summary>打开锚点或首个选中项(查看器/播放器)。</summary>
    public Task OpenSelectedAsync()
    {
        var cell = _anchor ?? VisibleCells().FirstOrDefault(c => c.IsSelected);
        return cell is null ? Task.CompletedTask : OpenViewerAsync(cell);
    }

    /// <summary>右键收藏作用于整个选区:有未收藏的全收藏,否则全取消;可撤销。</summary>
    public void ToggleFavoriteSelected()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = Tr.R(Lang.Vm.FavSelectFirst);
            return;
        }

        var before = session.Store.GetFavoriteStates(ids);
        var makeFavorite = ids.Any(id => !before.GetValueOrDefault(id));
        foreach (var id in ids)
        {
            session.Store.SetFavorite(id, makeFavorite);
        }

        PushUndo(new UndoEntry(
            makeFavorite ? Tr.F(Lang.Vm.FavOnFormat, ids.Count) : Tr.F(Lang.Vm.FavOffFormat, ids.Count),
            () =>
            {
                foreach (var (id, state) in before)
                {
                    session.Store.SetFavorite(id, state);
                }
            },
            () =>
            {
                foreach (var id in ids)
                {
                    session.Store.SetFavorite(id, makeFavorite);
                }
            }));

        foreach (var cell in VisibleCells())
        {
            if (ids.Contains(cell.Asset.Id))
            {
                cell.SetFavorite(makeFavorite);
            }
        }

        StatusLine = Tr.F(makeFavorite ? Lang.Vm.FavDoneFormat : Lang.Vm.FavUndoneFormat, ids.Count);
    }

    /// <summary>批量设评分(0-5);可撤销,网格角标就地刷新。</summary>
    public void SetRatingSelected(int rating)
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = Tr.R(Lang.Vm.RatingSelectFirst);
            return;
        }

        var before = session.Store.SetRatings(ids, rating);
        PushUndo(new UndoEntry(
            Tr.F(Lang.Vm.RatingEntryFormat, rating, ids.Count),
            () =>
            {
                foreach (var (id, state) in before)
                {
                    session.Store.SetRatings([id], state);
                }
            },
            () => session.Store.SetRatings(ids, rating)));

        foreach (var cell in VisibleCells())
        {
            if (ids.Contains(cell.Asset.Id))
            {
                cell.SetRating(rating);
            }
        }

        StatusLine = Tr.F(rating == 0 ? Lang.Vm.RatingClearedFormat : Lang.Vm.RatingDoneFormat, rating == 0 ? ids.Count : rating, ids.Count);
    }

    /// <summary>旗标批量切换:全有标则清,否则标红;可撤销。</summary>
    public void ToggleFlagSelected()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = Tr.R(Lang.Vm.FlagSelectFirst);
            return;
        }

        var before = session.Store.SetFlags(ids, 1);
        var setFlag = ids.Any(id => before.GetValueOrDefault(id) == 0);
        var value = setFlag ? 1 : 0;
        session.Store.SetFlags(ids, value);
        PushUndo(new UndoEntry(
            value == 1 ? Tr.F(Lang.Vm.FlagOnFormat, ids.Count) : Tr.F(Lang.Vm.FlagOffFormat, ids.Count),
            () => session.Store.SetFlags(ids, value),
            () =>
            {
                foreach (var (id, state) in before)
                {
                    session.Store.SetFlags([id], state);
                }
            }));

        foreach (var cell in VisibleCells())
        {
            if (ids.Contains(cell.Asset.Id))
            {
                cell.SetFlag(value);
            }
        }

        StatusLine = Tr.F(value == 1 ? Lang.Vm.FlagDoneFormat : Lang.Vm.FlagClearedFormat, ids.Count);
    }

    /// <summary>批量设色标(空串清除);可撤销。色名:red/orange/green/blue/purple/gray。</summary>
    public void SetLabelSelected(string label)
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = Tr.R(Lang.Vm.LabelSelectFirst);
            return;
        }

        var before = session.Store.SetLabels(ids, label);
        PushUndo(new UndoEntry(
            string.IsNullOrEmpty(label) ? Tr.F(Lang.Vm.LabelClearEntryFormat, ids.Count) : Tr.F(Lang.Vm.LabelSetEntryFormat, label, ids.Count),
            () =>
            {
                foreach (var (id, state) in before)
                {
                    session.Store.SetLabels([id], state);
                }
            },
            () => session.Store.SetLabels(ids, label)));

        foreach (var cell in VisibleCells())
        {
            if (ids.Contains(cell.Asset.Id))
            {
                cell.SetLabel(label);
            }
        }

        StatusLine = Tr.F(string.IsNullOrEmpty(label) ? Lang.Vm.LabelClearedFormat : Lang.Vm.LabelDoneFormat, label, ids.Count);
    }

    /// <summary>密度循环:标准 → 紧凑 → 宽松 → 标准(列数 ±2)。</summary>
    [RelayCommand]
    public async Task CycleDensityAsync()
    {
        _densityOffset = _densityOffset switch
        {
            0 => -2,
            -2 => 2,
            _ => 0,
        };
        RefreshDensityLabel();
        await ReloadAsync();
    }

    [ObservableProperty]
    public partial string DensityLabel { get; set; } = Tr.R(Lang.Vm.DensityStandard);

    /// <summary>按当前密度偏移重算标签(语言切换复用)。</summary>
    private void RefreshDensityLabel() => DensityLabel = _densityOffset switch
    {
        -2 => Tr.R(Lang.Vm.DensityCompact),
        2 => Tr.R(Lang.Vm.DensityLoose),
        _ => Tr.R(Lang.Vm.DensityStandard),
    };

    /// <summary>按当前网格形态重算标签(语言切换复用)。</summary>
    private void RefreshGridModeLabel() => GridModeLabel = _gridMode switch
    {
        GridMode.Aspect => Tr.R(Lang.Vm.GridAspectLabel),
        GridMode.Waterfall => Tr.R(Lang.Vm.GridWaterfallLabel),
        GridMode.List => Tr.R(Lang.Vm.GridListLabel),
        _ => Tr.R(Lang.Vm.GridSquareLabel),
    };

    /// <summary>语言切换:重算工具行标签 + 体检芯片显示 + 重载可见墙(月份头/计数行重译)。</summary>
    protected override async Task OnLanguageChanged()
    {
        await base.OnLanguageChanged();
        OnPropertyChanged(nameof(SidebarPrivacyTitle)); // 侧栏隐私卡重译
        OnPropertyChanged(nameof(SidebarPrivacyNote));
        UpdateHead(); // 页头标题/描述重译
        AiModule?.WelcomeCasesApplyLanguage(IsChineseLanguage);
        await ApplySortAsync(_sort); // 排序标签 + ReloadAsync(月份头/计数行随载重译)
        MonthLabel = _activeMonth is null
            ? Tr.R(Lang.Vm.TimeAll)
            : Tr.F(Lang.Vm.TimeMonthFormat, _activeMonth[..4], _activeMonth[5..],
                Months.FirstOrDefault(m => m.Month == _activeMonth).Count);
        FilterLabel = ComposeFilterLabel();
        RefreshGridModeLabel();
        RefreshDensityLabel();
        AlbumLabel = _activeAlbumId is null
            ? Tr.R(Lang.Vm.AlbumAllLabel)
            : Tr.F(Lang.Vm.AlbumNamedFormat,
                Albums.FirstOrDefault(a => a.Id == _activeAlbumId)?.Name ?? Tr.R(Lang.Vm.AlbumFallback));
        if (_activeHealthIds is null)
        {
            HealthLabel = Tr.R(Lang.Vm.Health);
        }
        else
        {
            await LoadHealthWindowAsync(); // 体检标签 + 浏览墙重译
        }

        foreach (var group in HealthGroups)
        {
            group.UpdateLive(group.LiveCount); // 芯片「·在库 n」重译
        }

        RefreshUndoLabels();
        RefreshMergeLabels();
    }

    /// <summary>卡片文字浮层开关(文件名)。</summary>
    [ObservableProperty]
    public partial bool ShowCardText { get; set; } = true;

    [RelayCommand]
    private void ToggleCardText()
    {
        ShowCardText = !ShowCardText;
        StatusLine = Tr.R(ShowCardText ? Lang.Vm.CardOverlayOn : Lang.Vm.CardOverlayOff);
    }

    /// <summary>把关键词加到/移出选中资产(按多数态反向);可撤销。</summary>
    public void ToggleKeywordSelected()
    {
        var session = _session;
        var keyword = NewKeyword.Trim();
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0 || keyword.Length == 0)
        {
            StatusLine = ids.Count == 0 ? Tr.R(Lang.Vm.SelectFirst) : Tr.R(Lang.Vm.KeywordInputFirst);
            return;
        }

        var snapshots = new Dictionary<string, IReadOnlyList<string>>();
        var hasKeyword = false;
        foreach (var id in ids)
        {
            var current = session.Store.GetKeywords(id);
            snapshots[id] = current;
            hasKeyword |= current.Contains(keyword, StringComparer.OrdinalIgnoreCase);
        }

        var add = !hasKeyword;
        var after = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var id in ids)
        {
            var current = snapshots[id].ToList();
            current.RemoveAll(k => k.Equals(keyword, StringComparison.OrdinalIgnoreCase));
            if (add)
            {
                current.Add(keyword);
            }

            session.Store.SetKeywords(id, current);
            after[id] = current;
        }

        PushUndo(new UndoEntry(
            add ? Tr.F(Lang.Vm.KeywordEntryPlusFormat, keyword, ids.Count) : Tr.F(Lang.Vm.KeywordEntryMinusFormat, keyword, ids.Count),
            () =>
            {
                foreach (var (id, list) in snapshots)
                {
                    session.Store.SetKeywords(id, list);
                }
            },
            () =>
            {
                foreach (var (id, list) in after)
                {
                    session.Store.SetKeywords(id, list);
                }
            }));

        StatusLine = add
            ? Tr.F(Lang.Vm.KeywordAddedFormat, keyword, ids.Count)
            : Tr.F(Lang.Vm.KeywordRemovedFormat, keyword, ids.Count);
    }

    /// <summary>拖拽导入:复制进图库「导入」目录,SHA-256 查重 + 复制后校验,再扫描入库。</summary>
    public async Task ImportFilesAsync(IReadOnlyList<string> files)
    {
        var session = _session;
        if (session is null || files.Count == 0)
        {
            StatusLine = session is null ? Tr.R(Lang.Vm.OpenGalleryFirstDrop) : string.Empty;
            return;
        }

        IsBusy = true;
        try
        {
            var importDir = Path.Combine(session.PhotoRoot, "导入"); // 数据目录名,不随语言变
            Directory.CreateDirectory(importDir);
            var copied = 0;
            var duplicates = 0;
            var failed = 0;

            foreach (var file in files)
            {
                var sha = CView.Infrastructure.Scanning.LibraryScanner.ComputeSha256(file);
                if (sha is not null && session.Store.FindIdBySha256(sha) is not null)
                {
                    duplicates++;
                    continue;
                }

                var target = UniqueTarget(importDir, Path.GetFileName(file));
                try
                {
                    File.Copy(file, target, overwrite: false);
                    var verify = CView.Infrastructure.Scanning.LibraryScanner.ComputeSha256(target);
                    if (sha is not null && verify != sha)
                    {
                        File.Delete(target);
                        failed++;
                        continue;
                    }

                    copied++;
                }
                catch (IOException)
                {
                    failed++;
                }
            }

            await ScanAsync();
            _activeHealthIds = null;
            _activeHealthKind = null;
            HealthLabel = Tr.R(Lang.Vm.Health);
            ResetWindow();
            _reachedEnd = false;
            await LoadNextPageAsync();
            StatusLine = Tr.F(Lang.Vm.ImportDoneFormat, copied, duplicates, failed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>同名不覆盖:追加 (2)、(3)…。</summary>
    private static string UniqueTarget(string dir, string fileName)
    {
        var target = Path.Combine(dir, fileName);
        if (!File.Exists(target))
        {
            return target;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        for (var n = 2; ; n++)
        {
            target = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!File.Exists(target))
            {
                return target;
            }
        }
    }

    /// <summary>选中项软删除进回收站并清掉其缩略图缓存,随后重载窗口;可撤销。</summary>
    public async Task DeleteSelectedAsync()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            return;
        }

        if (_trashMode)
        {
            StatusLine = Tr.R(Lang.Vm.TrashAlready);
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

            PushUndo(new UndoEntry(
                Tr.F(Lang.Vm.DeleteEntryFormat, ids.Count),
                () => session.Store.RestoreDeleted(ids),
                () => session.Store.MarkDeleted(ids)));

            var removed = ids.Count;
            ClearSelection();
            _totalVisible = session.Store.CountVisibleAssets();
            StatusLine = Tr.F(Lang.Vm.DeletedFormat, removed, _totalVisible);
            if (_activeHealthIds is not null)
            {
                await LoadHealthWindowAsync();
            }
            else
            {
                ResetWindow();
                await LoadNextPageAsync();
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>回收站里恢复选中(可撤销)。</summary>
    public async Task RestoreSelectedAsync()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = ids.Count == 0 ? Tr.R(Lang.Vm.RestoreSelectFirst) : string.Empty;
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => session.Store.RestoreDeleted(ids));
            foreach (var id in ids)
            {
                session.Thumbnails.Evict(id);
            }

            PushUndo(new UndoEntry(
                Tr.F(Lang.Vm.RestoreEntryFormat, ids.Count),
                () => session.Store.MarkDeleted(ids),
                () => session.Store.RestoreDeleted(ids)));

            ClearSelection();
            _totalVisible = session.Store.CountDeleted();
            StatusLine = Tr.F(Lang.Vm.RestoredFormat, ids.Count, _totalVisible);
            await ReloadAfterMutationAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    // —— 永久删除(对齐原型回收站「永久删除」):删盘上原文件 + 清库,不可撤销;确认弹窗由视图层先做 ——

    /// <summary>请求永久删除所选(右键菜单/按钮):VM 发事件,视图弹确认后回调 <see cref="PurgeSelectedAsync" />。</summary>
    public event EventHandler? PurgeRequested;

    [RelayCommand]
    private void RequestPurgeSelected() => PurgeRequested?.Invoke(this, EventArgs.Empty);

    // —— 标题栏菜单(对齐原型 .desktop-titlebar):要窗口/选择器的动作发事件由宿主接管 ——

    /// <summary>「文件 → 导入文件夹」:宿主弹目录选择器后回调 <see cref="ImportFolderFromPickerAsync" />。</summary>
    public event EventHandler? ImportFolderRequested;

    [RelayCommand]
    private void ImportFolderMenu() => ImportFolderRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>「文件 → 退出」:宿主关窗。</summary>
    public event EventHandler? ExitRequested;

    [RelayCommand]
    private void ExitMenu() => ExitRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private Task RescanMenu() => RescanAsync();

    [RelayCommand]
    private Task SettingsMenu() => NavigateToAsync("settings");

    /// <summary>回收站单行恢复(列表行按钮,可撤销)。</summary>
    public async Task RestoreOneAsync(string assetId)
    {
        var session = _session;
        if (session is null || !_trashMode)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => session.Store.RestoreDeleted([assetId]));
            session.Thumbnails.Evict(assetId);
            PushUndo(new UndoEntry(
                Tr.F(Lang.Vm.RestoreEntryFormat, 1),
                () => session.Store.MarkDeleted([assetId]),
                () => session.Store.RestoreDeleted([assetId])));
            _totalVisible = session.Store.CountDeleted();
            StatusLine = Tr.F(Lang.Vm.RestoredFormat, 1, _totalVisible);
            await ReloadAfterMutationAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>回收站单行永久删除(列表行按钮;确认弹窗由视图层先做)。</summary>
    public async Task PurgeOneAsync(string assetId)
    {
        var session = _session;
        if (session is null || !_trashMode)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var asset = session.Store.GetAssetsByIds([assetId], includeDeleted: true).FirstOrDefault();
            if (asset is null)
            {
                return;
            }

            var file = Path.Combine(session.PhotoRoot, asset.Id);
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or System.NotSupportedException)
            {
                StatusLine = Tr.F(Lang.Main.TrashPurgeFailedFormat, 1);
                return;
            }

            await Task.Run(() => session.Store.PurgeDeleted([assetId]));
            session.Thumbnails.Evict(assetId);
            _totalVisible = session.Store.CountDeleted();
            RefreshNavCount();
            StatusLine = Tr.F(Lang.Main.TrashPurgeDoneFormat, 1, _totalVisible);
            await ReloadAfterMutationAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>永久删除回收站所选:先删盘上原文件(防重扫回灌),文件被占用则整项跳过留待重试。</summary>
    public async Task PurgeSelectedAsync()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0 || !_trashMode)
        {
            StatusLine = ids.Count == 0 ? Tr.R(Lang.Vm.RestoreSelectFirst) : string.Empty;
            return;
        }

        IsBusy = true;
        try
        {
            var records = await Task.Run(() => session.Store.GetAssetsByIds(ids, includeDeleted: true));
            var purgable = new List<string>(records.Count);
            var failed = 0;
            foreach (var asset in records)
            {
                var file = Path.Combine(session.PhotoRoot, asset.Id);
                if (!File.Exists(file))
                {
                    purgable.Add(asset.Id);
                    continue;
                }

                // Windows 上缩略图渲染/杀软可能短暂占用文件:短重试几次再放弃。
                var removed = false;
                for (var attempt = 0; attempt < 5 && !removed; attempt++)
                {
                    try
                    {
                        File.Delete(file);
                        removed = true;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                        or System.NotSupportedException)
                    {
                        if (attempt == 4)
                        {
                            failed++; // 仍占用:文件与库行都保留,回收站里可重试。
                        }
                        else
                        {
                            await Task.Delay(60);
                        }
                    }
                }

                if (removed)
                {
                    purgable.Add(asset.Id);
                }
            }

            var purged = await Task.Run(() => session.Store.PurgeDeleted(purgable));
            foreach (var id in purgable)
            {
                session.Thumbnails.Evict(id);
            }

            ClearSelection();
            _totalVisible = session.Store.CountDeleted();
            RefreshNavCount();
            StatusLine = Tr.F(Lang.Main.TrashPurgeDoneFormat, purged, _totalVisible)
                + (failed > 0 ? " " + Tr.F(Lang.Main.TrashPurgeFailedFormat, failed) : string.Empty);
            if (_activeHealthIds is not null)
            {
                await LoadHealthWindowAsync();
            }
            else
            {
                ResetWindow();
                await LoadNextPageAsync();
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>选中项隐藏:退出默认浏览与体检,「已隐藏」筛选可找回;可撤销(M39e)。</summary>
    public async Task HideSelectedAsync()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0 || _trashMode || _hiddenMode)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => session.Store.SetHidden(ids, hidden: true));
            foreach (var id in ids)
            {
                session.Thumbnails.Evict(id);
            }

            PushUndo(new UndoEntry(
                Tr.F(Lang.Vm.HideEntryFormat, ids.Count),
                () => session.Store.SetHidden(ids, hidden: false),
                () => session.Store.SetHidden(ids, hidden: true)));

            ClearSelection();
            _totalVisible = session.Store.CountVisibleAssets();
            StatusLine = Tr.F(Lang.Vm.HiddenDoneFormat, ids.Count);
            ResetWindow();
            await LoadNextPageAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>取消隐藏(「已隐藏」筛选里选中后用):恢复默认可见;可撤销。</summary>
    public async Task UnhideSelectedAsync()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0 || !_hiddenMode)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => session.Store.SetHidden(ids, hidden: false));
            PushUndo(new UndoEntry(
                Tr.F(Lang.Vm.UnhideEntryFormat, ids.Count),
                () => session.Store.SetHidden(ids, hidden: true),
                () => session.Store.SetHidden(ids, hidden: false)));

            ClearSelection();
            StatusLine = Tr.F(Lang.Vm.UnhiddenDoneFormat, ids.Count);
            ResetWindow();
            await LoadNextPageAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>排序循环:拍摄↓ → 拍摄↑ → 名称 A-Z → 名称 Z-A → 大→小 → 小→大 → 类型 → 拍摄↓。</summary>
    public async Task CycleSortAsync()
    {
        _sort = _sort switch
        {
            PhotoSort.CapturedDesc => PhotoSort.CapturedAsc,
            PhotoSort.CapturedAsc => PhotoSort.TitleAsc,
            PhotoSort.TitleAsc => PhotoSort.TitleDesc,
            PhotoSort.TitleDesc => PhotoSort.SizeDesc,
            PhotoSort.SizeDesc => PhotoSort.SizeAsc,
            PhotoSort.SizeAsc => PhotoSort.KindAsc,
            _ => PhotoSort.CapturedDesc,
        };
        await ApplySortAsync(_sort);
    }

    /// <summary>直达排序(顶栏菜单用)。</summary>
    public async Task SetSortAsync(PhotoSort sort)
    {
        _sort = sort;
        await ApplySortAsync(sort);
    }

    private async Task ApplySortAsync(PhotoSort sort)
    {
        SortLabel = sort switch
        {
            PhotoSort.CapturedDesc => Tr.R(Lang.Vm.SortCapturedDesc),
            PhotoSort.CapturedAsc => Tr.R(Lang.Vm.SortCapturedAsc),
            PhotoSort.TitleAsc => Tr.R(Lang.Vm.SortTitleAsc),
            PhotoSort.TitleDesc => Tr.R(Lang.Vm.SortTitleDesc),
            PhotoSort.SizeDesc => Tr.R(Lang.Vm.SortSizeDesc),
            PhotoSort.SizeAsc => Tr.R(Lang.Vm.SortSizeAsc),
            _ => Tr.R(Lang.Vm.SortType),
        };
        await ReloadAsync();
    }

    // —— 工具条筛选芯片(对齐原型 .toolbar):全部 / 照片 / 视频 / 收藏 / 旗标 ——

    /// <summary>当前点亮的筛选芯片(all/image/video/favorite/flag;回收站/隐藏等特殊态无芯片)。</summary>
    [ObservableProperty]
    public partial string ActiveFilterChip { get; set; } = "all";

    public bool IsFilterAllActive => ActiveFilterChip == "all";

    public bool IsFilterPhotosActive => ActiveFilterChip == "image";

    public bool IsFilterVideosActive => ActiveFilterChip == "video";

    public bool IsFilterFavoritesActive => ActiveFilterChip == "favorite";

    public bool IsFilterFlaggedActive => ActiveFilterChip == "flag";

    partial void OnActiveFilterChipChanged(string value)
    {
        OnPropertyChanged(nameof(IsFilterAllActive));
        OnPropertyChanged(nameof(IsFilterPhotosActive));
        OnPropertyChanged(nameof(IsFilterVideosActive));
        OnPropertyChanged(nameof(IsFilterFavoritesActive));
        OnPropertyChanged(nameof(IsFilterFlaggedActive));
    }

    /// <summary>按生效筛选状态推导芯片高亮(回收站/已隐藏不点亮任何芯片)。</summary>
    private void RefreshFilterChip()
    {
        ActiveFilterChip = _trashMode || _hiddenMode
            ? string.Empty
            : _favoriteFilter == true
                ? "favorite"
                : _flagFilter == 1
                    ? "flag"
                    : _kindFilter switch
                    {
                        AssetKind.Image => "image",
                        AssetKind.Video => "video",
                        _ => "all",
                    };
        UpdateHead();
    }

    /// <summary>工具条筛选芯片直达(全部/照片/视频/收藏/旗标)。</summary>
    public Task ApplyQuickFilterAsync(string filter) => filter switch
    {
        "image" => SetFilterAsync(AssetKind.Image, null, trash: false),
        "video" => SetFilterAsync(AssetKind.Video, null, trash: false),
        "favorite" => SetFilterAsync(null, favorite: true, trash: false),
        "flag" => SetFilterAsync(null, null, trash: false, flag: 1),
        _ => SetFilterAsync(null, null, trash: false),
    };

    // —— 主区页头(对齐原型 .head):eyebrow 静态,标题/描述随浏览状态切换 ——

    /// <summary>页头大标题(随当前浏览状态)。</summary>
    [ObservableProperty]
    public partial string HeadTitle { get; set; } = Tr.R(Lang.Main.HeadTitleGallery);

    /// <summary>页头描述行(随当前浏览状态)。</summary>
    [ObservableProperty]
    public partial string HeadDesc { get; set; } = Tr.R(Lang.Main.HeadDescGallery);

    /// <summary>按生效状态推导页头文案;切状态/切语言后调 <see cref="UpdateHead" />。</summary>
    private (string Title, string Desc) ComputeHead()
    {
        if (InVaultMode)
        {
            return (Tr.R(Lang.Main.HeadTitleVault), Tr.R(Lang.Main.HeadDescVault));
        }

        if (InAlbumsMode)
        {
            return (Tr.R(Lang.Main.HeadTitleAlbums), Tr.R(Lang.Main.AlbumsPageHint));
        }

        if (InHealthSummary || InHealthMode)
        {
            return (Tr.R(Lang.Main.HeadTitleHealth), Tr.R(Lang.Main.HeadDescHealth));
        }

        if (IsTimelineMode)
        {
            return (Tr.R(Lang.Main.HeadTitleTimeline), Tr.R(Lang.Main.HeadDescTimeline));
        }

        if (InPeopleMode)
        {
            return (Tr.R(Lang.Main.HeadTitlePeople), Tr.R(Lang.Main.HeadDescPeople));
        }

        if (InSceneMode)
        {
            return (Tr.R(Lang.Main.HeadTitleScenes), Tr.R(Lang.Main.HeadDescScenes));
        }

        if (IsTrashMode)
        {
            return (Tr.R(Lang.Main.HeadTitleTrash), Tr.R(Lang.Main.HeadDescTrash));
        }

        if (IsHiddenMode)
        {
            return (Tr.R(Lang.Main.HeadTitleHidden), Tr.R(Lang.Main.HeadDescHidden));
        }

        if (_favoriteFilter == true)
        {
            return (Tr.R(Lang.Main.HeadTitleFavorites), Tr.R(Lang.Main.HeadDescFavorites));
        }

        return (Tr.R(Lang.Main.HeadTitleGallery), Tr.R(Lang.Main.HeadDescGallery));
    }

    /// <summary>刷新页头(状态切换与语言切换后调用)。</summary>
    private void UpdateHead()
    {
        var (title, desc) = ComputeHead();
        HeadTitle = title;
        HeadDesc = desc;
    }

    /// <summary>「＋ 添加文件夹」导入:递归枚举受支持的媒体文件,复制导入(自动查重)。</summary>
    public async Task ImportFolderFromPickerAsync(string folder)
    {
        if (_session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstDrop);
            return;
        }

        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => CView.Core.Media.AssetKindExtensions.FromExtension(Path.GetExtension(file)) is not null)
            .Take(2000)
            .ToList();
        if (files.Count == 0)
        {
            StatusLine = Tr.R(Lang.Main.AddFolderEmpty);
            return;
        }

        await ImportFilesAsync(files);
    }

    /// <summary>直达筛选(顶栏菜单用):状态 = 类型 + 收藏 + 回收站(+ 已隐藏)。</summary>
    public async Task SetFilterAsync(AssetKind? kind, bool? favorite, bool trash,
        int? ratingMin = null, int? flag = null, string? label = null, bool hidden = false)
    {
        _kindFilter = kind;
        _favoriteFilter = favorite;
        _trashMode = trash;
        _ratingMin = ratingMin;
        _flagFilter = flag;
        _labelFilter = label;
        _hiddenMode = hidden;
        _activeDay = null;
        _searchFrom = 0;
        _searchTo = 0;
        IsTrashMode = trash;
        IsHiddenMode = hidden;
        FilterLabel = ComposeFilterLabel();
        RefreshFilterChip();
        await ReloadAsync();
    }

    /// <summary>筛选标签 = 基础状态 + 评分/旗标/色标附加条件。</summary>
    private string ComposeFilterLabel()
    {
        var basic = _trashMode
            ? Tr.R(Lang.Vm.FilterTrashLabel)
            : _hiddenMode
                ? Tr.R(Lang.Vm.FilterHiddenLabel)
                : _favoriteFilter == true
                ? Tr.R(Lang.Vm.FilterFavLabel)
                : _kindFilter switch
                {
                    AssetKind.Image => Tr.R(Lang.Vm.FilterPhotosLabel),
                    AssetKind.Video => Tr.R(Lang.Vm.FilterVideosLabel),
                    _ => Tr.R(Lang.Vm.FilterAllLabel),
                };
        var extras = new List<string>();
        if (_ratingMin is { } rating)
        {
            extras.Add(Tr.F(Lang.Vm.FilterRatingFormat, rating));
        }

        if (_flagFilter is { } flag)
        {
            extras.Add(Tr.R(flag == 1 ? Lang.Vm.FilterFlagged : Lang.Vm.FilterUnflagged));
        }

        if (_labelFilter is { Length: > 0 } label)
        {
            extras.Add(Tr.F(Lang.Vm.FilterColorFormat, label));
        }

        return extras.Count == 0 ? basic : Tr.F(Lang.Vm.FilterJoinFormat, basic, string.Join("+", extras));
    }

    /// <summary>直达时间(顶栏菜单用);-1 = 全部时间,否则 Months 下标。</summary>
    public async Task SetMonthAsync(int cursor)
    {
        if (cursor < 0)
        {
            _monthCursor = -1;
            _activeMonth = null;
            MonthLabel = Tr.R(Lang.Vm.TimeAll);
        }
        else if (cursor <= Months.Count - 1)
        {
            _monthCursor = cursor;
            var (month, count) = Months[cursor];
            _activeMonth = month;
            MonthLabel = Tr.F(Lang.Vm.TimeMonthFormat, month[..4], month[5..], count);
        }
        _activeDay = null;

        await ReloadAsync();
    }

    /// <summary>直达网格形态(顶栏菜单用)。</summary>
    public async Task SetGridModeAsync(GridMode mode)
    {
        _gridMode = mode;
        RefreshGridModeLabel();
        await ReloadAsync();
    }

    /// <summary>类型筛选循环:全部 → 照片 → 视频 → 收藏 → 回收站 → 全部。</summary>
    public async Task CycleFilterAsync()
    {
        // 状态推进:全部(null,null,非回收站) → 照片 → 视频 → 收藏 → 回收站 → 回到全部。
        // 评分/旗标/色标附加条件随循环一起清掉(它们由筛选菜单单独设置)。
        _ratingMin = null;
        _flagFilter = null;
        _labelFilter = null;
        if (_trashMode)
        {
            _trashMode = false;
            _kindFilter = null;
            _favoriteFilter = null;
        }
        else if (_favoriteFilter == true)
        {
            _favoriteFilter = null;
            _trashMode = true;
        }
        else if (_kindFilter is null)
        {
            _kindFilter = AssetKind.Image;
        }
        else if (_kindFilter == AssetKind.Image)
        {
            _kindFilter = AssetKind.Video;
        }
        else
        {
            _kindFilter = null;
            _favoriteFilter = true;
        }

        IsTrashMode = _trashMode;
        FilterLabel = ComposeFilterLabel();
        RefreshFilterChip();
        await ReloadAsync();
    }

    /// <summary>时间轴循环:全部 → 最新月 → 次新 → … → 全部。</summary>
    public async Task CycleMonthAsync()
    {
        if (Months.Count == 0)
        {
            return;
        }

        _monthCursor = _monthCursor + 1 > Months.Count - 1 ? -1 : _monthCursor + 1;
        if (_monthCursor < 0)
        {
            _activeMonth = null;
            MonthLabel = Tr.R(Lang.Vm.TimeAll);
        }
        else
        {
            var (month, count) = Months[_monthCursor];
            _activeMonth = month;
            MonthLabel = Tr.F(Lang.Vm.TimeMonthFormat, month[..4], month[5..], count);
        }
        _activeDay = null;

        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ApplyFiltersAsync() => await ReloadAsync();

    /// <summary>网格形态循环:方形 → 比例 → 列表;重载后按新模式重排。</summary>
    public async Task CycleGridModeAsync()
    {
        _gridMode = _gridMode switch
        {
            GridMode.Square => GridMode.Aspect,
            GridMode.Aspect => GridMode.Waterfall,
            GridMode.Waterfall => GridMode.List,
            _ => GridMode.Square,
        };
        RefreshGridModeLabel();
        await ReloadAsync();
    }

    private IEnumerable<PhotoCellViewModel> VisibleCells() =>
        Rows.SelectMany(row => row.Cells).Where(cell => cell is not null).Select(cell => cell!);

    /// <summary>选中快照:优先取留档(跨相簿切换/重载),否则取当前勾选。</summary>
    private IEnumerable<string> GetSelectedIds() =>
        _pendingSelectionIds ?? VisibleCells().Where(cell => cell.IsSelected).Select(cell => cell.Asset.Id);

    /// <summary>当前选中数量(框选暂存或网格勾选统一计数);选中浮条显隐用。</summary>
    [ObservableProperty]
    public partial int SelectionCount { get; private set; }

    /// <summary>情境操作条:体检/回收站/隐藏模式或存在选中时显示。</summary>
    [ObservableProperty]
    public partial bool ShowContextStrip { get; set; }

    public bool HasSelection => SelectionCount > 0;

    /// <summary>「已选 N 张」文案(按当前语言格式化)。</summary>
    [ObservableProperty]
    public partial string SelectionText { get; private set; } = string.Empty;

    partial void OnSelectionCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasSelection));
        SelectionText = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            Tr.R(Lang.Main.SelectionCountFormat), value);
    }

    /// <summary>由视图定时刷新(框选/勾选两条选择路径统一计数)。</summary>
    public void RefreshSelectionState()
    {
        var count = _pendingSelectionIds?.Count ?? VisibleCells().Count(cell => cell.IsSelected);
        if (SelectionCount != count)
        {
            SelectionCount = count;
        }

        var strip = InHealthMode || IsTrashMode || IsHiddenMode || HasSelection;
        if (ShowContextStrip != strip)
        {
            ShowContextStrip = strip;
        }
    }

    /// <summary>刷新智能相簿芯片。</summary>
    private void RefreshSmartAlbums()
    {
        SmartAlbums.Clear();
        foreach (var rule in _session?.Store.GetSmartAlbums() ?? [])
        {
            SmartAlbums.Add(new SmartAlbumItemViewModel(rule,
                a => _ = ApplySmartAlbumAsync(a),
                a => DeleteSmartAlbumById(a.Rule.Id)));
        }
    }

    /// <summary>标高亮:按相簿 Id / 智能规则 Id 刷芯片选中态。</summary>
    private void MarkCurrentAlbum(string? albumId, string? smartRuleId)
    {
        foreach (var album in Albums)
        {
            album.IsCurrent = album.Id == albumId;
        }

        foreach (var smart in SmartAlbums)
        {
            smart.IsCurrent = smart.Rule.Id == smartRuleId;
        }
    }

    /// <summary>把当前筛选/排序状态存为智能相簿。</summary>
    [RelayCommand]
    private async Task SaveSmartAlbumAsync()
    {
        var name = NewSmartAlbumName.Trim();
        if (name.Length == 0 || _session is null)
        {
            return;
        }

        var id = _session.Store.CreateSmartAlbum(
            name, _kindFilter, _favoriteFilter, NullIfEmpty(_activeKeyword),
            NullIfEmpty(_activeMonth), _sort, _ratingMin, _flagFilter, _labelFilter);
        NewSmartAlbumName = string.Empty;
        RefreshSmartAlbums();
        StatusLine = Tr.F(Lang.Vm.SmartAlbumSavedFormat, name);
        await Task.CompletedTask;
    }

    // —— 顶栏收纳菜单的对话框请求:VM 发事件,窗口弹名字输入框 —— /

    /// <summary>请求弹「新建相簿」对话框;窗口订阅后取名字回调 ConfirmCreateAlbumAsync。</summary>
    public event EventHandler? AlbumCreateRequested;

    [RelayCommand]
    private void RequestCreateAlbum() => AlbumCreateRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>确认新建相簿(对话框回填的名字)。</summary>
    public Task ConfirmCreateAlbumAsync(string name)
    {
        NewAlbumName = name;
        return CreateAlbumAsync();
    }

    /// <summary>请求弹「存为智能相簿」对话框。</summary>
    public event EventHandler? SmartAlbumSaveRequested;

    [RelayCommand]
    private void RequestSaveSmartAlbum() => SmartAlbumSaveRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>确认存为智能相簿。</summary>
    public Task ConfirmSaveSmartAlbumAsync(string name)
    {
        NewSmartAlbumName = name;
        return SaveSmartAlbumCommand.ExecuteAsync(null);
    }

    // —— 右键菜单直达命令(菜单行只有 Command,没有 Click) —— /

    [RelayCommand]
    private Task OpenSelectedMenu() => OpenSelectedAsync();

    [RelayCommand]
    private void FavoriteSelectedMenu() => ToggleFavoriteSelected();

    [RelayCommand]
    private void KeywordSelectedMenu() => ToggleKeywordSelected();

    [RelayCommand]
    private Task RestoreSelectedMenu() => RestoreSelectedAsync();

    [RelayCommand]
    private Task DeleteSelectedMenu() => DeleteSelectedAsync();

    // —— 评分 / 旗标 / 色标 菜单直达 —— /

    [RelayCommand]
    private void RateSelectedMenu(string rating) =>
        SetRatingSelected(int.TryParse(rating, out var value) ? value : 0);

    [RelayCommand]
    private void Rate0SelectedMenu() => SetRatingSelected(0);

    [RelayCommand]
    private void Rate1SelectedMenu() => SetRatingSelected(1);

    [RelayCommand]
    private void Rate2SelectedMenu() => SetRatingSelected(2);

    [RelayCommand]
    private void Rate3SelectedMenu() => SetRatingSelected(3);

    [RelayCommand]
    private void Rate4SelectedMenu() => SetRatingSelected(4);

    [RelayCommand]
    private void Rate5SelectedMenu() => SetRatingSelected(5);

    [RelayCommand]
    private void FlagSelectedMenu() => ToggleFlagSelected();

    [RelayCommand]
    private void LabelRedSelectedMenu() => SetLabelSelected("red");

    [RelayCommand]
    private void LabelOrangeSelectedMenu() => SetLabelSelected("orange");

    [RelayCommand]
    private void LabelGreenSelectedMenu() => SetLabelSelected("green");

    [RelayCommand]
    private void LabelBlueSelectedMenu() => SetLabelSelected("blue");

    [RelayCommand]
    private void LabelClearSelectedMenu() => SetLabelSelected(string.Empty);

    [RelayCommand]
    private void LabelSelectedMenu(string label) => SetLabelSelected(label);

    /// <summary>应用智能相簿规则(芯片点击)。</summary>
    public async Task ApplySmartAlbumAsync(SmartAlbumItemViewModel? item)
    {
        var rule = item?.Rule;
        if (item is null || rule is null)
        {
            StatusLine = Tr.R(Lang.Vm.SmartAlbumRuleInvalid);
            return;
        }

        _kindFilter = rule.Kind;
        _favoriteFilter = rule.Favorite;
        _activeKeyword = rule.Keyword ?? string.Empty;
        Keyword = _activeKeyword;
        _activeMonth = rule.Month;
        _sort = rule.Sort;
        _ratingMin = rule.RatingMin;
        _flagFilter = rule.Flag;
        _labelFilter = rule.Label;
        FilterLabel = ComposeFilterLabel();
        RefreshFilterChip();
        SelectedAlbumId = null;
        AlbumLabel = Tr.F(Lang.Vm.AlbumSmartFormat, rule.Name);
        MarkCurrentAlbum(null, rule.Id);
        await ReloadAsync();
    }

    private void DeleteSmartAlbumById(string id)
    {
        _session?.Store.DeleteSmartAlbum(id);
        RefreshSmartAlbums();
    }

    /// <summary>切图库:先清网格态 → 壳层建会话装模块 → 图库侧监听与相簿就绪。</summary>
    protected override void SwitchLibrary(string photoRoot)
    {
        _pendingSelectionIds = null;
        _anchor = null;
        _undoStack.Clear();
        _redoStack.Clear();
        RefreshUndoLabels();
        _trashMode = false;
        IsTrashMode = false;
        ResetWindow();
        StopWatching();
        base.SwitchLibrary(photoRoot);
        _reachedEnd = false;
        _activeHealthIds = null;
        _activeHealthKind = null;
        HealthGroups.Clear();
        HealthLabel = Tr.R(Lang.Vm.Health);
        OnPropertyChanged(nameof(HasHealthGroups));
        StartWatching(photoRoot);
        RefreshAlbums();
        RefreshSmartAlbums();
        _activeAlbumId = null;
        SelectedAlbumId = null;
        AlbumLabel = Tr.R(Lang.Vm.AlbumAllLabel);
    }

    /// <summary>模块随图库重建:CViewer 只装配图库 AI(工具面 = 图库模块)。</summary>
    protected override void ConstructModules()
    {
        var session = _session!;
        var aiTools = new CView.Infrastructure.Intelligence.AiTools(
            session.Store, session.PhotoRoot, progress: session.Playback, playFile: PlayFile);
        _aiTools = aiTools;
        AiModule = new AiViewModel(aiTools, _settings, ProductToolModules(), ProductWelcomeCases(),
            defaultApprovalMode: Product.DefaultAiApproval);
        OnPropertyChanged(nameof(AiModule));
    }

    // —— 文件监听:图库根目录有动静自动重扫 ——
    //
    // 适配器已把连环事件去抖成一次触发;这里再挡住「忙时积压、闲时补一刀」:
    // 扫描只读照片目录(元数据在旁挂数据区),不会自反馈成事件风暴。

    private void StartWatching(string photoRoot)
    {
        try
        {
            var watcher = new CView.Infrastructure.Platform.FileSystemWatcherAdapter(
                excludedTopDirectories: ["CloudCache"]);
            watcher.Changed += OnLibraryFileChanged;
            watcher.Watch(photoRoot, recursive: true);
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException
            or System.ComponentModel.Win32Exception)
        {
            // 监听是锦上添花:路径不可监听(网络盘等)就退回手动重扫。
            _watcher = null;
            StatusLine = Tr.R(Lang.Vm.WatchUnsupported);
        }
    }

    private void StopWatching()
    {
        if (_watcher is not { } watcher)
        {
            return;
        }

        watcher.Changed -= OnLibraryFileChanged;
        watcher.Dispose();
        _watcher = null;
    }

    private void OnLibraryFileChanged(object? sender, string path) =>
        _ = AutoRescanAsync();

    /// <summary>监听触发的静默重扫:忙中跳过(手动操作结束时自然再触发),闲时才动。</summary>
    private async Task AutoRescanAsync()
    {
        if (_session is null || IsBusy || Interlocked.Exchange(ref _autoRescanning, 1) == 1)
        {
            return;
        }

        try
        {
            await Task.Delay(200);
            var session = _session;
            if (session is null || IsBusy)
            {
                return;
            }

            // 对账是全量 upsert,Upserted 不代表有变化;用前后计数判断要不要出声。
            var beforeVisible = session.Store.CountVisibleAssets();
            var beforeDeleted = session.Store.CountDeleted();
            var report = await session.Scanner.ScanAsync(session.PhotoRoot, session.Store);
            _totalVisible = session.Store.CountVisibleAssets();
            var afterDeleted = session.Store.CountDeleted();
            RefreshMonths();
            ResetWindow();
            await LoadNextPageAsync();
            RefreshNavCount();
            if (beforeVisible != _totalVisible || beforeDeleted != afterDeleted)
            {
                StatusLine = Tr.F(Lang.Vm.AutoSyncFormat, report.Upserted, afterDeleted - beforeDeleted, _totalVisible);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            StatusLine = Tr.F(Lang.Vm.AutoSyncFailedFormat, ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _autoRescanning, 0);
        }
    }

    // —— 体检:模糊 / 超大视频 / 相似 / 重复 / 损坏 ——

    /// <summary>体检结论芯片行。</summary>
    public ObservableCollection<HealthGroupViewModel> HealthGroups { get; } = new();

    public bool HasHealthGroups => HealthGroups.Count > 0;

    [ObservableProperty]
    public partial string HealthLabel { get; set; } = Tr.R(Lang.Vm.Health);

    partial void OnHealthLabelChanged(string value) => OnPropertyChanged(nameof(InHealthMode));

    /// <summary>是否正浏览某个体检分组(芯片行显示「退出浏览」)。</summary>
    public bool InHealthMode => _activeHealthIds is not null;

    /// <summary>当前浏览的体检分组(null = 正常浏览);体检组里删除会实时刷新张数。</summary>
    private IReadOnlyList<string>? _activeHealthIds;
    private string? _activeHealthKind;

    // —— 体检汇总页(对齐原型「图库体检」页):结果卡片,点卡片进组浏览 ——

    /// <summary>打开体检汇总页(侧栏「图库体检」):没有结果先跑一遍。</summary>
    [RelayCommand]
    public async Task OpenHealthSummaryAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstHealth);
            return;
        }

        ExitBrowseModes();
        InHealthSummary = true;
        if (HealthGroups.Count == 0)
        {
            await RunHealthScanAsync();
        }
    }

    public void CloseHealthSummary() => InHealthSummary = false;

    /// <summary>点结果卡:关汇总页进该组浏览墙(组内可一键保留/删除)。</summary>
    public async Task BrowseHealthGroupAsync(HealthGroupViewModel group)
    {
        InHealthSummary = false;
        await OpenHealthGroupAsync(group);
    }

    /// <summary>跑一遍体检;结果落在芯片行,不自动切走当前视图。</summary>
    [RelayCommand]
    public async Task RunHealthScanAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Vm.OpenGalleryFirstHealth);
            return;
        }

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var scanner = new CView.Infrastructure.Scanning.HealthScanner(session.Store, session.PhotoRoot);
            var progress = new Progress<CView.Infrastructure.Scanning.HealthProgress>(p =>
                StatusLine = Tr.F(Lang.Vm.HealthProgressFormat, p.Phase, p.Scanned, p.Total));
            var report = await Task.Run(
                () => scanner.Run(progress: progress),
                CancellationToken.None);

            foreach (var group in HealthGroups)
            {
                group.UnloadThumbs();
            }

            HealthGroups.Clear();
            foreach (var group in report.Groups)
            {
                var item = new HealthGroupViewModel(group.Kind, group.Title, group.AssetIds,
                    g => _ = OpenHealthGroupAsync(g), group.KeepId);
                var records = session.Store.GetAssetsByIds(group.AssetIds);
                item.UpdateLive(records.Count);
                item.SetThumbs(records.Take(3).ToList());
                HealthGroups.Add(item);
            }

            // 占比条按最大组归一;样张统一 Tiny 渲染。
            var maxCount = HealthGroups.Count == 0 ? 0 : HealthGroups.Max(g => g.LiveCount);
            foreach (var group in HealthGroups)
            {
                group.SetBar(group.LiveCount, maxCount);
                group.LoadThumbs(session.Thumbnails);
            }

            OnPropertyChanged(nameof(HasHealthGroups));
            OnPropertyChanged(nameof(CanKeepHealthRecommended));
            OnPropertyChanged(nameof(HealthKeepLabel));

            StatusLine = report.Groups.Sum(g => g.AssetIds.Count) == 0
                ? Tr.F(Lang.Vm.HealthCleanFormat, report.Scanned, report.FingerprintsAdded)
                : Tr.F(Lang.Vm.HealthFindingsFormat, report.Groups.Sum(g => g.AssetIds.Count), report.FingerprintsAdded);
            if (_activeHealthIds is not null)
            {
                await OpenHealthGroupAsync(HealthGroups.FirstOrDefault(g => g.Kind == _activeHealthKind));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusLine = Tr.F(Lang.Vm.HealthFailedFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // —— 时间轴总览(M39f):年 → 月 → 日三层卡片,点日进入当天浏览 ——

    /// <summary>时间轴总览覆盖层开关。</summary>
    [ObservableProperty]
    public partial bool IsTimelineMode { get; private set; }

    partial void OnIsTimelineModeChanged(bool value) => UpdateHead();

    /// <summary>时间轴当前层:双 null = 年层;仅年 = 月层;年+月 = 日层。</summary>
    [ObservableProperty]
    public partial string? TimelineYear { get; private set; }

    [ObservableProperty]
    public partial string? TimelineMonth { get; private set; }

    public ObservableCollection<TimelineCardViewModel> TimelineCards { get; } = new();

    public bool HasTimelineCards => TimelineCards.Count > 0;

    /// <summary>层标题:年层「时间轴」;月层 = 年份;日层 = 月份。</summary>
    public string TimelineLevelLabel => TimelineMonth ?? TimelineYear ?? Tr.R(Lang.Vm.TimelineTitle);

    /// <summary>进入时间轴总览(年层)。</summary>
    [RelayCommand]
    public async Task EnterTimelineAsync()
    {
        if (_session is null)
        {
            return;
        }

        IsTimelineMode = true;
        TimelineYear = null;
        TimelineMonth = null;
        await LoadTimelineLevelAsync();
    }

    /// <summary>点卡片下钻/点日进入当天浏览;Tag 形如 "year:2024"/"month:2024-05"/"day:2024-05-12"。</summary>
    [RelayCommand]
    public async Task OpenTimelineCardAsync(string? tapKey)
    {
        if (!IsTimelineMode || tapKey is null)
        {
            return;
        }

        var separator = tapKey.IndexOf(':');
        if (separator <= 0)
        {
            return;
        }

        var level = tapKey[..separator];
        var key = tapKey[(separator + 1)..];
        switch (level)
        {
            case "year":
                TimelineYear = key;
                await LoadTimelineLevelAsync();
                break;
            case "month":
                TimelineMonth = key;
                await LoadTimelineLevelAsync();
                break;
            case "day":
                await OpenTimelineDayAsync(key);
                break;
        }
    }

    /// <summary>返回上一层;年层再退即关闭时间轴。</summary>
    [RelayCommand]
    public async Task TimelineBackAsync()
    {
        if (TimelineMonth is not null)
        {
            TimelineMonth = null;
            await LoadTimelineLevelAsync();
        }
        else if (TimelineYear is not null)
        {
            TimelineYear = null;
            await LoadTimelineLevelAsync();
        }
        else
        {
            await CloseTimelineAsync();
        }
    }

    /// <summary>关闭时间轴回常规浏览(保留现有筛选状态)。</summary>
    [RelayCommand]
    public async Task CloseTimelineAsync()
    {
        IsTimelineMode = false;
        UnloadTimelineCards();
    }

    /// <summary>点日卡:退出时间轴,常规浏览锁定到当天(Day 筛选下推)。</summary>
    private async Task OpenTimelineDayAsync(string day)
    {
        IsTimelineMode = false;
        UnloadTimelineCards();
        _activeDay = day;
        _activeMonth = null;
        _monthCursor = -1;
        FilterLabel = Tr.F(Lang.Vm.BrowseDayFormat, day);
        ResetWindow();
        await LoadNextPageAsync();
    }

    private async Task LoadTimelineLevelAsync()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        OnPropertyChanged(nameof(TimelineLevelLabel));
        var year = TimelineYear;
        var month = TimelineMonth;
        var store = session.Store;
        var rows = await Task.Run(() =>
        {
            if (month is { Length: > 0 })
            {
                return store.GetDayCounts(month)
                    .Select(d => (Title: d.Day, Count: d.Count, Samples: store.GetTimelineSampleAssets(null, month, d.Day)))
                    .ToList();
            }

            if (year is { Length: > 0 })
            {
                return store.GetMonthCounts()
                    .Where(m => m.Month.StartsWith(year, StringComparison.Ordinal))
                    .Select(m => (Title: m.Month, Count: m.Count, Samples: store.GetTimelineSampleAssets(year, m.Month, null)))
                    .ToList();
            }

            return store.GetYearCounts()
                .Select(y => (Title: y.Year, Count: y.Count, Samples: store.GetTimelineSampleAssets(y.Year, null, null)))
                .ToList();
        });

        var level = month is { Length: > 0 } ? "day" : year is { Length: > 0 } ? "month" : "year";
        UnloadTimelineCards();
        foreach (var (title, count, samples) in rows)
        {
            var card = new TimelineCardViewModel(level, title, title, count, samples);
            foreach (var sample in card.Samples)
            {
                sample.LoadThumbnail(session.Thumbnails);
            }

            TimelineCards.Add(card);
        }

        OnPropertyChanged(nameof(HasTimelineCards));
    }

    private void UnloadTimelineCards()
    {
        foreach (var card in TimelineCards)
        {
            card.Unload();
        }

        TimelineCards.Clear();
        OnPropertyChanged(nameof(HasTimelineCards));
    }

    /// <summary>进入某体检分组的浏览模式(null = 退出回常规视图)。</summary>
    public async Task OpenHealthGroupAsync(HealthGroupViewModel? group)
    {
        if (_session is null)
        {
            return;
        }

        if (group is null)
        {
            _activeHealthIds = null;
            _activeHealthKind = null;
            HealthLabel = Tr.R(Lang.Vm.Health);
            UpdateHead();
            await ReloadAsync();
            return;
        }

        _activeHealthIds = group.AssetIds;
        _activeHealthKind = group.Kind;
        OnPropertyChanged(nameof(CanKeepHealthRecommended));
        OnPropertyChanged(nameof(HealthKeepLabel));
        UpdateHead();
        await LoadHealthWindowAsync();
    }

    /// <summary>当前体检组是否支持「保留推荐」(查重组且有建议保留张,副本 ≥1 张)。</summary>
    public bool CanKeepHealthRecommended
    {
        get
        {
            var group = HealthGroups.FirstOrDefault(g => g.Kind == _activeHealthKind);
            return group?.KeepId is not null && _activeHealthIds is { Count: > 1 };
        }
    }

    /// <summary>保留推荐按钮文案(带副本张数;本地化)。</summary>
    public string HealthKeepLabel
    {
        get
        {
            var group = HealthGroups.FirstOrDefault(g => g.Kind == _activeHealthKind);
            var redundant = (_activeHealthIds?.Count ?? 0) - (group?.KeepId is null ? 0 : 1);
            return Tr.F(Lang.Vm.HealthKeepFormat, redundant);
        }
    }

    /// <summary>
    /// 保留建议张,其余副本一键软删除进回收站(与普通删除同管线,可撤销);随后刷新体检浏览窗。
    /// </summary>
    [RelayCommand]
    public async Task KeepHealthRecommendedAsync()
    {
        var session = _session;
        var group = HealthGroups.FirstOrDefault(g => g.Kind == _activeHealthKind);
        var keepId = group?.KeepId;
        if (session is null || keepId is null || _activeHealthIds is null)
        {
            return;
        }

        var redundant = _activeHealthIds.Where(id => id != keepId).ToList();
        if (redundant.Count == 0)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => session.Store.MarkDeleted(redundant));
            foreach (var id in redundant)
            {
                session.Thumbnails.Evict(id);
            }

            PushUndo(new UndoEntry(
                Tr.F(Lang.Vm.DeleteEntryFormat, redundant.Count),
                () => session.Store.RestoreDeleted(redundant),
                () => session.Store.MarkDeleted(redundant)));

            _totalVisible = session.Store.CountVisibleAssets();
            StatusLine = Tr.F(Lang.Vm.HealthKeepDoneFormat, redundant.Count);
            await LoadHealthWindowAsync();
            OnPropertyChanged(nameof(CanKeepHealthRecommended));
            OnPropertyChanged(nameof(HealthKeepLabel));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>把体检分组的资产装进窗口(按体检顺序,不分月份头)。</summary>
    private async Task LoadHealthWindowAsync()
    {
        var session = _session!;
        var item = HealthGroups.FirstOrDefault(g => g.Kind == _activeHealthKind);
        if (item is null || _activeHealthIds is null)
        {
            await OpenHealthGroupAsync(null);
            return;
        }

        var records = await Task.Run(() => session.Store.GetAssetsByIds(_activeHealthIds.ToList()));
        if (records.Count == 0)
        {
            // 整组都被清掉了:退出体检浏览。
            _activeHealthIds = null;
            _activeHealthKind = null;
            HealthLabel = Tr.R(Lang.Vm.Health);
            await ReloadAfterMutationAsync();
            return;
        }

        item.UpdateLive(records.Count);
        ResetWindow();
        _reachedEnd = true; // 分组是快照全集,无续页。
        foreach (var asset in records)
        {
            AppendCell(new PhotoCellViewModel(asset));
        }

        _totalVisible = records.Count;
        HealthLabel = Tr.F(Lang.Vm.HealthViewFormat, item.Kind switch
        {
            "blur" => Tr.R(Lang.Vm.HealthBlur),
            "bigvideo" => Tr.R(Lang.Vm.HealthBigVideo),
            "similar" => Tr.R(Lang.Vm.HealthSimilar),
            "duplicate" => Tr.R(Lang.Vm.HealthDuplicate),
            _ => Tr.R(Lang.Vm.HealthCorrupt),
        }, records.Count);
        StatusLine = Tr.F(Lang.Vm.HealthBrowseFormat, records.Count);
        await Task.CompletedTask;
    }

    private async Task ScanAsync()
    {
        var session = _session!;
        var progress = new Progress<ScanReport>(report =>
            StatusLine = Tr.F(Lang.Vm.ScanProgressFormat, report.Upserted));
        var report = await session.Scanner.ScanAsync(session.PhotoRoot, session.Store, progress);
        _totalVisible = session.Store.CountVisibleAssets();
        RefreshMonths();
        StatusLine = Tr.F(Lang.Vm.ScanDoneFormat, report.Upserted, report.Removed, _totalVisible);
    }

    private async Task LoadNextPageAsync()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        // 回收站视图:按删除时间倒序,不带月份分组。
        IReadOnlyList<CView.Core.Media.AssetRecord> page;
        if (_trashMode)
        {
            page = await Task.Run(() => session.Store.QueryDeletedPage(_offset, PageSize));
        }
        else
        {
            page = await Task.Run(() => session.Store.QueryPage(new AssetQuery(
                _offset, PageSize, _kindFilter, _favoriteFilter,
                NullIfEmpty(_activeKeyword), _sort, NullIfEmpty(_activeMonth),
                NullIfEmpty(_activeAlbumId), _ratingMin, _flagFilter, _labelFilter,
                Hidden: _hiddenMode, Day: NullIfEmpty(_activeDay),
                CapturedFrom: _searchFrom, CapturedTo: _searchTo)));
        }

        if (page.Count == 0)
        {
            _reachedEnd = true;
            return;
        }

        // 无月筛选且按拍摄时间排序时,按月插入分组头行(时间轴的文字层)。
        var monthMode = string.IsNullOrEmpty(_activeMonth) &&
                        _sort is PhotoSort.CapturedDesc or PhotoSort.CapturedAsc;
        var lastMonth = _lastHeaderMonth;
        foreach (var asset in page)
        {
            if (monthMode)
            {
                var captured = DateTimeOffset.FromUnixTimeSeconds(asset.CapturedAt).ToLocalTime();
                var monthKey = captured.ToString("yyyy-MM");
                if (monthKey != lastMonth)
                {
                    lastMonth = monthKey;
                    var count = Months.FirstOrDefault(m => m.Month == monthKey).Count;
                    Rows.Add(PhotoRowViewModel.MonthHeader(
                        Tr.F(Lang.Vm.MonthHeaderFormat, monthKey[..4], monthKey[5..], count)));
                }
            }

            var cell = new PhotoCellViewModel(asset);
            AppendCell(cell);
            if (_trashMode)
            {
                TrashListItems.Add(cell); // 回收站列表镜像(逐项恢复/永久删除)
                OnPropertyChanged(nameof(HasTrashItems));
            }
        }

        _lastHeaderMonth = monthMode ? lastMonth : _lastHeaderMonth;
        _offset += page.Count;
    }

    private void AppendCell(PhotoCellViewModel cell)
    {
        if (Rows.Count == 0 || Rows[^1].IsFull)
        {
            Rows.Add(new PhotoRowViewModel(ColumnsFor(_gridMode, _densityOffset)));
        }

        Rows[^1].Append(cell);
        cell.ApplyMode(_gridMode);
        cell.LoadThumbnail(_session!.Thumbnails);
        cell.OpenRequested += (_, _) => _ = OpenViewerAsync(cell);
        // 勾选变化时锚点跟走:方向键从最后勾选的格子出发。
        cell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PhotoCellViewModel.IsSelected) && cell.IsSelected)
            {
                _anchor = cell;
            }
        };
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
            PlayFile(cell.Asset.FileName, filePath);
            return;
        }

        var index = await Task.Run(() => session.Store.GetVisibleIndex(
            cell.Asset.Id, _sort, _kindFilter, _favoriteFilter,
            NullIfEmpty(_activeKeyword), _activeMonth, NullIfEmpty(_activeAlbumId)));
        ViewerReady?.Invoke(this, new ViewerViewModel(session, index));
    }

    // —— 相簿总览页(对齐原型「相簿」页):封面卡片网格,点卡片进相簿 ——

    /// <summary>相簿总览页卡片。</summary>
    public ObservableCollection<AlbumCardViewModel> AlbumCards { get; } = new();

    /// <summary>有相簿可展示(空态文案切换)。</summary>
    public bool HasAlbumCards => AlbumCards.Count > 0;

    /// <summary>打开相簿总览页(侧栏「相簿」):列出全部相簿封面卡。</summary>
    [RelayCommand]
    public Task OpenAlbumsAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = Tr.R(Lang.Main.NeedLibrary);
            return Task.CompletedTask;
        }

        ExitBrowseModes();
        InAlbumsMode = true;
        UnloadAlbumCards();
        foreach (var (id, name, count, coverAssetId) in session.Store.GetAlbums())
        {
            var cover = ResolveAlbumCover(session, id, coverAssetId);
            var card = new AlbumCardViewModel(id, name, count, cover, c => _ = OpenAlbumFromCardAsync(c));
            card.LoadCover(session.Thumbnails);
            AlbumCards.Add(card);
        }

        StatusLine = AlbumCards.Count == 0
            ? Tr.R(Lang.Main.AlbumsEmpty)
            : Tr.F(Lang.Main.AlbumPhotosFormat, AlbumCards.Sum(c => c.Count));
        OnPropertyChanged(nameof(HasAlbumCards));
        return Task.CompletedTask;
    }

    /// <summary>点卡片:关总览页进相簿(卡片 Tapped / Open 命令共用)。</summary>
    public async Task OpenAlbumFromCardAsync(AlbumCardViewModel card)
    {
        InAlbumsMode = false;
        UnloadAlbumCards();
        await OpenAlbumAsync(card.Id);
    }

    public void CloseAlbums()
    {
        InAlbumsMode = false;
        UnloadAlbumCards();
    }

    private void UnloadAlbumCards()
    {
        foreach (var card in AlbumCards)
        {
            card.Unload();
        }

        AlbumCards.Clear();
        OnPropertyChanged(nameof(HasAlbumCards));
    }

    /// <summary>相簿封面:指定封面资产;未指定取首个成员。</summary>
    private static AssetRecord? ResolveAlbumCover(ILibrarySession session, string albumId, string? coverAssetId)
    {
        if (coverAssetId is not null)
        {
            return session.Store.GetAssetsByIds([coverAssetId]).FirstOrDefault();
        }

        return session.Store.GetAlbumAssets(albumId).FirstOrDefault();
    }

    /// <summary>打开相簿(null = 全部)。</summary>
    public async Task OpenAlbumAsync(string? albumId)
    {
        _activeAlbumId = albumId;
        _lastHeaderMonth = null;
        SelectedAlbumId = albumId;
        var name = albumId is null
            ? Tr.R(Lang.Main.AlbumAll)
            : Albums.FirstOrDefault(a => a.Id == albumId)?.Name ?? Tr.R(Lang.Vm.AlbumFallback);
        AlbumLabel = Tr.F(Lang.Vm.AlbumNamedFormat, name);
        MarkCurrentAlbum(albumId, null);
        await ReloadAsync();
    }

    /// <summary>刷新相簿芯片(保留当前选中高亮依据 ID);芯片带封面(原型 .album-cover)。</summary>
    private void RefreshAlbums()
    {
        var selected = SelectedAlbumId;
        foreach (var album in Albums)
        {
            album.UnloadCover();
        }

        Albums.Clear();
        var session = _session;
        foreach (var (id, name, count, coverAssetId) in session?.Store.GetAlbums() ?? [])
        {
            var item = new AlbumItemViewModel(id, name, count,
                a => _ = OpenAlbumAsync(a.Id),
                a => DeleteAlbumById(a.Id))
            {
                IsCurrent = id == selected,
            };
            if (session is not null)
            {
                item.AttachCover(ResolveAlbumCover(session, id, coverAssetId));
                item.LoadCover(session.Thumbnails);
            }

            Albums.Add(item);
        }

        SelectedAlbumId = selected;
        RebuildNavItems();
    }

    [RelayCommand]
    public async Task CreateAlbumAsync()
    {
        var name = NewAlbumName.Trim();
        if (name.Length == 0 || _session is null)
        {
            return;
        }

        var id = _session.Store.CreateAlbum(name);
        NewAlbumName = string.Empty;
        RefreshAlbums();
        // 不切视图:保留当前网格与勾选,用户可直接「加入选中」。
        _activeAlbumId = id;
        SelectedAlbumId = id;
        AlbumLabel = Tr.F(Lang.Vm.AlbumNamedFormat, name);
        StatusLine = Tr.F(Lang.Vm.AlbumCreatedFormat, name);
    }

    [RelayCommand]
    private void DeleteSelectedAlbum()
    {
        var albumId = SelectedAlbumId;
        if (albumId is null || _session is null)
        {
            return;
        }

        DeleteAlbumById(albumId);
        StatusLine = Tr.R(Lang.Vm.AlbumDeleted);
    }

    private void DeleteAlbumById(string albumId)
    {
        _session?.Store.DeleteAlbum(albumId);
        RefreshAlbums();
        if (_activeAlbumId == albumId)
        {
            _ = OpenAlbumAsync(null);
        }
    }

    /// <summary>把选中资产加入当前相簿。</summary>
    [RelayCommand]
    public async Task AddSelectedToAlbumAsync()
    {
        var albumId = SelectedAlbumId;
        var ids = GetSelectedIds().ToList();
        if (albumId is null || ids.Count == 0)
        {
            StatusLine = ids.Count == 0 ? Tr.R(Lang.Vm.AddToAlbumSelectFirst) : Tr.R(Lang.Vm.AlbumChipFirst);
            return;
        }

        _session!.Store.AddToAlbum(albumId, ids);
        RefreshAlbums();
        StatusLine = Tr.F(Lang.Vm.AlbumAddedFormat, ids.Count);
        await Task.CompletedTask;
    }

    /// <summary>从当前相簿移除选中资产。</summary>
    [RelayCommand]
    public async Task RemoveSelectedFromAlbumAsync()
    {
        var albumId = SelectedAlbumId;
        var ids = GetSelectedIds().ToList();
        if (albumId is null || ids.Count == 0)
        {
            return;
        }

        _session!.Store.RemoveFromAlbum(albumId, ids);
        RefreshAlbums();
        StatusLine = Tr.F(Lang.Vm.AlbumRemovedFormat, ids.Count);
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (_session is null)
        {
            return;
        }

        // 常规视图操作一律退出体检浏览;回体检用芯片重进。
        _activeHealthIds = null;
        _activeHealthKind = null;
        HealthLabel = Tr.R(Lang.Vm.Health);
        _activeKeyword = Keyword.Trim();
        ResetWindow();
        _reachedEnd = false;
        IsBusy = true;
        try
        {
            await LoadNextPageAsync();
            _totalVisible = _trashMode
                ? _session.Store.CountDeleted()
                : _session.Store.CountVisibleAssets(
                    _kindFilter, _favoriteFilter, NullIfEmpty(_activeKeyword));
            StatusLine = Tr.F(_trashMode ? Lang.Vm.CountInTrashFormat : Lang.Vm.CountFormat, _totalVisible);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>扫描后刷新时间轴月份;游标指向保持"全部"。</summary>
    private void RefreshMonths()
    {
        Months.Clear();
        _monthCursor = -1;
        _activeMonth = null;
        MonthLabel = Tr.R(Lang.Vm.TimeAll);
        foreach (var (month, count) in _session?.Store.GetMonthCounts() ?? [])
        {
            Months.Add((month, count));
        }
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrEmpty(value) ? null : value;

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
        TrashListItems.Clear(); // 与 Rows 同生命周期(单元实例共用,位图只释放一次)
        OnPropertyChanged(nameof(HasTrashItems));
        _offset = 0;
        _totalVisible = 0;
        _lastHeaderMonth = null;
    }
}
