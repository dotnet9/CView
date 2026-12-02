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
            new("music", Tr.R(MusicLang.Sidebar.LocalMusic), "Music"),
            new("addlibrary", Tr.R(MusicLang.Sidebar.AddLocalMusic), "FolderPlus", isSub: true),
        };

        if (_session is { } session)
        {
            var sources = session.Music.GetSources();
            if (sources.Count > 0)
            {
                var stations = session.Music.GetStations();
                items.Add(new("", Tr.R(MusicLang.Sidebar.SourcesSection), "", isSection: true, accent: "CViewModeTv"));
                items.Add(new("action:allstations", Tr.R(MusicLang.Sidebar.AllStations), "Radio", isSub: true));
                foreach (var source in sources)
                {
                    items.Add(new ShellNavItem($"action:source:{source.Id}", source.Name,
                        SourceIcon(source.Kind), isSub: true));

                    // 树形:站点源下挂分组子项(该源站点按 grp 聚合,组数上限 40 防侧栏失控);搜歌源是叶子无分组。
                    if (source.Kind is "m3u" or "radio-browser")
                    {
                        var groups = stations.Where(st => st.SourceId == source.Id)
                            .GroupBy(st => string.IsNullOrWhiteSpace(st.Group) ? "未分组" : st.Group)
                            .OrderByDescending(g => g.Count())
                            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                            .Take(40)
                            .Select(g => g.Key);
                        foreach (var group in groups)
                        {
                            items.Add(new ShellNavItem($"action:sourcegroup:{source.Id}:{group}",
                                group, "ListMusic", isSub: true));
                        }
                    }
                }

                items.Add(new("action:addsource", ShellTr.R(ShellLang.Sidebar.AddOnlineSource), "Plus", isSub: true));
            }
        }

        items.AddRange(base.BuildNavItems());
        return items;
    }

    /// <summary>在线源图标:电台类 Radio,搜歌类 Globe。</summary>
    private static string SourceIcon(string kind) =>
        kind is "gdmusic" or "musicapi" ? "Globe" : "Radio";

    /// <summary>
    /// 侧栏动作:source:{id} 进该源资源;allstations 回全部电台;
    /// removesource:{id} 删源;addsource:{url} 建在线源(默认 m3u,名取 host)。
    /// </summary>
    public override void RunSidebarAction(string action)
    {
        if (action.StartsWith("source:", StringComparison.Ordinal)
            && long.TryParse(action["source:".Length..], out var id))
        {
            _ = OpenMusicSourceAsync(id);
            return;
        }

        if (action == "allstations")
        {
            _ = OpenAllStationsAsync();
            return;
        }

        if (action.StartsWith("sourcegroup:", StringComparison.Ordinal))
        {
            // sourcegroup:{sourceId}:{group}:进电台组选中源并按组过滤右侧列表。
            var body = action["sourcegroup:".Length..];
            var sep = body.IndexOf(':');
            if (sep > 0 && long.TryParse(body[..sep], out var sid))
            {
                _ = OpenMusicSourceGroupAsync(sid, body[(sep + 1)..]);
            }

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

    /// <summary>侧栏分组点击:选中源并按组过滤(跨页先导航;组过滤在 VM 内待源选中后应用)。</summary>
    private async Task OpenMusicSourceGroupAsync(long id, string group)
    {
        await NavigateToAsync("music");
        MusicModule?.OpenSourceGroup(id, group);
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
            StatusLine = $"打开音乐源失败:{ex.Message}";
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
        NowPlaying = new NowPlayingViewModel(_playerFactory, _settings, session.Playback);
        MusicModule = new MusicViewModel(session.Music, session.PhotoRoot, _settings, NowPlaying);
        var aiTools = new CView.Infrastructure.Intelligence.AiTools(
            session.Store, session.PhotoRoot, progress: session.Playback,
            playFile: PlayFile, music: session.Music);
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

    /// <summary>开库首扫:自动扫一遍曲库 + 内置电台源播种(表空才导,删过不复活)。</summary>
    protected override async Task OnLibraryOpenedAsync()
    {
        if (MusicModule is { } music)
        {
            await music.RescanAsync();
            await music.ReloadAsync();
            await SeedBuiltinRadioAsync(music);
        }
    }

    /// <summary>内置电台源:应用内置清单首次播种并拉取(网络失败留给下次开库重试)。</summary>
    private static async Task SeedBuiltinRadioAsync(MusicViewModel music)
    {
        try
        {
            // 按库内源表判断(而非 UI 集合:开库时 Category=Radio 才装 Sources,恒空会每次启动重复播种)。
            if (music.HasAnySource)
            {
                return;
            }

            var bundled = Path.Combine(AppContext.BaseDirectory, "Resources", "Sources", "music-radio.json");
            var seedDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CView", "Sources");
            Directory.CreateDirectory(seedDir);
            var path = Path.Combine(seedDir, "music-radio.json");
            // 内置清单是出厂资产:随包覆盖 seedDir(源表非空时下面判据本来就不播种;
            // 用户自改清单无 UI 支持,手改源走界面添加),保证清单升级触达存量安装。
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

            foreach (var source in sources.EnumerateArray())
            {
                var name = source.TryGetProperty("name", out var n) ? n.GetString() : null;
                var url = source.TryGetProperty("url", out var u) ? u.GetString() : null;
                var kind = source.TryGetProperty("kind", out var k) ? k.GetString() : "m3u";
                if (string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                // 清单逐字段展开成配置(source/br/quality/origin 等 kind 专属参数随 config 进库)。
                var config = new CView.Modules.Music.Sources.MusicSourceConfig(
                    name ?? string.Empty,
                    kind ?? "m3u",
                    url,
                    Tag: source.TryGetProperty("tag", out var t) ? t.GetString() ?? string.Empty : string.Empty,
                    Language: source.TryGetProperty("language", out var lg) ? lg.GetString() ?? string.Empty : string.Empty,
                    Limit: source.TryGetProperty("limit", out var lm) && lm.TryGetInt32(out var limit) ? limit : 200,
                    SourceId: source.TryGetProperty("source", out var so) ? so.GetString() ?? string.Empty : string.Empty,
                    Br: source.TryGetProperty("br", out var br) && br.TryGetInt32(out var brVal) ? brVal : 320,
                    Quality: source.TryGetProperty("quality", out var q) ? q.GetString() ?? "standard" : "standard",
                    Origin: source.TryGetProperty("origin", out var og) ? og.GetString() ?? "cmusic" : "cmusic");
                await music.AddConfiguredSourceAsync(config);
            }
        }
        catch (Exception)
        {
            // 播种失败不阻塞开库;表空时下次开库自动重试。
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
