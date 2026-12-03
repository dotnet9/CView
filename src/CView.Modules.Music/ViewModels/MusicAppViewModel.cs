using CView.Infrastructure.Library;
using CView.Infrastructure.Platform;
using CView.Playback.Engine;
using CView.Shell.ViewModels;
using CommunityToolkit.Mvvm.Input;
using ShellLang = CView.Shell.Localization.Language;
using ShellTr = CView.Shell.Localization.Tr;
using MusicLang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels;

/// <summary>
/// 音乐产品外壳:音乐模块装配;壳层导航与播放管线在 <see cref="ShellViewModel"/>。
/// 本地曲目走 PlayFile(带进度),电台流走 PlayLiveTv(直播态,不落进度)。
/// </summary>
public partial class MusicAppViewModel : ShellViewModel
{
    public MusicAppViewModel(
        ShellProduct product,
        ILibrarySessionFactory sessionFactory,
        Func<VideoPlayerSession> playerFactory,
        SettingsStore settings)
        : base(product, sessionFactory, playerFactory, settings)
    {
    }

    /// <summary>音乐模块(开库后创建)。</summary>
    public MusicViewModel? MusicModule { get; private set; }

    /// <summary>播放中心(开库后创建;常驻播放条/播放页/队列的数据面)。</summary>
    public NowPlayingViewModel? NowPlaying { get; private set; }

    /// <summary>AI 助手模块(开库后创建,工具面 = 音乐)。</summary>
    public override AiViewModel? AiModule { get; set; }

    /// <summary>CMusic 工具箱:只暴露音乐模块。</summary>
    /// <summary>产品配置的 AI 欢迎案例(product.json 的 welcomeCases);未配置返回 null 走默认集。</summary>
    public IReadOnlyList<CView.Shell.ViewModels.WelcomeCaseViewModel>? ProductWelcomeCases() =>
        Product.WelcomeCases.Count == 0
            ? null
            : Product.WelcomeCases.Select(w => new CView.Shell.ViewModels.WelcomeCaseViewModel(w.Title, w.Detail, w.Prompt)).ToList();

    public override IReadOnlySet<CView.Infrastructure.Intelligence.AiToolModule>? ProductToolModules() =>
        new HashSet<CView.Infrastructure.Intelligence.AiToolModule>
        {
            CView.Infrastructure.Intelligence.AiToolModule.Music,
        };

    /// <summary>
    /// CMusic 侧栏 = 音乐源导航:本地音乐 + 在线源(库源表动态生成,点源直达其资源)
    /// + 库操作 + 更多(AI/设置)。
    /// </summary>
    protected override List<ShellNavItem> BuildNavItems()
    {
        var items = new List<ShellNavItem>
        {
            new("", ShellTr.R(ShellLang.Nav.SectionMedia), "", isSection: true, accent: "CViewModeTv"),
            new("action:cat:home", Tr.R(MusicLang.Home.Title), "Home"),
            new("action:opensearch", Tr.R(MusicLang.Sidebar.OnlineSearch), "Globe"),
            new("action:cat:recent", Tr.R(MusicLang.Category.RecentlyPlayed), "History"),
            new("action:cat:favorites", Tr.R(MusicLang.Category.Favorites), "Heart"),
            new("", Tr.R(MusicLang.Sidebar.LibrarySection), "", isSection: true, accent: "CViewModeTv"),
            new("music", Tr.R(MusicLang.Sidebar.LocalMusic), "LibraryBig"),
            new("addlibrary", Tr.R(MusicLang.Sidebar.AddLocalMusic), "FolderPlus", isSub: true),
            new("action:cat:playlists", Tr.R(MusicLang.Category.Playlists), "ListMusic"),
            new("action:cat:radio", Tr.R(MusicLang.Category.Radio), "Radio"),
        };

        if (_session is { } session)
        {
            // 侧栏在线源区 = 扁平源列表(全部电台 + 12 源 + 添加入口);
            // 分组过滤在右栏电台页的分组芯片行(选中源后出现),侧栏不挂分组子项防滚动地狱。
            var sources = session.Music.GetSources();
            if (sources.Count > 0)
            {
                items.Add(new("", Tr.R(MusicLang.Sidebar.SourcesSection), "", isSection: true, accent: "CViewModeTv"));
                items.Add(new("action:allstations", Tr.R(MusicLang.Sidebar.AllStations), "Radio", isSub: true));
                foreach (var source in sources)
                {
                    items.Add(new ShellNavItem($"action:source:{source.Id}", source.Name,
                        SourceIcon(source.Kind), isSub: true));
                }

                items.Add(new("action:addsource", ShellTr.R(ShellLang.Sidebar.AddOnlineSource), "Plus", isSub: true));
            }

            // 收藏电台:动态分区,点击即播(产品核心是在线音乐,收藏是日常收听入口)。
            var favorites = session.Music.GetFavoriteStations();
            if (favorites.Count > 0)
            {
                items.Add(new("", Tr.R(MusicLang.Sidebar.FavoriteStations), "", isSection: true, accent: "CViewModeTv"));
                foreach (var station in favorites)
                {
                    items.Add(new ShellNavItem($"action:playstation:{station.Id}", station.Name,
                        "Star", isSub: true));
                }
            }
        }

        items.AddRange(base.BuildNavItems());
        return items;
    }

