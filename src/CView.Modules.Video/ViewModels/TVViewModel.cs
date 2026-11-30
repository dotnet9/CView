using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Content.Iptv;
using CView.Infrastructure.Interop;
using CView.Infrastructure.TV;
using CView.Playback.Engine;
using CView.Playback.Ffmpeg;
using CView.Playback.TvClip;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Lang = CView.Modules.Video.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Video.ViewModels;

/// <summary>电视直播面板:分组频道墙、收藏/最近、数字键切台、节目单与回看、30 秒片段录制。</summary>
public partial class TVViewModel : ObservableObject
{
    private readonly TVDatabase _db;
    private readonly TvLogoCache _logoCache;
    private readonly System.Net.Http.HttpClient _logoHttp = new();
    private readonly SemaphoreSlim _logoGate = new(4, 4);
    private readonly Action<string, string> _playFile;
    private readonly Action<string, string>? _playLive;
    private readonly Func<VideoPlayerSession>? _multiviewFactory;
    private readonly ConcurrentDictionary<string, IImage?> _logoMemory = new();
    private readonly List<TVChannelItemViewModel> _allItems = [];
    private DispatcherTimer? _digitTimer;
    private DispatcherTimer? _reminderTimer;
    private DispatcherTimer? _bannerTimer;
    private CancellationTokenSource? _recordCts;

    public TVViewModel(TVDatabase database, Func<VideoPlayerSession> playerFactory,
        Action<string, string> playFile,
        Action<string, string>? playLive = null,
        Func<VideoPlayerSession>? multiviewFactory = null)
    {
        _db = database;
        PlayerFactory = playerFactory;
        _playFile = playFile;
        _playLive = playLive;
        _multiviewFactory = multiviewFactory;
        _logoCache = new TvLogoCache(
            Path.Combine(Path.GetDirectoryName(database.DbPath) ?? ".", "Logos"));
        ReloadPlaylists();
        RefreshReminders();
        StartReminderWatch();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; }

    /// <summary>悬浮预览用轻会话工厂(独立核心,不与主播放互抢);可能为 null(测试)。</summary>
    public Func<VideoPlayerSession>? PreviewFactory => _multiviewFactory;

    public ObservableCollection<TVPlaylist> Playlists { get; } = new();

    public ObservableCollection<TVChannelItemViewModel> ChannelItems { get; } = new();

    public ObservableCollection<CinemaChipViewModel> GroupChips { get; } = new();

    /// <summary>分组芯片托盘可见:空列表时隐藏,避免渲染一个空胶囊白块。</summary>
    public bool HasGroupChips => GroupChips.Count > 0;

    [ObservableProperty]
    public partial TVPlaylist? SelectedPlaylist { get; set; }

    [ObservableProperty]
    public partial TVChannelItemViewModel? SelectedItem { get; set; }

    [ObservableProperty]
    public partial IImage? SelectedLogo { get; private set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "导入 M3U 文件或在线地址开始。";

    /// <summary>内嵌播放中(面板内视频区可见)。</summary>
    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    /// <summary>当前内嵌播放的频道名。</summary>
    [ObservableProperty]
    public partial string PlayingTitle { get; set; } = string.Empty;

    /// <summary>系统全屏播放中(双击画面切换,Esc 同效)。</summary>
    [ObservableProperty]
    public partial bool IsFullscreen { get; set; }

    /// <summary>面板中央提示(等待/异常/起播,2.6 秒自动消失);StatusLine 每次写入都会触达这里。</summary>
    [ObservableProperty]
    public partial string NoticeToast { get; set; } = string.Empty;

    private Avalonia.Threading.DispatcherTimer? _toastTimer;

    public bool HasNoticeToast => NoticeToast.Length > 0;

    partial void OnNoticeToastChanged(string value) => OnPropertyChanged(nameof(HasNoticeToast));

    /// <summary>所有状态文案(等待/异常/计数)写 StatusLine 时同步弹中央提示。</summary>
    partial void OnStatusLineChanged(string value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            ShowNotice(value);
        }
    }

    /// <summary>画面中央显示提示 2.6 秒后自动消失。</summary>
    public void ShowNotice(string message)
    {
        NoticeToast = message;
        _toastTimer?.Stop();
        _toastTimer = new Avalonia.Threading.DispatcherTimer(
            TimeSpan.FromMilliseconds(2600), Avalonia.Threading.DispatcherPriority.Background,
            (_, _) =>
            {
                NoticeToast = string.Empty;
                _toastTimer?.Stop();
            });
        _toastTimer.Start();
    }

    /// <summary>内嵌播放的信号中断提示(空 = 正常);libvlc 报错时显示在画面上而非纯黑屏。</summary>
    [ObservableProperty]
    public partial string PlayError { get; set; } = string.Empty;

    public bool HasPlayError => PlayError.Length > 0;

    partial void OnPlayErrorChanged(string value) => OnPropertyChanged(nameof(HasPlayError));

    [ObservableProperty]
    public partial string ImportUrl { get; set; } = string.Empty;

