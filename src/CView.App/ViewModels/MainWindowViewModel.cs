using System.Collections.ObjectModel;
using CView.Core.Media;
using CView.Infrastructure.Data;
using CView.Infrastructure.Library;
using CView.Infrastructure.Interop;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Scanning;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;

namespace CView.App.ViewModels;

/// <summary>
/// 主外壳状态树:左侧模块导航(图库/电视/影院),右侧对应面板;
/// 排序/筛选/关键词在图库模块内;模块共用同一播放内核与续看库。
/// </summary>
public partial class MainWindowViewModel : ObservableObject
{
    private const int PageSize = 300;

    private readonly ILibrarySessionFactory _sessionFactory;
    private readonly Func<VideoPlayerSession> _playerFactory;
    private readonly SettingsStore _settings;
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    private ILibrarySession? _session;
    private CView.Infrastructure.Intelligence.AiTools? _aiTools;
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
    private string? _activeAlbumId;
    private int? _ratingMin;
    private int? _flagFilter;
    private string? _labelFilter;
    private List<string>? _pendingSelectionIds;
    private string? _lastHeaderMonth;
    private bool _trashMode;
    private PhotoCellViewModel? _anchor;

    // 图库级撤销/重做:删除/恢复/收藏/关键词四类操作入栈。
    private sealed record UndoEntry(string Description, Action Undo, Action Redo);
    private readonly List<UndoEntry> _undoStack = [];
    private readonly List<UndoEntry> _redoStack = [];