    /// <summary>在线源图标:电台类 Radio,搜歌类 Globe。</summary>
    private static string SourceIcon(string kind) =>
        kind is "gdmusic" or "musicapi" ? "Globe" : "Radio";

    /// <summary>
    /// 侧栏动作:cat:{key} 落曲库归组视图;opensearch 进首个搜歌源;
    /// source:{id} 进该源资源;allstations 回全部电台;
    /// removesource:{id} 删源;addsource:{url} 建在线源(默认 m3u,名取 host)。
    /// </summary>
    public override void RunSidebarAction(string action)
    {
        if (action.StartsWith("cat:", StringComparison.Ordinal))
        {
            _ = OpenCategoryAsync(action["cat:".Length..]);
            HighlightNavItem(action); // 浏览型动作:模块键不匹配 action:*,选中态显式点名。
            return;
        }

        if (action == "opensearch")
        {
            _ = OpenOnlineSearchAsync();
            HighlightNavItem(action);
            return;
        }

        if (action.StartsWith("source:", StringComparison.Ordinal)
            && long.TryParse(action["source:".Length..], out var id))
        {
            _ = OpenMusicSourceAsync(id);
            HighlightNavItem($"action:source:{id}"); // 浏览型动作:源节点即选中态。
            return;
        }

        if (action == "allstations")
        {
            _ = OpenAllStationsAsync();
            HighlightNavItem("action:allstations");
            return;
        }

        if (action.StartsWith("playstation:", StringComparison.Ordinal)
            && long.TryParse(action["playstation:".Length..], out var playId))
        {
            MusicModule?.PlayStationById(playId);
            return;
        }

        if (action.StartsWith("removesource:", StringComparison.Ordinal)
            && long.TryParse(action["removesource:".Length..], out var removeId))
        {
            _ = MusicModule?.RemoveSourceByIdAsync(removeId);
            return;
        }

        if (action.StartsWith("addsource:", StringComparison.Ordinal))
        {
            _ = MusicModule?.AddOnlineSourceAsync(action["addsource:".Length..]);
        }
    }

    /// <summary>一级目的地(cat:*):进音乐模块并切到对应归组视图;复位钩子先落 all,再显式切目标。</summary>
    private async Task OpenCategoryAsync(string key)
    {
        try
        {
            await NavigateToAsync("music");
            if (MusicModule is { } m)
            {
                m.Category = key;
            }
        }
        catch (Exception ex)
        {
            StatusLine = Tr.F(MusicLang.Status.SourceOpenFailedFormat, ex.Message);
        }
    }

