using System.Collections.ObjectModel;
using Avalonia.Threading;
using CView.Infrastructure.Caching;
using CView.Infrastructure.Messaging;
using CView.Infrastructure.Music;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Playback;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.ViewModels.Events;
using CView.Modules.Music.ViewModels.Player;
using CView.Playback.Engine;
using CView.Shell.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CodeWF.Toolkit.EventBus;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Player;

/// <summary>
/// 音乐播放中心(QQ 音乐式常驻播放形态):队列 + 三播放模式 + 自动连播 + 音量/模式记忆。
/// 每条目一个 <see cref="PlayerViewModel" /> 会话,节拍器在本类驱动(进度回填/续播/歌词推进/连播);
/// 本地曲目带续播与进度落盘,在线歌走点播(有进度可 seek),电台保持直播态。
/// </summary>
public partial class NowPlayingViewModel : ObservableObject
{
    private readonly Func<VideoPlayerSession> _playerFactory;
    private readonly SettingsStore _settings;
    private readonly PlaybackProgressStore _playback;
    private readonly Func<NowPlayingItem, Uri, bool, Task<PlayerViewModel>>? _opener;
    private readonly Random _random;
    private readonly IEventBus _eventBus;

    private PlayerViewModel? _current;
    private DispatcherTimer? _ticker;
    private readonly List<int> _shuffleOrder = [];
    private int _shufflePos = -1;
    private int _consecutiveFailures;
    private bool _advancing;
    private int _coverRequest;
    private int _eqPreset = -1; // 音效预置(M104;随设置持久化,换歌恢复)
    private static readonly HttpClient CoverHttp = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <param name="eventBus">换歌事件发到哪条总线(缺省全局进程内总线;宿主与测试传入自己那条)。</param>
    public NowPlayingViewModel(Func<VideoPlayerSession> playerFactory, SettingsStore settings,
        PlaybackProgressStore playback,
        Func<NowPlayingItem, Uri, bool, Task<PlayerViewModel>>? opener = null, Random? random = null,
        IEventBus? eventBus = null)
    {
        _playerFactory = playerFactory;
        _settings = settings;
        _playback = playback;
        _opener = opener;
        _random = random ?? new Random();
        _eventBus = eventBus ?? InProcessEventBus.Instance;
        var saved = settings.Load();
        Mode = ParseMode(saved.MusicPlayMode);
        Volume = Math.Clamp(saved.Volume, 0.0, 1.0);
        ShowDeskLyrics = saved.DeskLyricsEnabled;
        DeskLyricsFontSize = saved.DeskLyricsFontSize is > 8 and < 72 ? saved.DeskLyricsFontSize : 17;
        DeskLyricsLocked = saved.DeskLyricsLocked;
    }

    /// <summary>播放队列(顺序 = 播放顺序;随机模式下由洗牌序列决定游标)。</summary>
    public ObservableCollection<QueueRowViewModel> Queue { get; } = [];

    /// <summary>当前会话(进度/歌词/暂停等全部能力面;UI 直接绑定,换歌时整体替换)。</summary>
    [ObservableProperty]
    public partial PlayerViewModel? Session { get; private set; }

    /// <summary>播放页展开态(点底部条「播放中心」向上展开;任何页面导航自动收起)。</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>播放页当前 Tab:lyrics 歌词 / queue 播放队列(原型 player-tabs 二选一,不同屏)。</summary>
    public const string TabLyrics = "lyrics";
    public const string TabQueue = "queue";

    [ObservableProperty]
    public partial string PlayerTab { get; set; } = TabLyrics;

    public bool IsLyricsTab => PlayerTab == TabLyrics;
    public bool IsQueueTab => PlayerTab == TabQueue;