    /// <summary>手动 EPG(XMLTV)地址;留空用列表自带的。</summary>
    [ObservableProperty]
    public partial string EpgOverride { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NowLine { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NextLine { get; set; } = string.Empty;

    [ObservableProperty]
    public partial TVProgram? NowProgram { get; set; }

    [ObservableProperty]
    public partial TVProgram? NextProgram { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilterLabel))]
    public partial int FilterIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListView))]
    [NotifyPropertyChangedFor(nameof(ViewModeLabel))]
    public partial int ViewModeIndex { get; set; }

    [ObservableProperty]
    public partial string DigitBuffer { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsRecording { get; private set; }

    public bool IsListView => ViewModeIndex == 1;
    public string FilterLabel => FilterLabels[FilterIndex];
    public string ViewModeLabel => ViewModeLabels[ViewModeIndex];
    public IReadOnlyList<string> FilterLabels => ["全部频道", "★ 收藏", "⏱ 最近"];
    public IReadOnlyList<string> ViewModeLabels => ["卡片墙", "列表"];

    /// <summary>双击/回车频道请求播放;由视图转成播放会话。</summary>
    public event EventHandler<TVChannel>? PlayRequested;

    partial void OnSelectedPlaylistChanged(TVPlaylist? value)
    {
        LoadChannels();
        // 列表自带 EPG 且频道还没有节目单时自动挂一次(手动地址仍优先,走「刷新节目单」)。
        if (value is not null && EpgOverride.Trim().Length == 0
            && !string.IsNullOrEmpty(value.EpgUrl))
        {
            _ = RefreshEpgCommand.ExecuteAsync(null);
        }
    }

    partial void OnSelectedItemChanged(TVChannelItemViewModel? value)
    {
        if (_flaggedSelected is not null)
        {
            _flaggedSelected.IsSelected = false;
            _flaggedSelected = null;
        }

        if (value is not null)
        {
            value.IsSelected = true;
            _flaggedSelected = value;
        }

        SelectedLogo = value?.Logo;
        RefreshNowNext();
    }

    private TVChannelItemViewModel? _flaggedSelected;

    /// <summary>播放列表 → 频道卡(带节目单提示) → 分组芯片 → 墙。</summary>
    private void LoadChannels()
    {
        _allItems.Clear();
        _logoMemory.Clear();
        ChannelItems.Clear();
        var playlist = SelectedPlaylist;
        if (playlist is null)
        {
            StatusLine = "导入 M3U 文件或在线地址开始。";
            return;
        }

        var channels = _db.GetChannels(playlist.Id);
        var nowMap = _db.GetNowPrograms(playlist.Id, DateTimeOffset.Now.ToUnixTimeMilliseconds());
        var number = 0;
        foreach (var channel in channels)
        {
            number++;
            var now = nowMap.TryGetValue(channel.Id, out var program)
                ? $"正在播 {HHmm(program.StartMs)} {program.Title}"
                : "暂无节目单";
            _allItems.Add(new TVChannelItemViewModel(channel, number, now));
        }

        RebuildGroups(channels);
        RebuildWall();
        StatusLine = $"{playlist.Name}:{channels.Count} 个频道";
        SelectedItem = ChannelItems.FirstOrDefault();
    }

    private void RebuildGroups(IReadOnlyList<TVChannel> channels)
    {
        GroupChips.Clear();
        GroupChips.Add(new CinemaChipViewModel("全部", true, chip => SelectGroup(chip), string.Empty));
        OnPropertyChanged(nameof(HasGroupChips));

        if (DimensionIndex == 1)
        {
            // 地区维度:按 group-title + 频道名关键词归进地区组。
            foreach (var region in CView.Content.Iptv.RegionClassifier.Regions)
            {
                var count = channels.Count(c =>
                    CView.Content.Iptv.RegionClassifier.Classify(c.GroupTitle, c.Name) == region);
                if (count > 0)
                {
                    GroupChips.Add(new CinemaChipViewModel($"{region} {count}", false,
                        chip => SelectGroup(chip), $"r:{region}"));
                }
            }

            var others = channels.Count(c => CView.Content.Iptv.RegionClassifier.Classify(c.GroupTitle, c.Name) is null);
            if (others > 0)
            {
                GroupChips.Add(new CinemaChipViewModel($"其他 {others}", false,
                    chip => SelectGroup(chip), "r:其他"));
            }

            return;
        }

        foreach (var group in channels
                     .Select(c => c.GroupTitle?.Trim())
                     .Where(g => !string.IsNullOrEmpty(g))
                     .GroupBy(g => g!)
                     .OrderByDescending(g => g.Count())
                     .Take(24))
        {
            GroupChips.Add(new CinemaChipViewModel(
                $"{group.Key} {group.Count()}", false, chip => SelectGroup(chip), $"g:{group.Key}"));
        }
    }

    /// <summary>分组维度循环:按分组 → 按地区 → 按分组(重建芯片与墙面)。</summary>
    [RelayCommand]
    public void CycleDimension()
    {
        DimensionIndex = (DimensionIndex + 1) % DimensionLabels.Count;
        _selectedGroupChip = null;
        RebuildGroups(_allItems.Select(i => i.Channel).ToList());
        RebuildWall();
        OnPropertyChanged(nameof(DimensionLabel));
    }

    public IReadOnlyList<string> DimensionLabels => ["按分组", "按地区"];

    public string DimensionLabel => DimensionLabels[DimensionIndex];

    [ObservableProperty]
    public partial int DimensionIndex { get; set; }

    private CinemaChipViewModel? _selectedGroupChip;

    private void SelectGroup(CinemaChipViewModel chip)
    {
        _selectedGroupChip = chip == _selectedGroupChip ? null : chip;
        foreach (var other in GroupChips)
        {
            other.SetSelected(other == _selectedGroupChip);
        }

        RebuildWall();
    }

    /// <summary>分组 + 全部/收藏/最近 + 搜索 → 墙面。</summary>
    [RelayCommand]
    private void RebuildWall()
    {
        var playlist = SelectedPlaylist;
        var query = SearchText.Trim();
        IEnumerable<TVChannelItemViewModel> items = _allItems;

        if (_selectedGroupChip is { Value.Length: > 0 } group)
        {
            // 芯片值带维度前缀:g:分组名 / r:地区名(其他=分类不了的)。
            if (group.Value.StartsWith("r:", StringComparison.Ordinal))
            {
                var region = group.Value[2..];
                items = region == "其他"
                    ? items.Where(i => CView.Content.Iptv.RegionClassifier.Classify(i.GroupTitle, i.Name) is null)
                    : items.Where(i => CView.Content.Iptv.RegionClassifier.Classify(i.GroupTitle, i.Name) == region);
            }
            else
            {
                items = items.Where(i => i.GroupTitle == group.Value[2..]);
            }
        }

        if (playlist is not null)
        {
            if (FilterIndex == 1)
            {
                var ids = _db.GetFavorites(playlist.Id).Select(c => c.Id).ToHashSet();
                items = items.Where(i => ids.Contains(i.Id));
            }
            else if (FilterIndex == 2)
            {
                var ids = _db.GetRecent(playlist.Id).Select(c => c.Id).ToHashSet();
                items = items.Where(i => ids.Contains(i.Id));
            }
        }

        if (query.Length > 0)
        {
            var q = query.ToLowerInvariant();
            items = items.Where(i =>
                i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (i.GroupTitle?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || i.NowText.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        ChannelItems.Clear();
        foreach (var item in items)
        {
            ChannelItems.Add(item);
        }

        OnPropertyChanged(nameof(ChannelCountLine));
        OnPropertyChanged(nameof(HelpLine));
        if (SelectedItem is not null && !ChannelItems.Contains(SelectedItem))
        {
            SelectedItem = ChannelItems.FirstOrDefault();
        }
    }

    public string ChannelCountLine => $"{ChannelItems.Count} / {_allItems.Count} 个频道";

/// <summary>底部操作提示行(本地化;跟随频道计数刷新)。</summary>
public string HelpLine => ChannelCountLine + Tr.R(Lang.Vm.HelpSuffix);

    [RelayCommand]
    private void CycleFilter()
    {
        FilterIndex = (FilterIndex + 1) % FilterLabels.Count;
        RebuildWall();
    }

    [RelayCommand]
    private void CycleViewMode()
    {
        ViewModeIndex = (ViewModeIndex + 1) % ViewModeLabels.Count;
    }

    /// <summary>数字键切台:连输在 1.2 秒窗口内累积,超时按已输数字定位。</summary>
    public void AppendDigit(char digit)
    {
        DigitBuffer += digit;
        if (DigitBuffer.Length > 4)
        {
            DigitBuffer = digit.ToString();
        }

        _digitTimer?.Stop();
        _digitTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(1200), DispatcherPriority.Background,
            (_, _) =>
            {
                _digitTimer?.Stop();
                JumpToNumber(DigitBuffer);
                DigitBuffer = string.Empty;
            });
        _digitTimer.Start();

        // 已经有精确命中就直接切,不等超时。
        JumpToNumber(DigitBuffer, exactOnly: true);
    }

    private void JumpToNumber(string number, bool exactOnly = false)
    {
        if (!int.TryParse(number, out var target) || target <= 0)
        {
            return;
        }

        var hit = exactOnly
            ? ChannelItems.FirstOrDefault(i => i.Number == target)
            : ChannelItems.FirstOrDefault(i => i.Number == target)
              ?? ChannelItems.FirstOrDefault(i => i.Number.ToString().StartsWith(number));
        if (hit is not null)
        {
            SelectedItem = hit;
        }
    }

    /// <summary>↑↓ 换台。</summary>
    [RelayCommand]
    private void CycleChannel(int direction)
    {
        if (ChannelItems.Count == 0)
        {
            return;
        }

        var index = SelectedItem is null ? -1 : ChannelItems.IndexOf(SelectedItem);
        var next = Math.Clamp(index + direction, 0, ChannelItems.Count - 1);
        SelectedItem = ChannelItems[next];
    }

    [RelayCommand]
    private void ToggleFavorite()
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        var target = !item.Favorite;
        _db.SetFavorite(item.Id, target);
        var fresh = _db.GetChannels(SelectedPlaylist!.Id).First(c => c.Id == item.Id);
        var index = _allItems.FindIndex(i => i.Id == item.Id);
        if (index >= 0)
        {
            _allItems[index] = new TVChannelItemViewModel(fresh, item.Number, item.NowText);
            if (SelectedItem == item)
            {
                SelectedItem = _allItems[index];
            }
        }

        if (FilterIndex == 1)
        {
            RebuildWall();
        }

        StatusLine = target ? $"已收藏 {item.Name}" : $"已取消收藏 {item.Name}";
    }

    public void TouchRecent(TVChannel channel)
    {
        _db.TouchRecent(channel.Id);
    }

    // —— 台标 ——

    /// <summary>卡片台标懒加载:内存 → 磁盘缓存 → 网络;结果回填到条目。</summary>
    public void LoadLogoFor(TVChannelItemViewModel item)
    {
        var url = item.LogoUrl;
        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        if (_logoMemory.TryGetValue(url, out var cached))
        {
            item.SetLogo(cached);
            if (item == SelectedItem)
            {
                SelectedLogo = cached;
            }

            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                IImage? bitmap = null;
                await _logoGate.WaitAsync();
                try
                {
                    byte[] bytes;
                    if (_logoCache.TryGetCached(url, out var path))
                    {
                        bytes = await File.ReadAllBytesAsync(path);
                    }
                    else
                    {
                        bytes = await _logoHttp.GetByteArrayAsync(url);
                        _logoCache.Write(url, bytes);
                    }

                    bitmap = new Bitmap(new MemoryStream(bytes));
                }
                finally
                {
                    _logoGate.Release();
                }

                _logoMemory[url] = bitmap;
                Dispatcher.UIThread.Post(() =>
                {
                    item.SetLogo(bitmap);
                    if (item == SelectedItem)
                    {
                        SelectedLogo = bitmap;
                    }
                });
            }
            catch
            {
                // 台标失败静默,不影响频道功能。
            }
        });
    }

    // —— 播放/节目单/回看 ——

    public async Task ImportFromFileAsync(string path)
    {
        var text = await File.ReadAllTextAsync(path);
        _db.ImportPlaylist(Path.GetFileNameWithoutExtension(path), path, text);
        ReloadPlaylists();
        StatusLine = $"已导入 {Path.GetFileName(path)}";
    }

    [RelayCommand]
    private async Task ImportFromUrlAsync()
    {
        var url = ImportUrl.Trim();
        if (url.Length == 0)
        {
            return;
        }

        StatusLine = "正在下载播放列表…";
        try
        {
            var http = SharedHttp;
            var text = await http.GetStringAsync(url);
            var name = new Uri(url).Segments[^1].TrimEnd('/');
            _db.ImportPlaylist(name.Length > 0 ? name : url, url, text);
            ReloadPlaylists();
            StatusLine = $"已导入 {name}";
        }
        catch (Exception ex)
        {
            StatusLine = $"导入失败:{ex.Message}";
        }
    }

    /// <summary>从外部资源清单 JSON 导入:电视源逐个拉 M3U 落库,其余条目计数回报。</summary>
    public async Task ImportSourcesFileAsync(string path)
    {
        // 按钮处理器是 async void:任何异常逃逸都会整库崩溃(SIGABRT),统一在这里落状态栏。
        try
        {
            await ImportSourcesFileCoreAsync(path);
        }
        catch (Exception ex)
        {
            StatusLine = $"清单导入失败:{ex.Message}";
        }
    }

    private async Task ImportSourcesFileCoreAsync(string path)
    {
        var file = SourcesFileCodec.Parse(await File.ReadAllTextAsync(path));
        if (file is null)
        {
            StatusLine = "不是资源清单 JSON(format=*.sources)。";
            return;
        }

        var plan = SourcesImportPlanner.Plan(file);
        if (plan.TelevisionCount == 0)
        {
            StatusLine = ImportSummary(file.Scope, plan, imported: 0, failed: 0);
            return;
        }

        StatusLine = $"清单导入:正在拉取 {plan.TelevisionCount} 个播放列表…";
        var http = SharedHttp;
        var imported = 0;
        var failed = 0;
        var importedPlaylists = new HashSet<string>();
        foreach (var (item, target) in plan.Items)
        {
            if (target != SourcesImportTarget.Television || item.Url is null)
            {
                continue;
            }

            try
            {
                var text = await http.GetStringAsync(item.Url);
                _db.ImportPlaylist(item.Name ?? "清单电视源", item.Url, text);
                importedPlaylists.Add(item.Url);
                imported++;
            }
            catch (Exception)
            {
                failed++;
            }
        }

        ReloadPlaylists();
        StatusLine = ImportSummary(file.Scope, plan, imported, failed);
        // 自动选中带 EPG 的第一个新列表并挂节目单(OnSelectedPlaylistChanged 触发)。
        var fresh = _db.GetPlaylists()
            .Where(p => !string.IsNullOrEmpty(p.EpgUrl) && importedPlaylists.Contains(p.Source))
            .OrderByDescending(p => p.Id)
            .FirstOrDefault();
        if (fresh is not null)
        {
            SelectedPlaylist = fresh;
        }
    }

    /// <summary>把播放列表(含各自 EPG 地址)导出为 television 资源清单 JSON。</summary>
    public async Task ExportSourcesFileAsync(string path)
    {
        try
        {
            var items = _db.GetPlaylists()
                .Select(p => SourcesFileCodec.TelevisionItem(p.Name, p.Source, string.IsNullOrEmpty(p.EpgUrl) ? null : p.EpgUrl))
                .ToList();
            await File.WriteAllTextAsync(path, SourcesFileCodec.Build(ExternalSourcesFile.ScopeTelevision, items, DateTime.UtcNow.ToString("O")));
            StatusLine = $"已导出 {items.Count} 个播放列表为电视源清单";
        }
        catch (Exception ex)
        {
            StatusLine = $"清单导出失败:{ex.Message}";
        }
    }

    private static string ImportSummary(string scope, SourcesImportPlan plan, int imported, int failed)
    {
        var parts = new List<string>();
        if (imported > 0 || failed > 0)
        {
            parts.Add($"电视源导入 {imported} 个" + (failed > 0 ? $"(失败 {failed})" : string.Empty));
        }

        if (plan.CmsApiCount > 0)
        {
            parts.Add($"{plan.CmsApiCount} 个 CMS 接口源请到资源页导入");
        }

        if (plan.SkippedCount > 0)
        {
            parts.Add($"{plan.SkippedCount} 个网页适配器源跳过(CView 不支持)");
        }

        var head = parts.Count > 0 ? string.Join(";", parts) : "没有可导入的条目";
        return $"[清单/{scope}] {head}";
    }

    [RelayCommand]
    private async Task RefreshEpgAsync()
    {
        var playlist = SelectedPlaylist;
        if (playlist is null)
        {
            return;
        }

        // 手动 EPG 地址优先(iptv-org 这类列表不带 url-tvg 声明)。
        var epgUrl = EpgOverride.Trim();
        if (epgUrl.Length == 0)
        {
            epgUrl = playlist.EpgUrl ?? string.Empty;
        }

        if (epgUrl.Length == 0)
        {
            StatusLine = "该列表没带 EPG 地址;可在左侧填一个 XMLTV 地址(如 epg.pw)。";
            return;
        }

        StatusLine = "正在下载节目单…";
        try
        {
            var http = SharedHttp;
            var xml = await http.GetStreamAsync(epgUrl);
            var channels = _db.GetChannels(playlist.Id);
            var matched = _db.ImportEpg(xml, channels);
            StatusLine = $"节目单挂上 {matched} / {channels.Count} 个频道";
            LoadChannels();
        }
        catch (Exception ex)
        {
            StatusLine = $"EPG 失败:{ex.Message}";
        }
    }

    [RelayCommand]
    private void DeletePlaylist()
    {
        if (SelectedPlaylist is null)
        {
            return;
        }

        _db.DeletePlaylist(SelectedPlaylist.Id);
        ChannelItems.Clear();
        ReloadPlaylists();
        StatusLine = "已删除播放列表。";
    }

    [RelayCommand]
    private void Play()
    {
        if (SelectedItem is { } item)
        {
            PlayChannel(item);
        }
    }

    public void PlayChannel(TVChannelItemViewModel item)
    {
        TouchRecent(item.Channel);
        PendingHeaders = item.Channel.Headers;
        PlayRequested?.Invoke(this, item.Channel);
    }

    /// <summary>直播播放入口:走时移版播放器(带直播状态与回退),没接时退回普通管线。</summary>
    private void PlayLive(string name, string url)
    {
        if (_playLive is not null)
        {
            _playLive(name, url);
            return;
        }

        _playFile(name, url);
    }

    /// <summary>回看指定档节目:频道带 catchup-source 模板才可用。</summary>
    [RelayCommand]
    public async Task PlayCatchupNowAsync()
    {
        await PlayCatchupAsync(NowProgram, "回看:正在播档");
    }

    [RelayCommand]
    public async Task PlayCatchupNextAsync()
    {
        await PlayCatchupAsync(NextProgram, "回看:下一档");
    }

    private async Task PlayCatchupAsync(TVProgram? program, string label)
    {
        var item = SelectedItem;
        if (item is null || program is null)
        {
            return;
        }

        var template = item.Channel.CatchUpSource;
        if (string.IsNullOrWhiteSpace(template))
        {
            StatusLine = "该频道未声明回看模板。";
            return;
        }

        var url = CatchupBuilder.Build(template, item.Channel.Url, new CatchupWindow(program.StartMs, program.EndMs));
        if (url is null)
        {
            StatusLine = "回看地址构建失败。";
            return;
        }

        TouchRecent(item.Channel);
        PendingHeaders = item.Channel.Headers;
        PlayRequestedEvent?.Invoke(this, ($"{label} {program.Title}", new Uri(url)));
        StatusLine = $"{label}:{program.Title}";
        await Task.CompletedTask;
    }

    // —— 30 秒片段录制 ——

    /// <summary>录当前选中频道 30 秒片段(ffmpeg 流拷贝),输出到图库 Clips 目录。</summary>
    [RelayCommand]
    private async Task RecordClipAsync()
    {
        if (SelectedItem is not { } item || IsRecording)
        {
            return;
        }

        var ffmpeg = FfmpegPaths.Resolve();
        if (ffmpeg is null)
        {
            StatusLine = "未找到 ffmpeg,录制不可用。";
            return;
        }

        var dir = Path.Combine(Path.GetDirectoryName(_db.DbPath) ?? ".", "Clips");
        Directory.CreateDirectory(dir);
        var safeName = string.Concat(item.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var target = Path.Combine(dir, $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss}.ts");

        IsRecording = true;
        _recordCts = new CancellationTokenSource();
        StatusLine = $"录制中:{item.Name} 30 秒 → Clips/";
        try
        {
            var result = await TvClipRecorder.RecordAsync(ffmpeg, item.Channel.Url, target, 30,
                _recordCts.Token);
            StatusLine = result.Bytes > 0
                ? $"录制完成:{Path.GetFileName(result.TargetFile)}({result.Bytes / 1024} KB)"
                : "录制失败:源不可达(流拷贝已退出)。";
        }
        catch (OperationCanceledException)
        {
            StatusLine = "录制已取消。";
        }
        catch (Exception ex)
        {
            StatusLine = $"录制失败:{ex.Message}";
        }
        finally
        {
            IsRecording = false;
            _recordCts.Dispose();
            _recordCts = null;
        }
    }

    [RelayCommand]
    private void CancelRecord() => _recordCts?.Cancel();

    /// <summary>录完整节目(M34):当前节目播到结束(EPG 时长);上限 4 小时,需要 ffmpeg 与节目单。</summary>
    [RelayCommand]
    private async Task RecordFullProgramAsync()
    {
        if (SelectedItem is not { } item || IsRecording)
        {
            return;
        }

        if (NowProgram is not { } program)
        {
            StatusLine = "当前频道没有节目单,无法估节目时长;用「录 30 秒」或等 EPG。";
            return;
        }

        var remaining = (program.EndMs - DateTimeOffset.Now.ToUnixTimeMilliseconds()) / 1000;
        if (remaining <= 0)
        {
            StatusLine = "当前节目已到尾声;等下一档开播再录。";
            return;
        }

        remaining = Math.Min(remaining, 4 * 3600);
        var ffmpeg = FfmpegPaths.Resolve();
        if (ffmpeg is null)
        {
            StatusLine = "未找到 ffmpeg,录制不可用。";
            return;
        }

        var dir = Path.Combine(Path.GetDirectoryName(_db.DbPath) ?? ".", "Clips");
        Directory.CreateDirectory(dir);
        var safeName = string.Concat(item.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var target = Path.Combine(dir, $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss}-full.ts");

        IsRecording = true;
        _recordCts = new CancellationTokenSource();
        StatusLine = $"录制完整节目:{item.Name}「{program.Title}」约 {remaining / 60} 分钟 → Clips/";
        try
        {
            var result = await TvClipRecorder.RecordAsync(ffmpeg, item.Channel.Url, target, (int)remaining,
                _recordCts.Token);
            StatusLine = result.Bytes > 0
                ? $"录制完成:{Path.GetFileName(result.TargetFile)}({result.Bytes / 1024 / 1024} MB)"
                : "录制失败:源不可达(流拷贝已退出)。";
        }
        catch (OperationCanceledException)
        {
            StatusLine = "录制已取消(已录部分保留)。";
        }
        catch (Exception ex)
        {
            StatusLine = $"录制失败:{ex.Message}";
        }
        finally
        {
            IsRecording = false;
            _recordCts = null;
        }
    }

    public void RefreshNowNext()
    {
        var channel = SelectedItem?.Channel;
        if (channel is null)
        {
            NowLine = string.Empty;
            NextLine = string.Empty;
            NowProgram = null;
            NextProgram = null;
            return;
        }

        var around = _db.GetAround(channel.Id, DateTimeOffset.Now.ToUnixTimeMilliseconds());
        NowProgram = around.Count > 0 ? around[0] : null;
        NextProgram = around.Count > 1 ? around[1] : null;
        NowLine = NowProgram is null
            ? "现在:暂无节目单"
            : $"正在播:{NowProgram.Title} {HHmm(NowProgram.StartMs)}-{HHmm(NowProgram.EndMs)}";
        NextLine = NextProgram is null
            ? string.Empty
            : $"接下来 {HHmm(NextProgram.StartMs)} {NextProgram.Title}";
        RebuildTimeline(channel.Id);
    }

    // —— EPG 时间轴(M34):选中频道前后 6/12 小时的节目条,宽度按时长比例 ——

    /// <summary>时间轴条目(现在播的强调,过去的可回看,未来的可设提醒)。</summary>
    public sealed record TVTimelineItem(
        TVProgram Program, string TimeText, double Width, bool IsNow, bool IsPast)
    {
        public string Title => Program.Title;
    }

    public ObservableCollection<TVTimelineItem> TimelineItems { get; } = new();

    /// <summary>时间轴可见:有 EPG 数据。</summary>
    public bool HasTimeline => TimelineItems.Count > 0;

    private void RebuildTimeline(string channelId)
    {
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        TimelineItems.Clear();
        foreach (var program in _db.GetTimeline(channelId, now))
        {
            var minutes = Math.Max(1, (program.EndMs - program.StartMs) / 60000);
            var width = Math.Clamp(minutes / 10.0, 46, 240);
            TimelineItems.Add(new TVTimelineItem(
                program,
                $"{HHmm(program.StartMs)} {program.Title}",
                width,
                program.StartMs <= now && now < program.EndMs,
                program.EndMs <= now));
        }

        OnPropertyChanged(nameof(HasTimeline));
    }

    /// <summary>点时间轴条目:过去的回看,未来的设提醒,当前忽略。</summary>
    public void TimelineItemClicked(TVTimelineItem item)
    {
        if (SelectedItem is null)
        {
            return;
        }

        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        if (item.IsPast)
        {
            _ = PlayCatchupAtAsync(item.Program);
        }
        else if (item.Program.StartMs > now)
        {
            _db.AddReminder(SelectedItem.Channel.Id, SelectedItem.Channel.Name,
                item.Program.Title, item.Program.StartMs);
            StatusLine = $"已设提醒:{HHmm(item.Program.StartMs)} {item.Program.Title}";
        }
    }

    /// <summary>按节目窗口回看(时间轴用;节目单按钮走 catchup-now/next)。</summary>
    private async Task PlayCatchupAtAsync(TVProgram program)
    {
        var channel = SelectedItem?.Channel;
        if (channel is null || string.IsNullOrEmpty(channel.CatchUpSource))
        {
            StatusLine = "该频道不支持回看(无 catchup 模板)。";
            return;
        }

        var url = CView.Content.Iptv.CatchupBuilder.Build(
            channel.CatchUpSource, channel.Url,
            new CView.Content.Iptv.CatchupWindow(program.StartMs, program.EndMs));
        if (url is null)
        {
            StatusLine = "catchup 模板解析失败。";
            return;
        }

        await PlayByRequest(channel.Name, url, $"{program.Title}(回看)", channel.Headers);
    }

    /// <summary>经外壳播放(不落最近观看的时间戳细节,由外壳管线处理)。</summary>
    /// <summary>最近一次播放请求要带的请求头(频道 UA/Referer 防盗链),视图取用。</summary>
    public IReadOnlyDictionary<string, string>? PendingHeaders { get; private set; }

    private Task PlayByRequest(string title, string url, string note,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        StatusLine = $"起播 {note}";
        PendingHeaders = headers;
        PlayRequestedEvent?.Invoke(this, (title, new Uri(url)));
        return Task.CompletedTask;
    }

    /// <summary>时间轴/更多菜单的播放请求(由视图转播放窗口)。</summary>
    /// <summary>共享 HTTP 客户端:自动解压(gzip/deflate),epg.pw 与部分 m3u 托管是压缩响应。</summary>
    private static readonly HttpClient SharedHttp = new(new System.Net.Http.SocketsHttpHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
    });

        public event EventHandler<(string Title, Uri Url)>? PlayRequestedEvent;

    private static string HHmm(long ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("HH:mm");

    public void ReloadPlaylists()
    {
        Playlists.Clear();
        foreach (var playlist in _db.GetPlaylists())
        {
            Playlists.Add(playlist);
        }

        SelectedPlaylist = Playlists.FirstOrDefault();
    }

    // —— 多画面(最多 4 路 HLS) ——

    /// <summary>多画面覆盖层开关;退出时停掉并释放全部子路。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Slots))]
    public partial bool IsMultiview { get; set; }

    public ObservableCollection<MultiviewCellViewModel> MultiviewCells { get; } = new();

    /// <summary>固定 4 槽位(视图按索引绑 VideoView);空槽为 null。</summary>
    public IReadOnlyList<MultiviewCellViewModel?> Slots =>
    [
        MultiviewCells.Count > 0 ? MultiviewCells[0] : null,
        MultiviewCells.Count > 1 ? MultiviewCells[1] : null,
        MultiviewCells.Count > 2 ? MultiviewCells[2] : null,
        MultiviewCells.Count > 3 ? MultiviewCells[3] : null,
    ];

    [RelayCommand]
    private void ToggleMultiview()
    {
        if (IsMultiview)
        {
            ExitMultiview();
            return;
        }

        if (_multiviewFactory is null)
        {
            StatusLine = "播放内核未开多画面;需 libvlc 共享核心支持。";
            return;
        }

        IsMultiview = true;
        // 自动铺位:当前选中优先,再按当前墙面顺序补 HLS 频道到 4 路。
        foreach (var item in ChannelItems.Where(i => i.Channel.IsHls).Take(MultiviewPolicy.MaxCells))
        {
            AddCell(item.Channel);
        }

        StatusLine = MultiviewCells.Count == 0
            ? "多画面开着:当前频道没有 HLS 流;从墙面选 HLS 频道「加入多画面」。"
            : $"多画面 {MultiviewCells.Count} 路;点格子回到全屏,× 关掉那一路。";
    }

    private void ExitMultiview()
    {
        foreach (var cell in MultiviewCells)
        {
            cell.Session.Stop();
            cell.Session.Dispose();
        }

        MultiviewCells.Clear();
        IsMultiview = false;
        OnPropertyChanged(nameof(Slots));
    }

    /// <summary>把当前选中频道加入多画面(HLS-only、上限、去重由 MultiviewPolicy 把关)。</summary>
    [RelayCommand]
    private void AddSelectedToMultiview()
    {
        var channel = SelectedItem?.Channel;
        var error = MultiviewPolicy.Validate(channel, MultiviewCells.Count,
            MultiviewCells.Select(c => c.ChannelId));
        if (error is not null)
        {
            StatusLine = error;
            return;
        }

        AddCell(channel!);
        OnPropertyChanged(nameof(Slots));
        StatusLine = $"多画面 {MultiviewCells.Count}/{MultiviewPolicy.MaxCells} 路:+{channel!.Name}";
    }

    private void AddCell(TVChannel channel)
    {
        if (MultiviewCells.Count >= MultiviewPolicy.MaxCells || _multiviewFactory is null)
        {
            return;
        }

        var session = _multiviewFactory();
        session.Play(new Uri(channel.Url));
        MultiviewCells.Add(new MultiviewCellViewModel(session, channel.Id, channel.Name, channel.Url, channel.Headers));
        OnPropertyChanged(nameof(Slots));
    }

    /// <summary>关掉一路:停播并释放该路会话。</summary>
    public void CloseMultiviewCell(MultiviewCellViewModel cell)
    {
        cell.Session.Stop();
        cell.Session.Dispose();
        MultiviewCells.Remove(cell);
        OnPropertyChanged(nameof(Slots));
        if (MultiviewCells.Count == 0)
        {
            IsMultiview = false;
        }
    }

    /// <summary>点格子:关掉多画面,该频道回全屏单路(带时移)。</summary>
    public void PromoteMultiviewCell(MultiviewCellViewModel cell)
    {
        var name = cell.ChannelName;
        var url = cell.Url;
        ExitMultiview();
        PendingHeaders = cell.Headers;
        PlayRequestedEvent?.Invoke(this, (name, new Uri(url)));
    }

    // —— 节目提醒 ——

    public ObservableCollection<TVReminder> Reminders { get; } = new();

    /// <summary>到点横幅文本;空 = 不显示。</summary>
    [ObservableProperty]
    public partial string ReminderBanner { get; set; } = string.Empty;

    /// <summary>横幅可见性:字符串非空才算(IsNotNull 对 "" 也返回 true,会常驻空横幅)。</summary>
    public bool HasReminderBanner => ReminderBanner.Length > 0;

    partial void OnReminderBannerChanged(string value) => OnPropertyChanged(nameof(HasReminderBanner));

    /// <summary>横幅对应的提醒(供「去播」按钮)。</summary>
    public TVReminder? ReminderDue { get; private set; }

    /// <summary>给当前选中频道的下一档设提醒(同频道同档幂等)。</summary>
    [RelayCommand]
    private void RemindNextProgram()
    {
        var item = SelectedItem;
        var program = NextProgram;
        if (item is null || program is null)
        {
            StatusLine = "没有「下一档」节目单;先刷新 EPG。";
            return;
        }

        _db.AddReminder(item.Channel.Id, item.Name, program.Title, program.StartMs);
        RefreshReminders();
        StatusLine = $"已设提醒:{HHmm(program.StartMs)} {program.Title}({item.Name})。";
    }

    [RelayCommand]
    private void RemoveReminder(TVReminder reminder)
    {
        _db.CancelReminder(reminder.Id);
        RefreshReminders();
    }

    private void RefreshReminders()
    {
        Reminders.Clear();
        foreach (var reminder in _db.GetPendingReminders().Take(20))
        {
            Reminders.Add(reminder);
        }
    }

    /// <summary>每 30 秒查一次到点提醒(开播前 1 分钟内算到点);命中弹横幅 90 秒。</summary>
    private void StartReminderWatch()
    {
        _reminderTimer = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background,
            (_, _) => CheckReminders());
        _reminderTimer.Start();
    }

    private void CheckReminders()
    {
        var due = _db.FindDue(DateTimeOffset.Now.ToUnixTimeMilliseconds(), 60_000);
        if (due is null)
        {
            return;
        }

        _db.MarkFired(due.Id);
        RefreshReminders();
        ShowReminderBanner(due);
    }

    private void ShowReminderBanner(TVReminder reminder)
    {
        ReminderDue = reminder;
        OnPropertyChanged(nameof(ReminderDue));
        ReminderBanner = $"{HHmm(reminder.StartMs)} {reminder.ChannelName} · {reminder.Title} 该播了!";
        _bannerTimer?.Stop();
        _bannerTimer = new DispatcherTimer(TimeSpan.FromSeconds(90), DispatcherPriority.Background,
            (_, _) =>
            {
                _bannerTimer?.Stop();
                ReminderBanner = string.Empty;
            });
        _bannerTimer.Start();
    }

    /// <summary>横幅「去播」:按频道 ID 全列表找频道起播(找不到提示已不在库里)。</summary>
    [RelayCommand]
    private void PlayReminder()
    {
        var reminder = ReminderDue;
        if (reminder is null)
        {
            return;
        }

        var channel = Playlists
            .SelectMany(p => _db.GetChannels(p.Id))
            .FirstOrDefault(c => c.Id == reminder.ChannelId);
        if (channel is null)
        {
            StatusLine = "该频道已不在任何播放列表里。";
            return;
        }

        ReminderBanner = string.Empty;
        PendingHeaders = channel.Headers;
        PlayRequested?.Invoke(this, channel);
        StatusLine = $"去播 {channel.Name}。";
    }

    [RelayCommand]
    private void DismissReminderBanner() => ReminderBanner = string.Empty;
}

/// <summary>多画面一路:独立播放会话 + 频道信息(格子关闭/回全屏用)。</summary>
public sealed class MultiviewCellViewModel(
    VideoPlayerSession session, string channelId, string channelName, string url,
    IReadOnlyDictionary<string, string>? headers = null)
{
    public VideoPlayerSession Session { get; } = session;

    public string ChannelId { get; } = channelId;

    public string ChannelName { get; } = channelName;

    public string Url { get; } = url;

    public IReadOnlyDictionary<string, string>? Headers { get; } = headers;
}