    /// <summary>侧栏「在线搜歌」:进电台组并选中首个搜歌源(推荐歌手随即开屏;移动端无侧栏时经电台页源芯片可达)。</summary>
    private async Task OpenOnlineSearchAsync()
    {
        try
        {
            await NavigateToAsync("music");
            if (MusicModule is { } m)
            {
                m.Category = MusicViewModel.CategoryRadio;
                if (m.FirstSearchKindSourceId() is { } id)
                {
                    m.OpenSourceById(id);
                }
            }
        }
        catch (Exception ex)
        {
            StatusLine = Tr.F(MusicLang.Status.SourceOpenFailedFormat, ex.Message);
        }
    }

    /// <summary>回「全部电台」:进音乐页电台组并清除源选中(显式落 radio 组,绕开本地音乐复位钩子)。</summary>
    private async Task OpenAllStationsAsync()
    {
        await NavigateToAsync("music");
        if (MusicModule is { } m)
        {
            m.Category = MusicViewModel.CategoryRadio;
            m.ClearSourceSelection();
        }

        await Task.CompletedTask;
    }

    private async Task OpenMusicSourceAsync(long id)
    {
        try
        {
            await NavigateToAsync("music");
            MusicModule?.OpenSourceById(id);
        }
        catch (Exception ex)
        {
            // 侧栏点击绝不无声失败:任何异常落状态行可见。
            StatusLine = Tr.F(MusicLang.Status.SourceOpenFailedFormat, ex.Message);
        }
    }

    /// <summary>侧栏顶部库卡不显示(源导航走下方列表;换库走「添加本地音乐」)。</summary>
    public override bool ShowLibraryCard => false;

    /// <summary>侧栏顶部库卡:显示「本地音乐」而非完整路径(路径悬停可见)。</summary>
    public override string LibraryCardTitle => Tr.R(MusicLang.Sidebar.LocalMusic);

    public override string LibraryCardIcon => "LibraryBig";

    public override string ChooseLibraryLabel => Tr.R(MusicLang.Sidebar.SwitchFolder);

    /// <summary>模块随库重建:播放中心 + 音乐库 + AI(工具面 = 音乐)。</summary>
    protected override void ConstructModules()
    {
        var session = _session!;
        // 旧音乐模块先退订进程内事件总线(总线持强引用,不退订会滞留上一库的模块)。
        MusicModule?.DetachEventBus();
        NowPlaying = new NowPlayingViewModel(_playerFactory, _settings, session.Playback);
        // 当前曲目收藏(M92):PlayTarget 是绝对路径,库里存相对路径——接线时归一后按行读写。
        var musicRoot = session.PhotoRoot;
        string RelativeOf(string path) =>
            path.StartsWith(musicRoot, StringComparison.OrdinalIgnoreCase)
                ? Path.GetRelativePath(musicRoot, path)
                : path;
        NowPlaying.AskAiRequested += (_, prompt) => AskAiRequested?.Invoke(prompt);
        NowPlaying.ConfigureTrackFavorites(
            path =>
            {
                var rel = RelativeOf(path);
                return session.Music.GetAllTracks()
                    .FirstOrDefault(t => t.FilePath == rel || t.FilePath == path)?.Favorite ?? false;
            },
            (path, favorite) =>
            {
                var rel = RelativeOf(path);
                var hit = session.Music.GetAllTracks()
                    .FirstOrDefault(t => t.FilePath == rel || t.FilePath == path);
                if (hit is not null)
                {
                    session.Music.SetTracksFavorite([hit.FilePath], favorite);
                }
            });
        MusicModule = new MusicViewModel(session.Music, session.PhotoRoot, _settings, NowPlaying);
        var aiTools = new CView.Infrastructure.Intelligence.AiTools(
            session.Store, session.PhotoRoot, progress: session.Playback,
            playFile: PlayFile, music: session.Music,
            playLocalQueue: async query =>
            {
                if (MusicModule is not { } module)
                {
                    return null;
                }

                var hits = session.Music.SearchTracks(query, 30).ToList();
                if (hits.Count == 0)
                {
                    return null; // 曲库没命中:回落旧行为(单曲 playFile/电台站点)。
                }

                var items = hits.Select(module.TrackItemOf).ToList();
                await NowPlaying!.PlayQueueAsync(items, 0);
                StatusLine = $"AI 连播:{hits[0].Title} · 共 {items.Count} 首";
                return $"本地命中 {hits.Count} 首,从「{hits[0].Title}」起播整列连播";
            },
            searchAndPlayOnline: query => MusicModule is { } module
                ? module.SearchAndPlayOnlineAsync(query)
                : Task.FromResult("音乐模块未就绪。"),
            queueInfo: () => NowPlaying?.QueueInfo() ?? "播放中心未就绪。",
            queueNext: () => NowPlaying?.SkipNextAsync() ?? Task.FromResult("播放中心未就绪。"),
            queuePrevious: () => NowPlaying?.SkipPreviousAsync() ?? Task.FromResult("播放中心未就绪。"));
        _aiTools = aiTools;
        AiModule = new AiViewModel(aiTools, _settings, ProductToolModules(), ProductWelcomeCases());
        MusicModule.SourcesChanged += (_, _) => RebuildNavItems();
        OnPropertyChanged(nameof(MusicModule));
        OnPropertyChanged(nameof(AiModule));
        OnPropertyChanged(nameof(NowPlaying));
    }

