using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Content.Iptv;
using CView.Infrastructure.TV;
using CView.Playback.Engine;
using CView.Playback.Ffmpeg;
using CView.Playback.TvClip;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>电视直播面板:分组频道墙、收藏/最近、数字键切台、节目单与回看、30 秒片段录制。</summary>
public partial class TVViewModel : ObservableObject
{
    private readonly TVDatabase _db;
    private readonly TvLogoCache _logoCache;
    private readonly System.Net.Http.HttpClient _logoHttp = new();
    private readonly SemaphoreSlim _logoGate = new(4, 4);
    private readonly Action<string, string> _playFile;
    private readonly ConcurrentDictionary<string, IImage?> _logoMemory = new();
    private readonly List<TVChannelItemViewModel> _allItems = [];
    private DispatcherTimer? _digitTimer;
    private CancellationTokenSource? _recordCts;

    public TVViewModel(TVDatabase database, Func<VideoPlayerSession> playerFactory,
        Action<string, string> playFile)
    {
        _db = database;
        PlayerFactory = playerFactory;
        _playFile = playFile;
        _logoCache = new TvLogoCache(
            Path.Combine(Path.GetDirectoryName(database.DbPath) ?? ".", "Logos"));
        ReloadPlaylists();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; }

    public ObservableCollection<TVPlaylist> Playlists { get; } = new();

    public ObservableCollection<TVChannelItemViewModel> ChannelItems { get; } = new();

    public ObservableCollection<CinemaChipViewModel> GroupChips { get; } = new();

    [ObservableProperty]
    public partial TVPlaylist? SelectedPlaylist { get; set; }

    [ObservableProperty]
    public partial TVChannelItemViewModel? SelectedItem { get; set; }

    [ObservableProperty]
    public partial IImage? SelectedLogo { get; private set; }

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "导入 M3U 文件或在线地址开始。";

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
        foreach (var group in channels
                     .Select(c => c.GroupTitle?.Trim())
                     .Where(g => !string.IsNullOrEmpty(g))
                     .GroupBy(g => g!)
                     .OrderByDescending(g => g.Count())
                     .Take(24))
        {
            GroupChips.Add(new CinemaChipViewModel(
                $"{group.Key} {group.Count()}", false, chip => SelectGroup(chip), group.Key));
        }
    }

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
            items = items.Where(i => i.GroupTitle == group.Value);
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
        if (SelectedItem is not null && !ChannelItems.Contains(SelectedItem))
        {
            SelectedItem = ChannelItems.FirstOrDefault();
        }
    }

    public string ChannelCountLine => $"{ChannelItems.Count} / {_allItems.Count} 个频道";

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
            using var http = new HttpClient();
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
            using var http = new HttpClient();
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
        PlayRequested?.Invoke(this, item.Channel);
        TouchRecent(item.Channel);
        _playFile(item.Name, item.Channel.Url);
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
        _playFile($"{label} {program.Title}", url);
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
    }

    private static string HHmm(long ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("HH:mm");

    private void ReloadPlaylists()
    {
        Playlists.Clear();
        foreach (var playlist in _db.GetPlaylists())
        {
            Playlists.Add(playlist);
        }

        SelectedPlaylist = Playlists.FirstOrDefault();
    }
}