    public MainWindowViewModel(
        ILibrarySessionFactory sessionFactory,
        Func<VideoPlayerSession> playerFactory,
        SettingsStore settings)
    {
        _sessionFactory = sessionFactory;
        _playerFactory = playerFactory;
        _settings = settings;
        LocalLlm = new LocalLlmViewModel(new CView.Infrastructure.Intelligence.LocalLlmRuntime(), this);
        var mcpAudit = new CView.Infrastructure.Mcp.McpOperationAuditService();
        var mcpGate = new UiMcpConfirmationGate();
        var mcpDispatcher = new CView.Infrastructure.Mcp.CViewMcpToolDispatcher(
            () => _aiTools,
            () => _session?.PhotoRoot,
            () => Mcp.CommittedConfig.RequireConfirmation,
            mcpGate,
            mcpAudit);
        var mcpHost = new CView.Infrastructure.Mcp.CViewMcpServerHost(() => Mcp.CommittedConfig, mcpDispatcher);
        Mcp = new McpViewModel(settings, mcpHost, mcpGate);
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

    /// <summary>当前图库的网络存储库;没开图库为 null。</summary>
    public CView.Infrastructure.Cloud.CloudDatabase? Cloud => _session?.Cloud;

    /// <summary>当前图库的网络资源库;没开图库为 null。</summary>
    public CView.Infrastructure.Resources.ResourceDatabase? Resources => _session?.Resources;

    /// <summary>当前图库的播放进度库;没开图库为 null。</summary>
    public CView.Infrastructure.Playback.PlaybackProgressStore? Playback => _session?.Playback;

    /// <summary>应用级设置存取(影院读 TMDB Key)。</summary>
    public SettingsStore Settings => _settings;

    /// <summary>当前图库会话;没开图库为 null。</summary>
    public ILibrarySession? Session => _session;

    /// <summary>电视模块(开库后创建)。</summary>
    public TVViewModel? TvModule { get; private set; }

    /// <summary>影院模块(开库后创建)。</summary>
    public CinemaViewModel? CinemaModule { get; private set; }

    /// <summary>网络存储模块(开库后创建)。</summary>
    public CloudViewModel? CloudModule { get; private set; }

    /// <summary>网络资源模块(开库后创建)。</summary>
    public ResourceViewModel? ResourceModule { get; private set; }

    /// <summary>AI 助手模块(开库后创建,工具操作当前图库)。</summary>
    public AiViewModel? AiModule { get; private set; }

    /// <summary>网络影院模块(开库后创建;CMS 源聚合海报墙)。</summary>
    public NetworkCinemaViewModel? NetworkCinemaModule { get; private set; }

    /// <summary>本地语言模型(一键装 Ollama 运行时 + Qwen,应用级,不随图库)。</summary>
    public LocalLlmViewModel LocalLlm { get; }

    /// <summary>MCP 服务(把助手工具暴露给外部 AI 客户端,应用级)。</summary>
    public McpViewModel Mcp { get; }

    [ObservableProperty]
    public partial string CurrentModule { get; set; } = "gallery";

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

    [ObservableProperty]
    public partial string MonthLabel { get; set; } = "时间:全部";

    [ObservableProperty]
    public partial string GridModeLabel { get; set; } = "网格:方形";

    [ObservableProperty]
    public partial string UndoLabel { get; set; } = "撤销";

    [ObservableProperty]
    public partial string RedoLabel { get; set; } = "重做";

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    [ObservableProperty]
    public partial bool IsTrashMode { get; set; }

    /// <summary>右键/工具条复用的「新关键词」输入。</summary>
    [ObservableProperty]
    public partial string NewKeyword { get; set; } = string.Empty;

    private void PushUndo(UndoEntry entry)
    {
        _undoStack.Add(entry);
        _redoStack.Clear();
        RefreshUndoLabels();
    }

    private void RefreshUndoLabels()
    {
        UndoLabel = _undoStack.Count > 0 ? $"撤销:{_undoStack[^1].Description}" : "撤销";
        RedoLabel = _redoStack.Count > 0 ? $"重做:{_redoStack[^1].Description}" : "重做";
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
        StatusLine = $"已撤销:{entry.Description}";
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
        StatusLine = $"已重做:{entry.Description}";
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
        StatusLine = $"当前 {(_trashMode ? "回收站 " : "")}{_totalVisible} 张";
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
            _ => 6,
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
    public partial string AlbumLabel { get; set; } = "相簿:全部";

    // —— 壳层设置(欢迎页/设置页共用) ——

    [ObservableProperty]
    public partial bool EnableCloud { get; set; } = true;

    [ObservableProperty]
    public partial bool EnableTv { get; set; } = true;

    [ObservableProperty]
    public partial bool EnableCinema { get; set; } = true;

    [ObservableProperty]
    public partial bool EnableResource { get; set; } = true;

    /// <summary>网络影院模块开关(CMS 源聚合海报墙)。</summary>
    [ObservableProperty]
    public partial bool EnableNetworkCinema { get; set; } = true;

    [ObservableProperty]
    public partial bool EnableAi { get; set; } = true;

    /// <summary>AI 接口地址(设置页;DeepSeek/Kimi/GLM/Ollama 预设在设置页一键填)。</summary>
    [ObservableProperty]
    public partial string AiBaseUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AiApiKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AiModel { get; set; } = string.Empty;

    /// <summary>写操作审批档:each 逐项 / highrisk 仅高危 / auto 全免(轨迹仍全量可见)。</summary>
    [ObservableProperty]
    public partial string AiApprovalMode { get; set; } = "each";

    /// <summary>AI 工具档:fast 快速 24 件 / standard 标准 40 件 / deep 深度 73 件。</summary>
    [ObservableProperty]
    public partial string AiToolMode { get; set; } = "standard";

    /// <summary>缩略图档位:0 省空间 / 1 均衡 / 2 大空间(随建库记录,后续单元接线渲染)。</summary>
    [ObservableProperty]
    public partial int ThumbProfileIndex { get; set; } = 1;

    public bool ShowSettings => CurrentModule == "settings";

    /// <summary>当前图库根目录(设置页展示)。</summary>
    public string? LibraryPath => _session?.PhotoRoot;

    /// <summary>外壳弹出欢迎窗(首次启动 / 手动打开)。</summary>
    public event EventHandler? RequestWelcome;

    /// <summary>图库就绪(欢迎窗据此关闭)。</summary>
    public event EventHandler? LibraryOpened;

    private IReadOnlyList<string> _enabledModules = AppSettings.AllModules;

    partial void OnCurrentModuleChanged(string value)
    {
        OnPropertyChanged(nameof(ShowGallery));
        OnPropertyChanged(nameof(ShowTV));
        OnPropertyChanged(nameof(ShowCinema));
        OnPropertyChanged(nameof(ShowCloud));
        OnPropertyChanged(nameof(ShowResource));
        OnPropertyChanged(nameof(ShowNetworkCinema));
        OnPropertyChanged(nameof(ShowAi));
        OnPropertyChanged(nameof(ShowSettings));
    }

    public bool IsModuleEnabled(string module) => _enabledModules.Contains(module);

    public bool ShowGallery => CurrentModule == "gallery" && IsModuleEnabled("gallery");
    public bool ShowTV => CurrentModule == "tv" && IsModuleEnabled("tv");
    public bool ShowCinema => CurrentModule == "cinema" && IsModuleEnabled("cinema");
    public bool ShowCloud => CurrentModule == "cloud" && IsModuleEnabled("cloud");
    public bool ShowResource => CurrentModule == "resources" && IsModuleEnabled("resources");
    public bool ShowNetworkCinema => CurrentModule == "netcinema" && IsModuleEnabled("netcinema");
    public bool ShowAi => CurrentModule == "ai" && IsModuleEnabled("ai");

    /// <summary>把界面上的模块勾选/档位/密钥落盘并即时生效。</summary>
    public void SaveAppSettings()
    {
        var modules = new List<string> { "gallery" };
        if (EnableCloud)
        {
            modules.Add("cloud");
        }

        if (EnableTv)
        {
            modules.Add("tv");
        }

        if (EnableCinema)
        {
            modules.Add("cinema");
        }

        if (EnableResource)
        {
            modules.Add("resources");
        }

        if (EnableNetworkCinema)
        {
            modules.Add("netcinema");
        }

        if (EnableAi)
        {
            modules.Add("ai");
        }

        _enabledModules = modules;
        var profile = ThumbProfileIndex switch
        {
            0 => "space",
            2 => "big",
            _ => "balanced",
        };
        _settings.Save(new AppSettings(LibraryPath, TmdbApiKeyForSettings(), modules, profile,
            AiBaseUrl.Trim(), AiApiKey.Trim(), AiModel.Trim(), false, AiApprovalMode, AiToolMode) with
        {
            LocalLlmEnabled = LocalLlm.Runtime.IsEnabled,
            LocalLlmModel = LocalLlm.Runtime.SelectedOptionId,
            McpEnabled = Mcp.CommittedConfig.Enabled,
            McpPort = Mcp.CommittedConfig.Port,
            McpToken = Mcp.CommittedConfig.Token,
            McpRequireConfirmation = Mcp.CommittedConfig.RequireConfirmation,
        });
        if (CurrentModule is "tv" or "cinema" && !IsModuleEnabled(CurrentModule))
        {
            CurrentModule = "gallery";
        }
        else
        {
            OnPropertyChanged(nameof(ShowTV));
            OnPropertyChanged(nameof(ShowCinema));
        }
    }

    private string? TmdbApiKeyForSettings() =>
        CinemaModule is not null && CinemaModule.TmdbApiKey.Length > 0
            ? CinemaModule.TmdbApiKey
            : _settings.Load().TmdbApiKey;

    /// <summary>从设置文件载入模块开关与档位(启动时调用一次)。</summary>
    public void LoadAppSettings()
    {
        var app = _settings.Load();
        _enabledModules = app.Modules;
        EnableTv = _enabledModules.Contains("tv");
        EnableCloud = _enabledModules.Contains("cloud");
        EnableCinema = _enabledModules.Contains("cinema");
        EnableResource = _enabledModules.Contains("resources");
        EnableNetworkCinema = _enabledModules.Contains("netcinema");
        EnableAi = _enabledModules.Contains("ai");
        ThumbProfileIndex = app.ThumbProfile switch
        {
            "space" => 0,
            "big" => 2,
            _ => 1,
        };
        AiBaseUrl = app.AiBaseUrl ?? string.Empty;
        AiApiKey = app.AiApiKey ?? string.Empty;
        AiModel = app.AiModel ?? string.Empty;
        AiApprovalMode = CView.Infrastructure.Intelligence.AiPolicy.NormalizeApprovalMode(
            app.AiApprovalMode, app.AiAutoApprove);
        AiToolMode = CView.Infrastructure.Intelligence.AiPolicy.NormalizeToolMode(app.AiToolMode);
        LocalLlm.LoadFromSettings(app);
    }

    /// <summary>打开欢迎窗。</summary>
    [RelayCommand]
    private void OpenWelcome() => RequestWelcome?.Invoke(this, EventArgs.Empty);

    /// <summary>打开图库完成后通知(欢迎窗关闭)。</summary>
    private void NotifyLibraryOpened() => LibraryOpened?.Invoke(this, EventArgs.Empty);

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
            StatusLine = "先打开一个图库再识别。";
            return;
        }

        if (!_models.IsInstalled)
        {
            StatusLine = "先在设置里导入 SigLIP2 ONNX 模型。";
            return;
        }

        IsBusy = true;
        try
        {
            var embedder = CView.Infrastructure.Intelligence.ImageEmbedder.TryCreate(_models.ModelPath);
            if (embedder is null)
            {
                StatusLine = "模型加载失败:文件不是有效的 ONNX?重新导入一次。";
                return;
            }

            using (embedder)
            {
                var assetsDir = FindTagAssetsDir();
                var tagIndex = CView.Core.Matching.TagIndex.Load(
                    File.OpenRead(Path.Combine(assetsDir, "tags.json")),
                    File.OpenRead(Path.Combine(assetsDir, "tag_embeddings.bin")));
                var pending = await Task.Run(() => session.Store.GetUnanalyzedAssets(200));
                StatusLine = $"识别中:待补 {pending.Count} 张…";
                var done = await Task.Run(() =>
                    CView.Infrastructure.Intelligence.AssetAnalyzer.AnalyzeBatch(
                        embedder, tagIndex, session.Store, session.PhotoRoot, pending.Count));
                StatusLine = $"识别完成:{done} 张,已分析累计 {session.Store.CountAnalyzedAssets()} 张";
            }
        }
        catch (Exception ex)
        {
            StatusLine = $"识别失败:{ex.Message}";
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
            StatusLine = "先打开一个图库再识别文字。";
            return;
        }

        if (!_ocrModels.IsInstalled)
        {
            StatusLine = "先在设置里导入 OCR 模型(两个 ONNX + 字典)。";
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
                StatusLine = "OCR 模型加载失败:确认 ONNX 与字典是同版本 PP-OCR。";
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
                    StatusLine = $"没有待识别的图片;已完成 {session.OcrTexts.CountAll()} 张。";
                    return;
                }

                StatusLine = $"文字识别中:待处理 {images.Count} 张…";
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
                        StatusLine = $"文字识别中:{processed}/{images.Count}…";
                    }
                }

                StatusLine = $"识别完成:{processed} 张,累计 {session.OcrTexts.CountAll()} 张已入库;文字已可搜索。";
            }
        }
        catch (Exception ex) when (ex is IOException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or InvalidOperationException)
        {
            StatusLine = $"识别失败:{ex.Message}";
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
    public partial CView.App.ViewModels.PersonGroupViewModel? PendingMerge { get; set; }

    partial void OnPendingMergeChanged(CView.App.ViewModels.PersonGroupViewModel? value)
        => RefreshMergeLabels();

    public ObservableCollection<CView.App.ViewModels.PersonGroupViewModel> PeopleGroups { get; } = new();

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
            StatusLine = "先打开一个图库再识别人脸。";
            return;
        }

        if (!_faceModels.IsInstalled)
        {
            StatusLine = "先在设置里导入人脸模型(YuNet 检测 + SFace 识别两个 ONNX)。";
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
                StatusLine = "人脸模型加载失败:确认两个 ONNX 是 OpenCV Zoo 的 YuNet/SFace。";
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
                        StatusLine = $"人脸识别中:{processed}/{images.Count}…";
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
                StatusLine = $"人脸就绪:本次 {processed} 张,库内 {embeddings.Count} 张脸,{named} 位命名人物;"
                    + (images.Count == 0 ? "全部已扫。" : "还有更多,再点一次继续。");
            }

            if (InPeopleMode)
            {
                await OpenPeopleAsync();
            }
        }
        catch (Exception ex) when (ex is IOException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or InvalidOperationException)
        {
            StatusLine = $"人脸识别失败:{ex.Message}";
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
            StatusLine = "先打开一个图库。";
            return;
        }

        if (session.Faces.CountAll() == 0)
        {
            InPeopleMode = true;
            PeopleGroups.Clear();
            OnPropertyChanged(nameof(HasPeopleGroups));
            StatusLine = "还没有人脸数据:先在设置页导入模型,点「扫描并聚类」。";
            return;
        }

        InPeopleMode = true;
        PendingMerge = null;
        PeopleGroups.Clear();
        foreach (var person in session.Faces.GetPeople())
        {
            var group = new CView.App.ViewModels.PersonGroupViewModel(
                person.Id, -1, person.Name, person.FaceCount,
                g => _ = RenamePersonAsync(g), g => MergeStep(g), g => _ = RemovePersonAsync(g));
            FillFaces(group, session.Faces.GetFacesByPerson(person.Id));
            PeopleGroups.Add(group);
        }

        foreach (var (cluster, count, cover) in session.Faces.GetUnnamedClusters())
        {
            var group = new CView.App.ViewModels.PersonGroupViewModel(
                null, cluster, $"未命名 #{cluster}", count,
                g => _ = RenamePersonAsync(g), g => MergeStep(g), g => _ = RemovePersonAsync(g));
            FillFaces(group, session.Faces.GetFacesByCluster(cluster));
            PeopleGroups.Add(group);
        }

        OnPropertyChanged(nameof(HasPeopleGroups));
        StatusLine = PeopleGroups.Count == 0
            ? "人脸都扫过了;还没聚出 ≥2 张的组,阈值内单张不立组。"
            : $"{PeopleGroups.Count} 个分组;未命名组填名字回车命名,合并 = 先点 A 的「合并」再点 B 的。";
    }

    public bool HasPeopleGroups => PeopleGroups.Count > 0;

    public void ExitPeople()
    {
        InPeopleMode = false;
        PendingMerge = null;
    }

    /// <summary>命名:未命名簇建人物;命名人物改名字。</summary>
    public async Task RenamePersonAsync(CView.App.ViewModels.PersonGroupViewModel group)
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
            StatusLine = "先在输入框填名字。";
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
        StatusLine = $"已命名「{name}」。";
    }

    /// <summary>合并两步:第一次记住来源,第二次落到目标。</summary>
    public void MergeStep(CView.App.ViewModels.PersonGroupViewModel group)
    {
        if (!group.IsNamed)
        {
            StatusLine = "未命名组先命名,再参与合并。";
            return;
        }

        if (PendingMerge is null)
        {
            PendingMerge = group;
            StatusLine = $"合并:已选「{group.Name}」,再点另一组的「合并」完成。";
            return;
        }

        if (PendingMerge.PersonId == group.PersonId)
        {
            PendingMerge = null;
            StatusLine = "合并取消(同一组)。";
            return;
        }

        _session?.Faces.MergePersons(PendingMerge.PersonId!.Value, group.PersonId!.Value);
        PendingMerge = null;
        StatusLine = "已合并;同名不同簇的脸并进了一组。";
        _ = OpenPeopleAsync();
    }

    public async Task RemovePersonAsync(CView.App.ViewModels.PersonGroupViewModel group)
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
        StatusLine = group.IsNamed ? $"已移除人物「{group.Name}」;脸回到未命名池。" : "已忽略该簇。";
    }

    private void FillFaces(
        CView.App.ViewModels.PersonGroupViewModel group,
        IReadOnlyList<CView.Infrastructure.Intelligence.FaceRecord> faces)
    {
        foreach (var face in faces.Take(12))
        {
            group.Faces.Add(new CView.App.ViewModels.FaceCropItemViewModel(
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
        MergeHint = PendingMerge is null ? string.Empty : $"合并来源「{PendingMerge.Name}」:再点另一组的「合并」完成,重点同组取消。";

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
            StatusLine = "先打开一个图库再识别码。";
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
                    StatusLine = $"码识别中:{processed}/{images.Count},已命中 {hits}…";
                }
            }

            StatusLine = $"码识别完成:本次 {processed} 张,{hits} 张含码;累计 {session.Barcodes.CountAll()} 张入库,内容已可搜索。";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            StatusLine = $"码识别失败:{ex.Message}";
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
            StatusLine = "先打开一个图库再检测物体。";
            return;
        }

        if (!_yoloModels.IsInstalled)
        {
            StatusLine = "先在设置里导入 YOLO 检测模型(单 ONNX,yolov8n / yolo11n)。";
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
                StatusLine = "YOLO 模型加载失败:确认 ONNX 是 v8/v11 检测导出。";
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
                        var token = $"物体-{name}";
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
                        StatusLine = $"物体检测中:{processed}/{images.Count},{hitCount} 张有货…";
                    }
                }

                StatusLine = $"物体检测完成:本次 {processed} 张,{hitCount} 张检出;「物体-人/车/猫…」已可搜索;再点一次扫下一批。";
            }
        }
        catch (Exception ex) when (ex is IOException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or InvalidOperationException)
        {
            StatusLine = $"物体检测失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>场景·时段覆盖层开关。</summary>
    [ObservableProperty]
    public partial bool InSceneMode { get; set; }

    /// <summary>照片网格可见:人物/场景覆盖层激活时隐藏,避免月份表头透过覆盖层文字重叠。</summary>
    public bool ShowPhotoGrid => !(InPeopleMode || InSceneMode);

    partial void OnInPeopleModeChanged(bool value) => OnPropertyChanged(nameof(ShowPhotoGrid));

    partial void OnInSceneModeChanged(bool value) => OnPropertyChanged(nameof(ShowPhotoGrid));

    public ObservableCollection<SceneGroupViewModel> SceneGroups { get; } = new();

    public ObservableCollection<TripGroupViewModel> TripGroups { get; } = new();

    /// <summary>打开场景·时段页:端侧标签聚场景,拍摄日期连续段聚出行。</summary>
    [RelayCommand]
    public Task OpenScenesAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = "先打开一个图库。";
            return Task.CompletedTask;
        }

        InSceneMode = true;
        SceneGroups.Clear();
        TripGroups.Clear();

        var visible = session.Store.GetVisibleAssets().Select(a => a.Id).ToHashSet();
        var tops = session.Store.GetAllAnalysis()
            .Where(a => visible.Contains(a.AssetId))
            .GroupBy(a => a.AssetId)
            .Select(group => (group.Key, group.OrderByDescending(x => x.Score).First().TagId))
            .ToList();
        foreach (var (tag, count) in CView.Core.Media.GalleryGrouping.SceneClusters(tops))
        {
            SceneGroups.Add(new SceneGroupViewModel(tag, count));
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
            ? "还没有分组:场景分组要先把照片跑一遍端侧识别,时段要照片带拍摄时间且成段。"
            : $"{SceneGroups.Count} 个场景组、{TripGroups.Count} 个时段;点场景组按关键词进墙浏览。";
        return Task.CompletedTask;
    }

    /// <summary>点场景组:退出覆盖层,按该标签进关键词墙。</summary>
    public void OpenSceneGroup(string tag)
    {
        InSceneMode = false;
        Keyword = tag;
        ApplyFiltersCommand.Execute(null);
        StatusLine = $"场景「{tag}」:{SceneGroups.FirstOrDefault(g => g.Tag == tag)?.Count} 张,已按关键词进墙。";
    }

    public void CloseScenes() => InSceneMode = false;

    /// <summary>备份到目录(增量:同路径同 SHA 跳过);返回(本次拷贝数,清单条数)。</summary>
    public async Task<(int Copied, int Total)> BackupVaultAsync(string backupRoot)
    {
        var session = _session;
        if (session is null)
        {
            throw new InvalidOperationException("先打开一个图库再备份。");
        }

        var (copied, total) = await Task.Run(() =>
        {
            var vault = new CView.Infrastructure.Backup.VaultBackup(session.PhotoRoot);
            var copiedCount = vault.BackupTo(backupRoot);
            return (copiedCount, vault.Scan().Count);
        });
        StatusLine = $"备份完成:新拷贝 {copied} 个文件,清单共 {total} 条 → {backupRoot}";
        return (copied, total);
    }

    /// <summary>校验备份目录(存在性 + 体积,秒级)。</summary>
    public async Task<CView.Infrastructure.Backup.VaultVerifyReport> VerifyVaultAsync(string backupRoot)
    {
        var session = _session;
        if (session is null)
        {
            throw new InvalidOperationException("先打开一个图库再校验。");
        }

        var report = await Task.Run(() =>
            new CView.Infrastructure.Backup.VaultBackup(session.PhotoRoot).Verify(backupRoot));
        StatusLine = report.Missing == 0 && report.SizeMismatch == 0
            ? $"备份完好:{report.Total} 条全部在位。"
            : $"备份有异常:共 {report.Total} 条,丢失 {report.Missing}、体积不符 {report.SizeMismatch};建议重新备份。";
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

        throw new DirectoryNotFoundException("找不到 Resources/Models/SigLIP2 标签资源。");
    }

    /// <summary>切模块;电视/影院依赖图库,没开库提示;模块开关在设置里控制。</summary>
    public async Task NavigateToAsync(string module)
    {
        if (module is not ("gallery" or "settings") && _session is null)
        {
            StatusLine = "先选择一个图库,模块数据跟随图库存放。";
            return;
        }

        if (module is not ("gallery" or "settings") && !IsModuleEnabled(module))
        {
            StatusLine = "该模块已在设置里放下,可回设置页重新拾起。";
            return;
        }

        if (module == "cinema")
        {
            var module0 = CinemaModule;
            if (module0 is not null && module0.MoviesRoot is not null)
            {
                var cinema = Cinema!;
                var count = await Task.Run(() => cinema.ImportFolder(module0.MoviesRoot));
                module0.Reload();
                if (count > 0)
                {
                    module0.StatusLine = $"新入库 {count} 部";
                }
            }
        }

        CurrentModule = module;
    }

    /// <summary>
    /// 内置源播种:清单文件首次运行复制到数据目录(之后以数据目录为准,更新不覆盖);
    /// 库里对应表为空时才导入 —— 用户手动删过的源不会复活。
    /// </summary>
    private async Task SeedBuiltinSourcesAsync()
    {
        try
        {
            var session = _session;
            if (session is null)
            {
                return;
            }

            var (cinemaPath, tvPath) = SourceSeeder.EnsureSeedFiles();

            // 网页源(fofo/ikanpp/iyf)与 CMS 接口源。
            if (session.NetworkCinema.GetWebSources().Count == 0
                && SourceSeeder.ParseSeed(cinemaPath) is { } cinema)
            {
                foreach (var (item, target) in SourcesImportPlanner.Plan(cinema).Items)
                {
                    switch (target)
                    {
                        case SourcesImportTarget.WebCatalog when item.BaseUrl is not null
                            && CView.Content.WebCatalog.WebCatalogProviders.IsSupportedKind(item.Kind):
                            var root = item.BaseUrl.Trim().TrimEnd('/');
                            session.NetworkCinema.AddWebSource(
                                item.Kind!.ToLowerInvariant(),
                                item.Name ?? root,
                                root,
                                CView.Content.WebCatalog.WebCatalogSupport.DefaultUserAgent,
                                root + "/");
                            break;
                        case SourcesImportTarget.CmsApi when item.BaseUrl is not null:
                            var api = SourcesImportPlanner.CmsApiUrl(item);
                            if (api.Length > 0)
                            {
                                session.Resources.AddSource(item.Name ?? "内置CMS源", api);
                            }

                            break;
                    }
                }

                ResourceModule?.ReloadSources();
            }

            // 电视播放列表:逐条拉 M3U 入库;网络失败留给下次开库(表空仍会重试)。
            if (session.TV is { } tv && tv.GetPlaylists().Count == 0
                && SourceSeeder.ParseSeed(tvPath) is { } tvFile)
            {
                using var http = new System.Net.Http.HttpClient();
                foreach (var (item, target) in SourcesImportPlanner.Plan(tvFile).Items)
                {
                    if (target == SourcesImportTarget.Television && item.Url is not null)
                    {
                        try
                        {
                            var text = await http.GetStringAsync(item.Url);
                            tv.ImportPlaylist(item.Name ?? "内置电视源", item.Url, text);
                        }
                        catch (Exception)
                        {
                            // 单源网络失败跳过,其余继续。
                        }
                    }
                }

                TvModule?.ReloadPlaylists();
            }

            if (session.NetworkCinema.GetWebSources().Count > 0 || session.TV is { } tvAfter && tvAfter.GetPlaylists().Count > 0)
            {
                StatusLine = "已载入内置影视源(网页源/CMS/电视),可在网络影院与电视页直接使用。";
            }
        }
        catch (Exception)
        {
            // 播种失败不阻塞开库;表空时下次开库自动重试。
        }
    }

    public async Task OpenLibraryAsync(string photoRoot)
    {
        IsBusy = true;
        try
        {
            SwitchLibrary(photoRoot);
            await ScanAsync();
            await LoadNextPageAsync();
            _settings.Save(new AppSettings(photoRoot, TmdbApiKeyForSettings(), _enabledModules,
                ThumbProfileIndex switch { 0 => "space", 2 => "big", _ => "balanced" },
                AiBaseUrl.Trim(), AiApiKey.Trim(), AiModel.Trim(), false, AiApprovalMode, AiToolMode) with
            {
                LocalLlmEnabled = LocalLlm.Runtime.IsEnabled,
                LocalLlmModel = LocalLlm.Runtime.SelectedOptionId,
                McpEnabled = Mcp.CommittedConfig.Enabled,
                McpPort = Mcp.CommittedConfig.Port,
                McpToken = Mcp.CommittedConfig.Token,
                McpRequireConfirmation = Mcp.CommittedConfig.RequireConfirmation,
            });
            LoadAppSettings();
            NotifyLibraryOpened();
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

    /// <summary>全选可见窗口里的资产(⌘/Ctrl+A);快照留档供跨重载的「加入相簿」。</summary>
    public void SelectAll()
    {
        _pendingSelectionIds = VisibleCells().Select(c => c.Asset.Id).ToList();
        foreach (var cell in VisibleCells())
        {
            cell.IsSelected = true;
        }
    }

    public void ClearSelection()
    {
        _pendingSelectionIds = null;
        foreach (var cell in VisibleCells())
        {
            cell.IsSelected = false;
        }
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
            StatusLine = "先勾选资产,再收藏。";
            return;
        }

        var before = session.Store.GetFavoriteStates(ids);
        var makeFavorite = ids.Any(id => !before.GetValueOrDefault(id));
        foreach (var id in ids)
        {
            session.Store.SetFavorite(id, makeFavorite);
        }

        PushUndo(new UndoEntry(
            makeFavorite ? $"收藏 {ids.Count} 张" : $"取消收藏 {ids.Count} 张",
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

        StatusLine = makeFavorite ? $"已收藏 {ids.Count} 张" : $"已取消收藏 {ids.Count} 张";
    }

    /// <summary>批量设评分(0-5);可撤销,网格角标就地刷新。</summary>
    public void SetRatingSelected(int rating)
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = "先勾选资产,再打分(键盘 0-5)。";
            return;
        }

        var before = session.Store.SetRatings(ids, rating);
        PushUndo(new UndoEntry(
            $"评分 ★{rating} × {ids.Count}",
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

        StatusLine = rating == 0 ? $"已清除 {ids.Count} 张评分" : $"已评 ★{rating} × {ids.Count} 张";
    }

    /// <summary>旗标批量切换:全有标则清,否则标红;可撤销。</summary>
    public void ToggleFlagSelected()
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = "先勾选资产,再打旗标(键盘 F)。";
            return;
        }

        var before = session.Store.SetFlags(ids, 1);
        var setFlag = ids.Any(id => before.GetValueOrDefault(id) == 0);
        var value = setFlag ? 1 : 0;
        session.Store.SetFlags(ids, value);
        PushUndo(new UndoEntry(
            value == 1 ? $"旗标 {ids.Count} 张" : $"清除旗标 {ids.Count} 张",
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

        StatusLine = value == 1 ? $"已标旗 {ids.Count} 张" : $"已清旗 {ids.Count} 张";
    }

    /// <summary>批量设色标(空串清除);可撤销。色名:red/orange/green/blue/purple/gray。</summary>
    public void SetLabelSelected(string label)
    {
        var session = _session;
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0)
        {
            StatusLine = "先勾选资产,再打色标。";
            return;
        }

        var before = session.Store.SetLabels(ids, label);
        PushUndo(new UndoEntry(
            string.IsNullOrEmpty(label) ? $"清除色标 × {ids.Count}" : $"色标 {label} × {ids.Count}",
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

        StatusLine = string.IsNullOrEmpty(label) ? $"已清除 {ids.Count} 张色标" : $"已设色标 {label} × {ids.Count} 张";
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
        DensityLabel = _densityOffset switch
        {
            -2 => "密度:紧凑",
            2 => "密度:宽松",
            _ => "密度:标准",
        };
        await ReloadAsync();
    }

    [ObservableProperty]
    public partial string DensityLabel { get; set; } = "密度:标准";

    /// <summary>卡片文字浮层开关(文件名)。</summary>
    [ObservableProperty]
    public partial bool ShowCardText { get; set; } = true;

    [RelayCommand]
    private void ToggleCardText()
    {
        ShowCardText = !ShowCardText;
        StatusLine = ShowCardText ? "卡片文字浮层:开" : "卡片文字浮层:关";
    }

    /// <summary>把关键词加到/移出选中资产(按多数态反向);可撤销。</summary>
    public void ToggleKeywordSelected()
    {
        var session = _session;
        var keyword = NewKeyword.Trim();
        var ids = GetSelectedIds().ToList();
        if (session is null || ids.Count == 0 || keyword.Length == 0)
        {
            StatusLine = ids.Count == 0 ? "先勾选资产。" : "先输入关键词。";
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
            add ? $"关键词「{keyword}」+{ids.Count} 张" : $"关键词「{keyword}」-{ids.Count} 张",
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
            ? $"已把「{keyword}」加到 {ids.Count} 张"
            : $"已从 {ids.Count} 张移除「{keyword}」";
    }

    /// <summary>拖拽导入:复制进图库「导入」目录,SHA-256 查重 + 复制后校验,再扫描入库。</summary>
    public async Task ImportFilesAsync(IReadOnlyList<string> files)
    {
        var session = _session;
        if (session is null || files.Count == 0)
        {
            StatusLine = session is null ? "先打开一个图库,再拖入照片。" : string.Empty;
            return;
        }

        IsBusy = true;
        try
        {
            var importDir = Path.Combine(session.PhotoRoot, "导入");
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
            HealthLabel = "体检";
            ResetWindow();
            _reachedEnd = false;
            await LoadNextPageAsync();
            StatusLine = $"导入完成:新 {copied},重复跳过 {duplicates},失败 {failed}";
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
            StatusLine = "已在回收站;要找回用「恢复选中」。";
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
                $"删除 {ids.Count} 张",
                () => session.Store.RestoreDeleted(ids),
                () => session.Store.MarkDeleted(ids)));

            var removed = ids.Count;
            ClearSelection();
            _totalVisible = session.Store.CountVisibleAssets();
            StatusLine = $"已删除 {removed} 张进回收站,可见 {_totalVisible} 张";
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
            StatusLine = ids.Count == 0 ? "先勾选要恢复的资产。" : string.Empty;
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
                $"恢复 {ids.Count} 张",
                () => session.Store.MarkDeleted(ids),
                () => session.Store.RestoreDeleted(ids)));

            ClearSelection();
            _totalVisible = session.Store.CountDeleted();
            StatusLine = $"已恢复 {ids.Count} 张,回收站剩 {_totalVisible} 张";
            await ReloadAfterMutationAsync();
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
            PhotoSort.CapturedDesc => "排序:拍摄时间 ↓",
            PhotoSort.CapturedAsc => "排序:拍摄时间 ↑",
            PhotoSort.TitleAsc => "排序:名称 A-Z",
            PhotoSort.TitleDesc => "排序:名称 Z-A",
            PhotoSort.SizeDesc => "排序:体积 大→小",
            PhotoSort.SizeAsc => "排序:体积 小→大",
            _ => "排序:类型(图片在前)",
        };
        await ReloadAsync();
    }

    /// <summary>直达筛选(顶栏菜单用):状态 = 类型 + 收藏 + 回收站。</summary>
    public async Task SetFilterAsync(AssetKind? kind, bool? favorite, bool trash,
        int? ratingMin = null, int? flag = null, string? label = null)
    {
        _kindFilter = kind;
        _favoriteFilter = favorite;
        _trashMode = trash;
        _ratingMin = ratingMin;
        _flagFilter = flag;
        _labelFilter = label;
        IsTrashMode = trash;
        FilterLabel = ComposeFilterLabel();
        await ReloadAsync();
    }

    /// <summary>筛选标签 = 基础状态 + 评分/旗标/色标附加条件。</summary>
    private string ComposeFilterLabel()
    {
        var basic = _trashMode
            ? "筛选:回收站"
            : _favoriteFilter == true
                ? "筛选:收藏"
                : _kindFilter switch
                {
                    AssetKind.Image => "筛选:照片",
                    AssetKind.Video => "筛选:视频",
                    _ => "筛选:全部",
                };
        var extras = new List<string>();
        if (_ratingMin is { } rating)
        {
            extras.Add($"★≥{rating}");
        }

        if (_flagFilter is { } flag)
        {
            extras.Add(flag == 1 ? "旗标" : "无旗标");
        }

        if (_labelFilter is { Length: > 0 } label)
        {
            extras.Add($"色:{label}");
        }

        return extras.Count == 0 ? basic : $"{basic}+{string.Join("+", extras)}";
    }

    /// <summary>直达时间(顶栏菜单用);-1 = 全部时间,否则 Months 下标。</summary>
    public async Task SetMonthAsync(int cursor)
    {
        if (cursor < 0)
        {
            _monthCursor = -1;
            _activeMonth = null;
            MonthLabel = "时间:全部";
        }
        else if (cursor <= Months.Count - 1)
        {
            _monthCursor = cursor;
            var (month, count) = Months[cursor];
            _activeMonth = month;
            MonthLabel = $"时间:{month[..4]}年{month[5..]}月({count})";
        }

        await ReloadAsync();
    }

    /// <summary>直达网格形态(顶栏菜单用)。</summary>
    public async Task SetGridModeAsync(GridMode mode)
    {
        _gridMode = mode;
        GridModeLabel = mode switch
        {
            GridMode.Aspect => "网格:比例",
            GridMode.Waterfall => "网格:瀑布流",
            GridMode.List => "网格:列表",
            _ => "网格:方形",
        };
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
            MonthLabel = "时间:全部";
        }
        else
        {
            var (month, count) = Months[_monthCursor];
            _activeMonth = month;
            MonthLabel = $"时间:{month[..4]}年{month[5..]}月({count})";
        }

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
        GridModeLabel = _gridMode switch
        {
            GridMode.Aspect => "网格:比例",
            GridMode.Waterfall => "网格:瀑布流",
            GridMode.List => "网格:列表",
            _ => "网格:方形",
        };
        await ReloadAsync();
    }

    private IEnumerable<PhotoCellViewModel> VisibleCells() =>
        Rows.SelectMany(row => row.Cells).Where(cell => cell is not null).Select(cell => cell!);

    /// <summary>选中快照:优先取留档(跨相簿切换/重载),否则取当前勾选。</summary>
    private IEnumerable<string> GetSelectedIds() =>
        _pendingSelectionIds ?? VisibleCells().Where(cell => cell.IsSelected).Select(cell => cell.Asset.Id);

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
        StatusLine = $"已存为智能相簿「{name}」";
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
            StatusLine = "智能相簿规则已失效,跳过应用。";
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
        SelectedAlbumId = null;
        AlbumLabel = $"相簿:{rule.Name}(智能)";
        MarkCurrentAlbum(null, rule.Id);
        await ReloadAsync();
    }

    private void DeleteSmartAlbumById(string id)
    {
        _session?.Store.DeleteSmartAlbum(id);
        RefreshSmartAlbums();
    }

    private void SwitchLibrary(string photoRoot)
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
        _session = _sessionFactory.Create(photoRoot);
        HasLibrary = true;
        _reachedEnd = false;
        _activeHealthIds = null;
        _activeHealthKind = null;
        HealthGroups.Clear();
        HealthLabel = "体检";
        OnPropertyChanged(nameof(HasHealthGroups));
        StartWatching(photoRoot);

        // 模块随图库重建:电视/影院/网盘数据都在图库旁挂目录里。
        TvModule = new TVViewModel(_session.TV, _playerFactory, PlayFile, PlayLiveTv,
            () => CView.Playback.Engine.VideoPlayerSession.CreateOnSharedCore());
        CinemaModule = new CinemaViewModel(
            _session.Cinema, _settings, _playerFactory, _session.Playback, PlayFile);
        CloudModule = new CloudViewModel(
            _session.Cloud, System.IO.Path.Combine(_session.PhotoRoot, "CloudCache"), _playerFactory,
            _session.Cinema, _settings);
        ResourceModule = new ResourceViewModel(_session.Resources, _playerFactory, _session.NetworkCinema);
        NetworkCinemaModule = new NetworkCinemaViewModel(
            _session.NetworkCinema, _session.Resources, _settings, _session.Playback)
        {
            PlayerFactory = _playerFactory,
        };
        NetworkCinemaModule.BuildCategories();
        NetworkCinemaModule.Reload();
        var aiTools = new CView.Infrastructure.Intelligence.AiTools(
            _session.Store, photoRoot, _session.Cinema, _session.TV,
            _session.Resources, _session.Cloud, _session.Playback, PlayFile);
        _aiTools = aiTools;
        AiModule = new AiViewModel(aiTools, _settings);
        // 内置源播种:数据目录缺就补(网页源/CMS 接口/电视播放列表),失败不影响开库。
        _ = SeedBuiltinSourcesAsync();
        OnPropertyChanged(nameof(TvModule));
        OnPropertyChanged(nameof(CinemaModule));
        OnPropertyChanged(nameof(CloudModule));
        OnPropertyChanged(nameof(ResourceModule));
        OnPropertyChanged(nameof(NetworkCinemaModule));
        OnPropertyChanged(nameof(ResourceModule));
        OnPropertyChanged(nameof(AiModule));
        OnPropertyChanged(nameof(Playback));
        OnPropertyChanged(nameof(Cinema));
        OnPropertyChanged(nameof(Cloud));
        OnPropertyChanged(nameof(Resources));
        OnPropertyChanged(nameof(TV));
        RefreshAlbums();
        RefreshSmartAlbums();
        _activeAlbumId = null;
        SelectedAlbumId = null;
        AlbumLabel = "相簿:全部";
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
            StatusLine = "该目录不支持实时监听,改动后请手动「重新扫描」。";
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
            if (beforeVisible != _totalVisible || beforeDeleted != afterDeleted)
            {
                StatusLine = $"自动同步:入库 {report.Upserted},回收站 +{afterDeleted - beforeDeleted},现 {_totalVisible} 张";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            StatusLine = $"自动同步失败({ex.Message}),稍后再改一次文件即可重试。";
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
    public partial string HealthLabel { get; set; } = "体检";

    partial void OnHealthLabelChanged(string value) => OnPropertyChanged(nameof(InHealthMode));

    /// <summary>是否正浏览某个体检分组(芯片行显示「退出浏览」)。</summary>
    public bool InHealthMode => _activeHealthIds is not null;

    /// <summary>当前浏览的体检分组(null = 正常浏览);体检组里删除会实时刷新张数。</summary>
    private IReadOnlyList<string>? _activeHealthIds;
    private string? _activeHealthKind;

    /// <summary>跑一遍体检;结果落在芯片行,不自动切走当前视图。</summary>
    [RelayCommand]
    public async Task RunHealthScanAsync()
    {
        var session = _session;
        if (session is null)
        {
            StatusLine = "先打开一个图库再体检。";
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
                StatusLine = $"体检中:{p.Phase} {p.Scanned}/{p.Total}");
            var report = await Task.Run(
                () => scanner.Run(progress: progress),
                CancellationToken.None);

            HealthGroups.Clear();
            foreach (var group in report.Groups)
            {
                var item = new HealthGroupViewModel(group.Kind, group.Title, group.AssetIds,
                    g => _ = OpenHealthGroupAsync(g));
                item.UpdateLive(session.Store.GetAssetsByIds(group.AssetIds).Count);
                HealthGroups.Add(item);
            }

            OnPropertyChanged(nameof(HasHealthGroups));

            StatusLine = report.Groups.Sum(g => g.AssetIds.Count) == 0
                ? $"体检完成:{report.Scanned} 张图片全干净,补指纹 {report.FingerprintsAdded} 条"
                : $"体检完成:发现 {report.Groups.Sum(g => g.AssetIds.Count)} 项待处理,补指纹 {report.FingerprintsAdded} 条;点芯片浏览。";
            if (_activeHealthIds is not null)
            {
                await OpenHealthGroupAsync(HealthGroups.FirstOrDefault(g => g.Kind == _activeHealthKind));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusLine = $"体检失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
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
            HealthLabel = "体检";
            await ReloadAsync();
            return;
        }

        _activeHealthIds = group.AssetIds;
        _activeHealthKind = group.Kind;
        await LoadHealthWindowAsync();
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
            HealthLabel = "体检";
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
        HealthLabel = $"体检:{item.Kind switch
        {
            "blur" => "模糊",
            "bigvideo" => "超大视频",
            "similar" => "相似",
            "duplicate" => "重复",
            _ => "损坏",
        }} {records.Count} 张";
        StatusLine = $"体检浏览:{records.Count} 张;右键删除后芯片张数会跟新。";
        await Task.CompletedTask;
    }

    private async Task ScanAsync()
    {
        var session = _session!;
        var progress = new Progress<ScanReport>(report =>
            StatusLine = $"扫描中… 已入库 {report.Upserted} 个");
        var report = await session.Scanner.ScanAsync(session.PhotoRoot, session.Store, progress);
        _totalVisible = session.Store.CountVisibleAssets();
        RefreshMonths();
        StatusLine = $"扫描完成:入库 {report.Upserted},移入回收站 {report.Removed},可见 {_totalVisible} 张";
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
                NullIfEmpty(_activeAlbumId), _ratingMin, _flagFilter, _labelFilter)));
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
                        $"{monthKey[..4]}年{monthKey[5..]}月 · {count} 张"));
                }
            }

            var cell = new PhotoCellViewModel(asset);
            AppendCell(cell);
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

    /// <summary>
    /// 统一视频播放入口:图库视频、电视频道、影院影片都汇到这;网盘键走云缓存管线。
    /// 内核由 PlaybackRouter 选型(Arc 系统直读优先,libvlc 兜底);forceVlc 用于失败重开。
    /// </summary>
    private void PlayFile(string title, string filePath) => PlayFile(title, filePath, forceVlc: false);

    private void PlayFile(string title, string filePath, bool forceVlc)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        // 网盘行:FilePath 是「{协议}://{账号Id}/{路径}」键,下载缓存后起播,进度记在键上。
        if (CView.Infrastructure.Cloud.CloudMovieKey.TryParse(
                filePath, out var scheme, out var accountId, out var cloudPath))
        {
            _ = PlayCloudAsync(title, filePath, scheme, accountId, cloudPath, forceVlc);
            return;
        }

        var resume = session.Playback.GetResumable(filePath)?.PositionMs ?? 0;
        _ = OpenLocalAsync(title, new Uri(filePath), resume,
            (position, duration) => _session?.Playback.Save(filePath, position, duration), forceVlc);
    }

    /// <summary>起播收尾:路由选内核后发 PlayerReady(await 后回到 UI 上下文)。</summary>
    private async Task OpenLocalAsync(string title, Uri source, long resume,
        Action<long, long>? persist, bool forceVlc = false)
    {
        var player = await PlayerViewModel.CreateAsync(
            _playerFactory, title, source, resume, persist, forceVlc: forceVlc);
        PlayerReady?.Invoke(this, player);
    }

    /// <summary>直播电视起播:固定 libvlc(MF 不接 HLS),时移版播放器,不落播放进度。</summary>
    private void PlayLiveTv(string title, string url)
    {
        if (_session is null)
        {
            return;
        }

        _ = OpenLiveTvAsync(title, url);
    }

    private async Task OpenLiveTvAsync(string title, string url)
    {
        var player = await PlayerViewModel.CreateAsync(_playerFactory, title, new Uri(url), isLive: true);
        PlayerReady?.Invoke(this, player);
    }

    /// <summary>网盘播放:按账号取凭据,整文件下载到 CloudCache(同名缓存命中即播),进度记云端键。WebDAV 与 SMB 共管线。</summary>
    private async Task PlayCloudAsync(string title, string cloudKey, string scheme, string accountId,
        string cloudPath, bool forceVlc = false)
    {
        var session = _session!;
        var account = session.Cloud.GetAccounts().FirstOrDefault(a => a.Id == accountId);
        if (account is null)
        {
            StatusLine = "网盘账号已删除,无法播放;重新添加账号并扫描即可。";
            return;
        }

        IsBusy = true;
        try
        {
            var cacheDir = Path.Combine(session.PhotoRoot, "CloudCache");
            Directory.CreateDirectory(cacheDir);
            var cacheName = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(cloudKey)))[..16] + Path.GetExtension(cloudPath);
            var target = Path.Combine(cacheDir, cacheName);

            if (!File.Exists(target))
            {
                StatusLine = $"网盘缓存中:{title}…";
                using var client = CView.Infrastructure.Cloud.CloudEndpoint.CreateClient(
                    account.BaseUrl, account.UserName, account.Password,
                    token => session.Cloud.UpdatePassword(account.Id, token));
                await client.DownloadAsync(cloudPath, target);
            }

            var resume = session.Playback.GetResumable(cloudKey)?.PositionMs ?? 0;
            _ = OpenLocalAsync(title, new Uri(target), resume,
                (position, duration) => _session?.Playback.Save(cloudKey, position, duration), forceVlc);
            StatusLine = $"起播网盘影片:{title}";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or InvalidOperationException or UnauthorizedAccessException
            or System.Net.Sockets.SocketException or TaskCanceledException)
        {
            StatusLine = $"网盘播放失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>打开相簿(null = 全部)。</summary>
    public async Task OpenAlbumAsync(string? albumId)
    {
        _activeAlbumId = albumId;
        _lastHeaderMonth = null;
        SelectedAlbumId = albumId;
        var name = albumId is null
            ? "全部"
            : Albums.FirstOrDefault(a => a.Id == albumId)?.Name ?? "相簿";
        AlbumLabel = $"相簿:{name}";
        MarkCurrentAlbum(albumId, null);
        await ReloadAsync();
    }

    /// <summary>刷新相簿芯片(保留当前选中高亮依据 ID)。</summary>
    private void RefreshAlbums()
    {
        var selected = SelectedAlbumId;
        Albums.Clear();
        foreach (var (id, name, count, _) in _session?.Store.GetAlbums() ?? [])
        {
            var item = new AlbumItemViewModel(id, name, count,
                a => _ = OpenAlbumAsync(a.Id),
                a => DeleteAlbumById(a.Id))
            {
                IsCurrent = id == selected,
            };
            Albums.Add(item);
        }

        SelectedAlbumId = selected;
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
        AlbumLabel = $"相簿:{name}";
        StatusLine = $"已创建相簿「{name}」,勾选资产后点「加入选中」。";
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
        StatusLine = "已删除相簿(资产不受影响)。";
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
            StatusLine = ids.Count == 0 ? "先勾选要加入的资产。" : "先点击一个相簿芯片。";
            return;
        }

        _session!.Store.AddToAlbum(albumId, ids);
        RefreshAlbums();
        StatusLine = $"已加入 {ids.Count} 张到相簿。";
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
        StatusLine = $"已从相簿移除 {ids.Count} 张。";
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
        HealthLabel = "体检";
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
            StatusLine = $"当前 {(_trashMode ? "回收站 " : "")}{_totalVisible} 张";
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
        MonthLabel = "时间:全部";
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
        _offset = 0;
        _totalVisible = 0;
        _lastHeaderMonth = null;
    }
}