    /// <summary>收编 PlayerReady 旧路径(AI 工具播歌/电台直开)进常驻播放条,不再弹模态窗。</summary>
    public Task AdoptPlayerAsync(PlayerViewModel player) =>
        NowPlaying?.AdoptAsync(player) ?? Task.CompletedTask;

    /// <summary>播放页「问问 AI」转发器(M96):宿主(ProductShellView)挂接,模块重建随 NowPlaying 更新。</summary>
    public Action<string>? AskAiRequested { get; set; }

    // —— 曲库目录监听自动重扫(M97,相册同款 FileSystemWatcherAdapter 管线) ——

    private CView.Infrastructure.Platform.FileSystemWatcherAdapter? _watcher;
    private int _autoRescanning;

    /// <summary>监听曲库根目录:增删改文件静止 1.5 秒后自动重扫(监听不可用则退回手动重扫)。</summary>
    private void StartWatching(string musicRoot)
    {
        StopWatching();
        try
        {
            var watcher = new CView.Infrastructure.Platform.FileSystemWatcherAdapter();
            watcher.Changed += OnMusicFolderChanged;
            watcher.Watch(musicRoot, recursive: true);
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException
            or System.ComponentModel.Win32Exception)
        {
            // 监听是锦上添花:路径不可监听(网络盘等)就退回手动重扫,不打扰。
            _watcher = null;
            System.Diagnostics.Trace.WriteLine($"[CMusic] 曲库监听不可用:{ex.Message}");
        }
    }

    private void StopWatching()
    {
        if (_watcher is not { } watcher)
        {
            return;
        }

        watcher.Changed -= OnMusicFolderChanged;
        watcher.Dispose();
        _watcher = null;
    }

    private void OnMusicFolderChanged(object? sender, string path) => _ = AutoRescanAsync();

    /// <summary>监听触发的静默重扫:忙中跳过(手动操作结束时自然再触发),闲时才动。</summary>
    private async Task AutoRescanAsync()
    {
        if (_session is null
            || Interlocked.Exchange(ref _autoRescanning, 1) == 1
            || MusicModule is { } busy && busy.IsBusy)
        {
            return;
        }

        try
        {
            await Task.Delay(300);
            if (_session is null || MusicModule is not { } music || music.IsBusy)
            {
                return;
            }

            var before = music.Tracks.Count;
            await music.RescanAsync();
            await music.ReloadAsync();
            if (music.Tracks.Count != before)
            {
                // 重扫自带完成状态行;计数有变化才多补一句来源说明。
                StatusLine = $"[自动同步] {StatusLine}";
            }
        }
        finally
        {
            Interlocked.Exchange(ref _autoRescanning, 0);
        }
    }

    /// <summary>侧栏「本地音乐」:进音乐模块并复位默认曲库视图(否则电台页点它无反应)。</summary>
    protected override Task OnNavigateModuleAsync(string module)
    {
        if (module == "music" && MusicModule is { } m && m.Category != MusicViewModel.CategoryAll)
        {
            m.Category = MusicViewModel.CategoryAll;
        }

        return Task.CompletedTask;
    }