    partial void OnPlayerTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsLyricsTab));
        OnPropertyChanged(nameof(IsQueueTab));
    }

    /// <summary>当前条目的专辑名(播放页标题下「歌手 · 专辑」副行;没有专辑只显歌手)。</summary>
    public string CurrentAlbum => CurrentItem?.Album is { Length: > 0 } album && album != "未知专辑"
        ? album
        : string.Empty;

    /// <summary>播放页标题副行:「歌手 · 专辑」。</summary>
    public string CurrentSubline =>
        CurrentAlbum.Length > 0 ? $"{CurrentItem?.Artist} · {CurrentAlbum}" : CurrentItem?.Artist ?? string.Empty;

    /// <summary>条目数与当前位次同步到队列行(序号/「正在播放」标记)。</summary>
    private void SyncQueueRows()
    {
        for (var i = 0; i < Queue.Count; i++)
        {
            Queue[i].Number = (i + 1).ToString("00");
            Queue[i].IsCurrent = i == CurrentIndex;
        }

        OnPropertyChanged(nameof(CurrentSubline));
    }

    /// <summary>桌面歌词开关(持久化;悬浮窗由产品宿主按此开关挂/摘)。</summary>
    [ObservableProperty]
    public partial bool ShowDeskLyrics { get; set; }

    /// <summary>桌面歌词主行字号(持久化;设置页三档 14/17/22,M99)。</summary>
    [ObservableProperty]
    public partial double DeskLyricsFontSize { get; set; }

    /// <summary>桌面歌词锁定(M112:悬浮窗点击穿透,防误拖;持久化;悬浮窗按此挂/摘)。</summary>
    [ObservableProperty]
    public partial bool DeskLyricsLocked { get; set; }

    /// <summary>桌面歌词当前行(无歌词/无会话为空串=窗体自适应隐藏)。</summary>
    [ObservableProperty]
    public partial string DeskLyricsLine { get; private set; } = string.Empty;

    /// <summary>桌面歌词下一行(弱化显示)。</summary>
    [ObservableProperty]
    public partial string DeskLyricsNextLine { get; private set; } = string.Empty;

    /// <summary>队列当前位置(无 -1)。</summary>
    [ObservableProperty]
    public partial int CurrentIndex { get; private set; } = -1;

    /// <summary>播放模式(持久化)。</summary>
    [ObservableProperty]
    public partial MusicPlayMode Mode { get; set; }

    /// <summary>音量 0~1(写穿当前会话并持久化;会话替换时自动带过去)。</summary>
    [ObservableProperty]
    public partial double Volume { get; set; } = 1.0;

    /// <summary>音量百分比 0~100(滑条展示形态;读写都换算到 0~1 的 Volume)。</summary>
    public double VolumePercent
    {
        get => Math.Round(Volume * 100);
        set => Volume = Math.Clamp(value / 100.0, 0.0, 1.0);
    }

    /// <summary>播放中心状态提示(连播失败等;播放页展示)。</summary>
    [ObservableProperty]
    public partial string Hint { get; set; } = string.Empty;

    // —— 当前曲目收藏(M92) ——

    private Func<string, bool>? _trackFavoriteGetter;
    private Action<string, bool>? _trackFavoriteSetter;

    /// <summary>宿主接线当前曲目收藏读写(路径以库形态归一;在线/电台条目不可收藏)。</summary>
    public void ConfigureTrackFavorites(Func<string, bool> getter, Action<string, bool> setter)
    {
        _trackFavoriteGetter = getter;
        _trackFavoriteSetter = setter;
        RefreshFavoriteState();
    }

    /// <summary>当前条目可收藏:仅本地曲目(在线/电台条目在库里没有文件行)。</summary>
    public bool CanFavoriteCurrent => CurrentItem is { Kind: NowPlayingKinds.Local };

    /// <summary>当前曲目收藏态(接线后按库即时读;未接线/不可收藏恒 false)。</summary>
    public bool IsCurrentFavorite => CanFavoriteCurrent && (_trackFavoriteGetter?.Invoke(CurrentItem!.PlayTarget) ?? false);

    /// <summary>收藏键字形(♥/♡)。</summary>
    public string CurrentFavoriteGlyph => IsCurrentFavorite ? "♥" : "♡";

    /// <summary>收藏键弱化态(在线/电台条目;点击只给提示)。</summary>
    public bool ShowFavoriteDim => !CanFavoriteCurrent;

    /// <summary>收藏态随换歌/接线/切换刷新。</summary>
    private void RefreshFavoriteState()
    {
        OnPropertyChanged(nameof(CanFavoriteCurrent));
        OnPropertyChanged(nameof(IsCurrentFavorite));
        OnPropertyChanged(nameof(CurrentFavoriteGlyph));
        OnPropertyChanged(nameof(ShowFavoriteDim));
    }

    /// <summary>播放页「问问 AI」:模块抛当前曲目上下文,宿主接壳层浮窗(模块不经 Shell 引用,M96)。</summary>
    public event EventHandler<string>? AskAiRequested;

    /// <summary>预填草稿并请求打开 AI 浮窗(草稿模式不自动发送,用户可改)。</summary>
    [RelayCommand]
    private void AskAi()
    {
        var prompt = CurrentItem is { } item
            ? $"正在播放《{item.Title}》 - {item.Artist},"
            : string.Empty;
        AskAiRequested?.Invoke(this, prompt);
    }

    // —— 队列快照(M110):退出保存,重开装回不自动播 ——

    private static readonly System.Text.Json.JsonSerializerOptions SnapshotOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>存队列快照(关窗时调用;当前曲目位置一并记)。</summary>
    public void SaveQueueSnapshot()
    {
        try
        {
            var snapshot = new { index = CurrentIndex, items = Queue.Select(r => r.Item).ToList() };
            var raw = System.Text.Json.JsonSerializer.Serialize(snapshot, SnapshotOptions);
            _settings.Save(_settings.Load() with { QueueSnapshot = raw });
        }
        catch (Exception)
        {
            // 快照失败不影响退出(下次无恢复)。
        }
    }

    /// <summary>恢复队列快照(开库调用;装队列不自动播,点队列条目/播放键即续)。失败返回 false 不扰启动。</summary>
    public bool RestoreQueueSnapshot()
    {
        try
        {
            var raw = _settings.Load().QueueSnapshot;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            using var document = System.Text.Json.JsonDocument.Parse(raw);
            var index = document.RootElement.GetProperty("index").GetInt32();
            var items = System.Text.Json.JsonSerializer.Deserialize<List<NowPlayingItem>>(
                document.RootElement.GetProperty("items").GetRawText(), SnapshotOptions);
            if (items is null || items.Count == 0)
            {
                return false;
            }

            Queue.Clear();
            foreach (var item in items)
            {
                Queue.Add(new QueueRowViewModel(item, RemoveRow));
            }

            CurrentIndex = Math.Clamp(index, 0, Queue.Count - 1);
            ShuffleAnchorCurrent();
            SyncQueueRows();
            Hint = Tr.R(Lang.Player.QueueRestoredHint);
            // 没有会话也让播放条有封面可显(恢复的是「上次听到哪」,不是在播)。
            if (CurrentItem is { } restored)
            {
                _ = LoadCoverAsync(restored, CurrentIndex);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>队列概览文本(AI queue_info 工具数据面;当前条目带 ◀ 标记,M95)。</summary>
    public string QueueInfo()
    {
        if (Queue.Count == 0)
        {
            return "队列为空";
        }

        var lines = Queue.Select((row, index) =>
        {
            var current = index == CurrentIndex ? "  ◀ 正在播放" : string.Empty;
            return $"{index + 1}. {row.Title} - {row.Artist}{current}";
        });
        return $"队列 {Queue.Count} 首,当前第 {CurrentIndex + 1} 首:\n" + string.Join("\n", lines);
    }

    /// <summary>切下一首并回报新曲目(AI queue_next 工具;队列为空给提示)。</summary>
    public async Task<string> SkipNextAsync()
    {
        if (Queue.Count == 0)
        {
            return "队列为空,没有下一首";
        }

        await NextAsync();
        return CurrentItem is { } item ? $"已切到下一首:{item.Title} - {item.Artist}" : "已切下一首";
    }

    /// <summary>切上一首并回报新曲目(AI queue_previous 工具)。</summary>
    public async Task<string> SkipPreviousAsync()
    {
        if (Queue.Count == 0)
        {
            return "队列为空,没有上一首";
        }

        await PreviousAsync();
        return CurrentItem is { } item ? $"已切到上一首:{item.Title} - {item.Artist}" : "已切上一首";
    }

    /// <summary>切换当前曲目收藏:本地写库即时回显;在线/电台给提示不报错。</summary>
    [RelayCommand]
    private void ToggleCurrentFavorite()
    {
        var item = CurrentItem;
        if (item is null)
        {
            return;
        }

        if (!CanFavoriteCurrent)
        {
            Hint = Tr.R(Lang.Player.FavUnavailable);
            return;
        }

        var now = !IsCurrentFavorite;
        _trackFavoriteSetter?.Invoke(item.PlayTarget, now);
        RefreshFavoriteState();
        Hint = Tr.F(now ? Lang.Player.FavOnFormat : Lang.Player.FavOffFormat, item.Title);
    }

    /// <summary>当前条目封面位图(本地文件/在线 URL;null 回落图标)。</summary>
    [ObservableProperty]
    public partial Avalonia.Media.Imaging.Bitmap? CoverImage { get; private set; }

    public bool HasSession => Session is not null;

    /// <summary>设置存取(悬浮窗位置记忆等旁路读写)。</summary>
    public SettingsStore Settings => _settings;

    /// <summary>当前播放条目(封面/歌名/歌手显示用;无则 null)。</summary>
    public NowPlayingItem? CurrentItem =>
        CurrentIndex >= 0 && CurrentIndex < Queue.Count ? Queue[CurrentIndex].Item : null;

    /// <summary>来源/音质徽标(QQ 音乐底部条「标准」位):直播/无损/HQ/标准/本地,取真实参数不硬标。</summary>
    public string QualityBadge => CurrentItem?.Kind switch
    {
        NowPlayingKinds.Station => Tr.R(Lang.Player.QualityLive),
        NowPlayingKinds.Online => QualityFromBr(CurrentItem.OnlineSource?.Br ?? 320),
        _ => Tr.R(Lang.Player.QualityLocal),
    };

    private static string QualityFromBr(int br) => br switch
    {
        >= 999 => Tr.R(Lang.Player.QualityLossless),
        >= 320 => Tr.R(Lang.Player.QualityHq),
        _ => Tr.R(Lang.Player.QualityStandard),
    };

    /// <summary>模式徽标(🔁 列表循环 / 🔂 单曲循环 / 🔀 随机)。</summary>
    public string ModeGlyph => Mode switch
    {
        MusicPlayMode.OneLoop => "🔂",
        MusicPlayMode.Shuffle => "🔀",
        _ => "🔁",
    };

    /// <summary>播放模式三态(Lucide 图标可见性绑定;QQ 音乐式单色控制排)。</summary>
    public bool IsLoopMode => Mode == MusicPlayMode.Loop;
    public bool IsOneLoopMode => Mode == MusicPlayMode.OneLoop;
    public bool IsShuffleMode => Mode == MusicPlayMode.Shuffle;

    public string ModeTip => Mode switch
    {
        MusicPlayMode.OneLoop => Tr.R(Lang.Player.ModeOneLoop),
        MusicPlayMode.Shuffle => Tr.R(Lang.Player.ModeShuffle),
        _ => Tr.R(Lang.Player.ModeLoop),
    };

    partial void OnSessionChanged(PlayerViewModel? value) => OnPropertyChanged(nameof(HasSession));

    partial void OnCurrentIndexChanged(int value)
    {
        OnPropertyChanged(nameof(CurrentItem));
        OnPropertyChanged(nameof(QualityBadge)); // 换歌联动来源/音质徽标(QQ 音乐式)。
        OnPropertyChanged(nameof(CurrentAlbum));
        SyncQueueRows();
        RefreshFavoriteState(); // 换歌联动收藏键字形。
        PublishNowPlayingChanged();
    }

    /// <summary>经进程内事件总线广播当前播放变化:曲库行高亮、宿主窗口标题跟播各自订阅,互不引用。</summary>
    private void PublishNowPlayingChanged()
    {
        var item = CurrentItem;
        _eventBus.Publish(new NowPlayingChangedEvent(
            item?.Title, item?.Artist, item?.Kind ?? NowPlayingKinds.Local, item));
    }

    partial void OnModeChanged(MusicPlayMode value)
    {
        OnPropertyChanged(nameof(ModeGlyph));
        OnPropertyChanged(nameof(ModeTip));
        OnPropertyChanged(nameof(IsLoopMode));
        OnPropertyChanged(nameof(IsOneLoopMode));
        OnPropertyChanged(nameof(IsShuffleMode));
        ShuffleAnchorCurrent();
        SaveSettings();
    }

    partial void OnVolumeChanged(double value)
    {
        OnPropertyChanged(nameof(VolumePercent));
        if (Session is { } session)
        {
            session.Volume = value;
        }

        SaveSettings();
    }

    partial void OnShowDeskLyricsChanged(bool value)
    {
        UpdateDeskLyrics();
        SaveSettings();
    }

    partial void OnDeskLyricsFontSizeChanged(double value)
    {
        SaveSettings(); // 悬浮窗绑定此属性,字号即时生效
    }

    partial void OnDeskLyricsLockedChanged(bool value)
    {
        SaveSettings(); // 悬浮窗订阅此属性切换点击穿透
    }

    /// <summary>入队并起播(曲库/在线搜索/电台统一入口;items 由调用方构造)。</summary>
    public async Task PlayQueueAsync(IReadOnlyList<NowPlayingItem> items, int startIndex)
    {
        if (items.Count == 0)
        {
            return;
        }

        Queue.Clear();
        foreach (var item in items)
        {
            Queue.Add(new QueueRowViewModel(item, RemoveRow));
        }

        CurrentIndex = Math.Clamp(startIndex, 0, items.Count - 1);
        ShuffleAnchorCurrent();
        SyncQueueRows();
        await StartAtAsync(CurrentIndex, resetFailures: true);
    }

    /// <summary>收编 PlayerReady 旧路径(AI 工具/Shell 直播)的会话进常驻条;单条占位,无连播语义。</summary>
    public Task AdoptAsync(PlayerViewModel player)
    {
        StopCurrent();
        Queue.Clear();
        Queue.Add(new QueueRowViewModel(
            new NowPlayingItem(player.Title, Kind: NowPlayingKinds.Station,
                PlayTarget: player.Source.ToString()), RemoveRow));
        CurrentIndex = 0;
        SyncQueueRows();
        _consecutiveFailures = 0;
        Hint = string.Empty;
        SetSession(player);
        return Task.CompletedTask;
    }

    /// <summary>手动下一首(单曲循环也切下一首,它只影响播完自动连播;随机按洗牌序列)。</summary>
    [RelayCommand]
    public Task NextAsync() => StartAtAsync(NextIndexOf(+1), resetFailures: true);

    /// <summary>手动上一首(队列头循环;随机按洗牌序列回退)。</summary>
    [RelayCommand]
    public Task PreviousAsync() => StartAtAsync(NextIndexOf(-1), resetFailures: true);

    /// <summary>跳队列指定条目起播(播放页队列点选)。</summary>
    public async Task PlayAtAsync(int index)
    {
        if (index < 0 || index >= Queue.Count)
        {
            return;
        }

        CurrentIndex = index;
        ShufflePosSync(index);
        await StartAtAsync(index, resetFailures: true);
    }

    /// <summary>队列行移除回调(按即时索引删;删除当前之前的条目时游标前移)。</summary>
    public void RemoveRow(QueueRowViewModel row) => RemoveAt(Queue.IndexOf(row));

    /// <summary>
    /// 下一首播放(QQ 音乐式右键动作):无会话时直接起播;有会话则插到当前曲目之后。
    /// </summary>
    public void InsertNext(NowPlayingItem item)
    {
        if (CurrentIndex < 0 || CurrentIndex >= Queue.Count)
        {
            _ = PlayQueueAsync([item], 0);
            return;
        }

        Queue.Insert(CurrentIndex + 1, new QueueRowViewModel(item, RemoveRow));
        SyncQueueRows();
    }

    /// <summary>移除队列条目(当前播放条不可移)。</summary>
    public void RemoveAt(int index)
    {
        if (index < 0 || index >= Queue.Count || index == CurrentIndex)
        {
            return;
        }

        Queue.RemoveAt(index);
        if (index < CurrentIndex)
        {
            CurrentIndex--;
        }

        ShuffleAnchorCurrent();
        SyncQueueRows();
    }

    /// <summary>播放模式循环切换(列表循环 → 单曲循环 → 随机)。</summary>
    [RelayCommand]
    private void CycleMode() => Mode = (MusicPlayMode)(((int)Mode + 1) % 3);

    /// <summary>暂停/继续(转发当前会话);没有会话但队列里有曲目(退出恢复的队列)时,播放键从当前位次续播。</summary>
    [RelayCommand]
    private void Toggle()
    {
        if (Session is { } session)
        {
            session.ToggleCommand.Execute(null);
        }
        else if (CurrentIndex >= 0)
        {
            _ = PlayAtAsync(CurrentIndex);
        }
    }

    /// <summary>播放条「播放中心」键:展开则收起,收起则展开到歌词 Tab。</summary>
    [RelayCommand]
    private void ToggleExpand()
    {
        if (IsExpanded)
        {
            IsExpanded = false;
            return;
        }

        PlayerTab = TabLyrics;
        IsExpanded = true;
    }

    /// <summary>播放条「队列」键:展开播放页并落「播放队列」Tab(原型 #queueButton)。</summary>
    [RelayCommand]
    private void OpenQueue()
    {
        PlayerTab = TabQueue;
        IsExpanded = true;
    }

    [RelayCommand]
    private void ShowLyricsTab() => PlayerTab = TabLyrics;

    [RelayCommand]
    private void ShowQueueTab() => PlayerTab = TabQueue;

    [RelayCommand]
    private void Collapse() => IsExpanded = false;

    /// <summary>静音切换(转发当前会话;静音态随会话,音量值单独持久化)。</summary>
    [RelayCommand]
    private void ToggleMute() => Session?.ToggleMuteCommand.Execute(null);

    /// <summary>桌面歌词开关。</summary>
    [RelayCommand]
    private void ToggleDeskLyrics() => ShowDeskLyrics = !ShowDeskLyrics;

    private PlayerViewModel? _hookedForLyrics;

    /// <summary>挂当前会话的歌词推进:逐拍刷新桌面歌词两行文本(换会话退订旧的)。</summary>
    private void HookDeskLyrics(PlayerViewModel? player)
    {
        if (ReferenceEquals(_hookedForLyrics, player))
        {
            return;
        }

        if (_hookedForLyrics is { } old)
        {
            old.PropertyChanged -= OnSessionLyricPropertyChanged;
        }

        _hookedForLyrics = player;
        if (player is not null)
        {
            player.PropertyChanged += OnSessionLyricPropertyChanged;
        }
    }

    private void OnSessionLyricPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.LyricCurrentIndex))
        {
            UpdateDeskLyrics();
        }
    }

    /// <summary>按当前会话歌词行刷新桌面歌词(无会话/无歌词清空)。</summary>
    private void UpdateDeskLyrics()
    {
        var session = Session;
        if (session is null || session.LyricLines.Count == 0)
        {
            DeskLyricsLine = string.Empty;
            DeskLyricsNextLine = string.Empty;
            return;
        }

        var index = session.LyricCurrentIndex;
        DeskLyricsLine = index >= 0 && index < session.LyricLines.Count
            ? session.LyricLines[index].Text
            : string.Empty;
        DeskLyricsNextLine = index + 1 >= 0 && index + 1 < session.LyricLines.Count
            ? session.LyricLines[index + 1].Text
            : string.Empty;
    }

    // —— 内部:统一入口 ——

    /// <summary>起播指定条目:停旧 → 打开 → 挂连播;失败自动跳下一首。</summary>
    private async Task StartAtAsync(int index, bool resetFailures)
    {
        if (index < 0 || index >= Queue.Count || _advancing)
        {
            return;
        }

        _advancing = true;
        try
        {
            if (resetFailures)
            {
                _consecutiveFailures = 0;
            }

            CurrentIndex = index;
            OnPropertyChanged(nameof(CurrentItem));
            var item = Queue[index].Item;
            if (item.OnlineRef is { } song && item.OnlineSource is { } config
                && (item.CoverUrl is null || item.LyricsText is null))
            {
                // QQ音乐式详情补全:封面与歌词按歌曲 id 拉取,回写队列(失败不阻塞播放)。
                item = await EnrichOnlineItemAsync(item, config, song);
                Queue[index].Enrich(item);
                OnPropertyChanged(nameof(CurrentItem));
            }

            StopCurrent();
            try
            {
                var player = await OpenItemAsync(item);
                Hint = string.Empty;
                SetSession(player);
                _ = LoadCoverAsync(item, index);
            }
            catch (Exception ex)
            {
                // 失败链:先放锁再递进下一首(await 链,整圈全失败才停)。
                // 兜底放宽为全量捕获:直链串异常(UriFormat/NotSupported)、HTTP 超时(TaskCanceled)、
                // libvlc 初始化失败等任何单条目错误都按跳下一首走,绝不逃出 fire-and-forget 任务
                // 让点击静默无反应。本路径全程 CancellationToken.None,无真实取消源。
                _advancing = false;
                HandleFailure(item, ex);
                if (_consecutiveFailures < Queue.Count && Queue.Count > 0)
                {
                    await StartAtAsync(NextIndexOf(+1), resetFailures: false);
                }
            }
        }
        finally
        {
            _advancing = false;
        }
    }

    /// <summary>在线条目详情补全:封面 URL(types=pic)与歌词(types=lyric);任一失败维持原值。</summary>
    private static async Task<NowPlayingItem> EnrichOnlineItemAsync(
        NowPlayingItem item, MusicSourceConfig config, OnlineSong song)
    {
        var provider = MusicSourceProviders.Resolve(config.Kind);
        if (provider is null)
        {
            return item;
        }

        var coverUrl = item.CoverUrl;
        var lyrics = item.LyricsText;
        try
        {
            // 直链/歌词走进程内缓存:重播同一首不再打 pic/lyric 接口。
            var songKey = MusicCacheKeys.CoverUrl(song.SourceId, song.SongId, song.PicId);
            coverUrl ??= MemoryStore.Shared.Get<string>(songKey);
            coverUrl ??= await provider.FetchCoverUrlAsync(config, song, CancellationToken.None);
            if (coverUrl is not null)
            {
                MemoryStore.Shared.Set(songKey, coverUrl);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
        }

        try
        {
            var lyricKey = MusicCacheKeys.Lyric(song.SourceId, song.SongId, song.LyricId);
            lyrics ??= MemoryStore.Shared.Get<string>(lyricKey);
            lyrics ??= await provider.FetchLyricAsync(config, song, CancellationToken.None);
            if (lyrics is not null)
            {
                MemoryStore.Shared.Set(lyricKey, lyrics);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            or MusicSourceException or TaskCanceledException)
        {
        }

        return item with { CoverUrl = coverUrl, LyricsText = lyrics };
    }

    /// <summary>打开单条目:在线先解析直链(带时效,连播时重新解析),本地带续播与落盘,电台直播态。</summary>
    private async Task<PlayerViewModel> OpenItemAsync(NowPlayingItem item)
    {
        PlayerViewModel player;
        if (_opener is { } opener)
        {
            // 测试/自定义打开器:会话由外部构造,共同尾部(歌词/音量/连播挂接/起播)照常生效。
            player = await opener(item, new Uri(item.PlayTarget), !item.IsSeekable);
        }
        else
        {
            var target = item.PlayTarget;
            if (item.OnlineRef is { } song && item.OnlineSource is { } config)
            {
                var provider = MusicSourceProviders.Resolve(config.Kind)
                    ?? throw new MusicSourceException(Tr.F(Lang.Player.UnknownSourceKindFormat, config.Kind));
                target = await provider.ResolvePlayUrlAsync(config, song);
            }

            var uri = new Uri(target);
            string? persistPath = null;
            long resume = 0;
            Action<long, long>? persist = null;
            if (item.Kind == NowPlayingKinds.Local && uri.IsFile)
            {
                persistPath = uri.LocalPath;
                resume = _playback.GetResumable(persistPath)?.PositionMs ?? 0;
                persist = (position, duration) => _playback.Save(persistPath, position, duration);
            }

            player = await PlayerViewModel.CreateAsync(_playerFactory, item.Title, uri,
                resume, persist, isLive: !item.IsSeekable, autoNext: false);
        }

        // —— 共同尾部 ——
        player.ExternalLyricsText = item.LyricsText;
        player.Volume = Volume;
        if (item.IsSeekable)
        {
            // 连播挂 TickAutoNext(尾前 800ms 触发);单曲循环挂重播当前条目。
            player.AttachNext(Mode == MusicPlayMode.OneLoop ? item.Title : PeekNextTitle(+1),
                () => Mode == MusicPlayMode.OneLoop
                    ? StartAtAsync(CurrentIndex, resetFailures: true)
                    : NextAsync());
        }

        player.Open(player.Source);
        return player;
    }

    /// <summary>单条起播失败:计数与提示(递进由调用方 await 链继续)。</summary>
    private void HandleFailure(NowPlayingItem item, Exception ex)
    {
        _consecutiveFailures++;
        System.Diagnostics.Trace.WriteLine($"[CView] 播放失败({item.Title}):{ex.Message}");
        if (_consecutiveFailures >= Queue.Count)
        {
            Hint = Tr.F(Lang.Player.PlayFailedFormat, item.Title);
            Session = null;
        }
    }

    /// <summary>按模式算下一个索引:环形;Shuffle 沿洗牌序列,走完重洗(列表循环语义)。</summary>
    private int NextIndexOf(int direction)
    {
        if (Queue.Count == 0)
        {
            return -1;
        }

        if (Mode == MusicPlayMode.Shuffle && _shuffleOrder.Count == Queue.Count)
        {
            var pos = _shufflePos + direction;
            if (pos < 0)
            {
                pos = Queue.Count - 1;
            }
            else if (pos >= Queue.Count)
            {
                ShuffleAnchorCurrent(); // 走完一轮重洗,当前曲作新序列头。
                pos = Math.Min(1, Queue.Count - 1);
            }

            _shufflePos = pos;
            return _shuffleOrder[pos];
        }

        return (CurrentIndex + direction + Queue.Count) % Queue.Count;
    }

    /// <summary>预览下一首标题(AttachNext 展示用;不推进游标)。</summary>
    private string PeekNextTitle(int direction)
    {
        if (Queue.Count == 0)
        {
            return string.Empty;
        }

        if (Mode == MusicPlayMode.Shuffle && _shuffleOrder.Count == Queue.Count)
        {
            var pos = (_shufflePos + direction + Queue.Count) % Queue.Count;
            return Queue[_shuffleOrder[pos]].Title;
        }

        return Queue[(CurrentIndex + direction + Queue.Count) % Queue.Count].Title;
    }

    /// <summary>洗牌序列以当前曲为头重建(入队/模式切换/走完一轮时)。</summary>
    private void ShuffleAnchorCurrent()
    {
        if (Queue.Count == 0)
        {
            _shuffleOrder.Clear();
            _shufflePos = -1;
            return;
        }

        var anchor = CurrentIndex < 0 ? 0 : CurrentIndex;
        var rest = Enumerable.Range(0, Queue.Count).Where(i => i != anchor).ToList();
        for (var i = rest.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (rest[i], rest[j]) = (rest[j], rest[i]);
        }

        _shuffleOrder.Clear();
        _shuffleOrder.Add(anchor);
        _shuffleOrder.AddRange(rest);
        _shufflePos = 0;
    }

    private void ShufflePosSync(int index)
    {
        var pos = _shuffleOrder.IndexOf(index);
        if (pos >= 0)
        {
            _shufflePos = pos;
        }
    }

    /// <summary>加载当前条目封面:在线 URL 下载 / 本地文件;仅当仍是当前条目时生效(防切歌竞态)。</summary>
    private async Task LoadCoverAsync(NowPlayingItem item, int index)
    {
        var request = ++_coverRequest;
        Avalonia.Media.Imaging.Bitmap? image = null;
        var source = item.CoverPath ?? item.CoverUrl;
        try
        {
            if (!string.IsNullOrWhiteSpace(source))
            {
                if (Uri.TryCreate(source, UriKind.Absolute, out var parsed) && !parsed.IsFile)
                {
                    await using var stream = await CoverHttp.GetStreamAsync(parsed, CancellationToken.None);
                    image = new Avalonia.Media.Imaging.Bitmap(stream);
                }
                else if (File.Exists(source))
                {
                    await using var stream = File.OpenRead(source);
                    image = new Avalonia.Media.Imaging.Bitmap(stream);
                }
            }
        }
        catch (Exception)
        {
            // 封面加载失败回落图标。
        }

        if (request == _coverRequest && CurrentIndex == index && CurrentIndex >= 0)
        {
            CoverImage = image;
        }
        else
        {
            image?.Dispose();
        }
    }

    private void SetSession(PlayerViewModel player)
    {
        _current = player;
        Session = player;
        EnsureTicker();
        HookDeskLyrics(player);
        HookEqualizer(player); // 音效预置持久化(M104)
        UpdateDeskLyrics();
        player.RefreshFromPlayer();
    }

    /// <summary>音效预置持久化(M104):换歌恢复保存档;用户循环切换时写档。</summary>
    private void HookEqualizer(PlayerViewModel player)
    {
        player.EqualizerChanged += OnEqualizerChanged;
        if (player.ShowEq && _eqPreset >= 0)
        {
            player.ApplyEqualizer(_eqPreset); // 恢复上次档(libvlc 会话才有 EQ)
        }
    }

    private void OnEqualizerChanged(object? sender, int preset)
    {
        _eqPreset = preset;
        SaveSettings();
    }

    private void StopCurrent()
    {
        if (_current is not { } old)
        {
            return;
        }

        try
        {
            // 进度收尾落盘(本地曲目;最后 10 秒内 Save 自动清零)。
            old.Persist?.Invoke(old.Session.TimeMs, old.Session.LengthMs);
            old.Stop();
            if (old.Session is not VideoPlayerSession)
            {
                // libvlc 共享单例不能销毁;Arc 等按次创建的会话用完即释(对齐 PlayerWindow 语义)。
                old.Session.Dispose();
            }
        }
        catch (Exception)
        {
            // 停旧会话失败不挡切歌(会话可能已自行结束)。
        }

        _current = null;
    }

    /// <summary>宿主节拍器:进度回填(含续播时机/歌词推进/自动连播)+ 本地曲目进度落盘。</summary>
    private void EnsureTicker()
    {
        if (_ticker is not null)
        {
            return;
        }

        _ticker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _ticker.Tick += (_, _) =>
        {
            if (_current is not { } player)
            {
                return;
            }

            player.RefreshFromPlayer();
            if (player.IsPlaying && player.Session.LengthMs > 0)
            {
                player.Persist?.Invoke(player.Session.TimeMs, player.Session.LengthMs);
            }
        };
        _ticker.Start();
    }

    private void SaveSettings()
    {
        try
        {
            _settings.Save(_settings.Load() with
            {
                Volume = Volume,
                MusicPlayMode = ModeKey(Mode),
                DeskLyricsEnabled = ShowDeskLyrics,
                DeskLyricsFontSize = DeskLyricsFontSize,
                DeskLyricsLocked = DeskLyricsLocked,
                EqualizerPreset = _eqPreset,
            });
        }
        catch (Exception)
        {
            // 设置落盘失败不影响播放。
        }
    }

    internal static string ModeKey(MusicPlayMode mode) => mode switch
    {
        MusicPlayMode.OneLoop => "one-loop",
        MusicPlayMode.Shuffle => "shuffle",
        _ => "loop",
    };

    internal static MusicPlayMode ParseMode(string key) => key switch
    {
        "one-loop" => MusicPlayMode.OneLoop,
        "shuffle" => MusicPlayMode.Shuffle,
        _ => MusicPlayMode.Loop,
    };
}