    /// <summary>移动端壳判定(无侧栏,底部 Tab 导航;桌面走侧栏)。</summary>
    public bool IsMobileShell => CView.Shell.Views.AppDialogs.IsMobile;

    /// <summary>移动端底部 Tab 切换(与侧栏同一导航管线)。</summary>
    [RelayCommand]
    private Task SelectTab(string? module) => NavigateToAsync(module ?? "music");

    /// <summary>标题栏功能搜索:落到曲库关键词。</summary>
    public override async Task RouteSearchAsync(string query)
    {
        await NavigateToAsync("music");
        if (MusicModule is { } music)
        {
            music.SearchText = query;
            await music.ReloadAsync();
        }
    }

    /// <summary>开库首扫:自动扫一遍曲库 + 出厂电台源逐条确保(按「新开」对待:缺了就补,清单升级随包触达存量安装)。</summary>
    protected override async Task OnLibraryOpenedAsync()
    {
            if (MusicModule is { } music)
            {
                await music.RescanAsync();
                await music.ReloadAsync();
                await SeedBuiltinRadioAsync(music);
            }

            NowPlaying?.RestoreQueueSnapshot(); // 退出队列恢复(M110;装回不自动播)

            if (_session is { } session && !string.IsNullOrWhiteSpace(session.PhotoRoot))
            {
                StartWatching(session.PhotoRoot);
            }
        }

    /// <summary>内置电台源:出厂清单逐条确保在场(同 kind+url 已在即跳过;网络失败留给下次开库重试)。</summary>
    private async Task SeedBuiltinRadioAsync(MusicViewModel music)
    {
        try
        {
            // Product.DataRoot 空 = Snaps/测试态:不播种,路径相对 cwd 会写脏工作目录。
            if (string.IsNullOrWhiteSpace(Product.DataRoot))
            {
                return;
            }

            var bundled = Path.Combine(AppContext.BaseDirectory, "Resources", "Sources", "music-radio.json");
            var seedDir = Path.Combine(Product.DataRoot, "Sources");
            Directory.CreateDirectory(seedDir);
            var path = Path.Combine(seedDir, "music-radio.json");
            // 内置清单是出厂资产:随包覆盖 seedDir,清单升级随包触达存量安装
            // (用户自改清单无 UI 支持,手改源走界面添加)。
            if (File.Exists(bundled))
            {
                File.Copy(bundled, path, overwrite: true);
            }

            if (!File.Exists(path))
            {
                return;
            }

            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("sources", out var sources))
            {
                return;
            }

            // 语言感知清单:radio-browser 等条目按界面语言取 nameByLang/urlByLang(中文界面播中文台)。
            // 逐条确保(同 kind+url 已在即跳过):清单升级随包触达存量安装,用户同址自加源天然幂等。
            var lang = IsChineseLanguage ? "zh" : "en";
            // 播种前源自愈:同 kind+url 重复源合并保留最早(历史版本无查重入库的存量清理)。
            music.PruneDuplicateSources();
            foreach (var source in sources.EnumerateArray())
            {
                if (CView.Modules.Music.Sources.BuiltinSeedManifest.ToConfig(source, lang) is not { } config
                    || music.HasSource(config.Kind, config.Url))
                {
                    continue;
                }

                await music.AddConfiguredSourceAsync(config);
            }
        }
        catch (Exception)
        {
            // 播种失败不阻塞开库;缺的源下次开库逐条重试(判据是逐条在场)。
        }
    }

    /// <summary>侧栏「重新扫描」。</summary>
    public override async Task RescanAsync()
    {
        if (MusicModule is { } music)
        {
            await music.RescanAsync();
            await music.ReloadAsync();
        }
        else
        {
            await base.RescanAsync();
        }
    }

    /// <summary>语言切换:刷新曲库归组芯片、当前墙面与状态行文案。</summary>
    protected override async Task OnLanguageChanged()
    {
        await base.OnLanguageChanged();
        AiModule?.WelcomeCasesApplyLanguage(IsChineseLanguage);
        if (MusicModule is not null)
        {
            await MusicModule.RefreshLocalized();
        }
    }
}
