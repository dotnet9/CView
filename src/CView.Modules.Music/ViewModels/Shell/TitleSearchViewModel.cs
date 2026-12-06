using System.Collections.ObjectModel;
using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Rows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.ViewModels.Shell;

/// <summary>
/// 标题栏居中搜索(原型 .titlebar-search/.search-pop):「电台/音乐」单选 + 200px 搜索框;
/// 点击输入框弹联想层——曲库源行(音乐档)+ 最近 4 个关键词(超 4 字截「...」收尾,ToolTip 显全词)
/// + 输入即联想的实时结果(音乐=上次搜索结果按词过滤,电台=电台卡按名/分组过滤);
/// 点关键词 = 填入并按档提交(音乐落在线搜歌页 / 电台落在线电台页筛选),点结果 = 直接播放,回车才切结果页。
/// 导航在宿主(壳层有 RouteSearchAsync 与电台页路由),这里只发回调。
/// </summary>
public sealed partial class TitleSearchViewModel : ObservableObject
{
    public const string ScopeMusic = "music";
    public const string ScopeRadio = "radio";

    private const int RecentLimit = 4;
    private const int SuggestionLimit = 6;

    private readonly MusicSearchViewModel _search;
    private readonly MusicRadioViewModel _radio;
    private readonly Func<string, Task> _musicSubmitted;
    private readonly Action<string> _radioSubmitted;
    private readonly List<string> _radioRecent = []; // 电台档最近词(会话内;原型同款不落盘)

    /// <param name="musicSubmitted">音乐档提交(词):宿主落在线搜歌页并真搜。</param>
    /// <param name="radioSubmitted">电台档提交(词):宿主落在线电台页并把词填进站点筛选。</param>
    public TitleSearchViewModel(MusicSearchViewModel search, MusicRadioViewModel radio,
        Func<string, Task> musicSubmitted, Action<string> radioSubmitted)
    {
        _search = search;
        _radio = radio;
        _musicSubmitted = musicSubmitted;
        _radioSubmitted = radioSubmitted;
        _search.History.Items.CollectionChanged += (_, _) => RefreshRecent(); // 音乐档最近词跟着搜索历史走
        _search.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MusicSearchViewModel.SearchResults))
            {
                RefreshSuggestions(); // 新结果上屏,弹层里的联想跟着换血
            }
        };
        RefreshLocalized(); // 曲库源显示名首装(语言切换经 RefreshLocalized 重译)
    }

    public MusicSearchViewModel Search => _search;

    public MusicRadioViewModel Radio => _radio;

    /// <summary>曲库源下拉(GD 聚合十家;仅音乐档显示,默认 QQ 音乐;语言切换后重译)。</summary>
    public ObservableCollection<GdSourceDisplay> GdSourceDisplays { get; } = [];

    /// <summary>曲库源 Id → 显示名键(目录在 Domain 只存 Id,显示名是视图层的事)。</summary>
    private static readonly Dictionary<string, string> GdSourceTitleKeys = new(StringComparer.Ordinal)
    {
        [GdMusicSourceCatalog.Tencent.Id] = Lang.Search.GdTencent,
        [GdMusicSourceCatalog.Netease.Id] = Lang.Search.GdNetease,
        [GdMusicSourceCatalog.Kuwo.Id] = Lang.Search.GdKuwo,
        [GdMusicSourceCatalog.Tidal.Id] = Lang.Search.GdTidal,
        [GdMusicSourceCatalog.Qobuz.Id] = Lang.Search.GdQobuz,
        [GdMusicSourceCatalog.Joox.Id] = Lang.Search.GdJoox,
        [GdMusicSourceCatalog.Bilibili.Id] = Lang.Search.GdBilibili,
        [GdMusicSourceCatalog.Apple.Id] = Lang.Search.GdApple,
        [GdMusicSourceCatalog.Ytmusic.Id] = Lang.Search.GdYtmusic,
        [GdMusicSourceCatalog.Embeat.Id] = Lang.Search.GdEmbeat,
    };

    /// <summary>搜索档(原型双单选):radio=搜电台,music=搜音乐(默认)。</summary>
    [ObservableProperty]
    public partial string Scope { get; set; } = ScopeMusic;

    /// <summary>标题栏输入框文本(联想按它过滤;提交后填回所选词)。</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>联想层开合(点输入框开;点外部/Esc/提交/点行收)。</summary>
    [ObservableProperty]
    public partial bool PopupOpen { get; set; }

    /// <summary>当前档最近关键词(≤4;音乐=搜索历史前 4,电台=会话内最近词)。</summary>
    public ObservableCollection<TitleSearchKeywordRow> Recent { get; } = [];

    /// <summary>联想结果行:音乐档 = SearchResultRowViewModel,电台档 = MusicStationRowViewModel(视图各按模板渲染)。</summary>
    public ObservableCollection<object> Suggestions { get; } = [];

    /// <summary>词非空但一行不剩(弹层里的空态一句)。</summary>
    [ObservableProperty]
    public partial bool ShowNoSuggestion { get; private set; }

    /// <summary>联想区有行(「搜索结果」小标题随之显隐)。</summary>
    public bool HasSuggestions => Suggestions.Count > 0;

    /// <summary>是否电台档(单选键面与曲库源行显隐)。</summary>
    public bool IsRadioScope => Scope == ScopeRadio;

    /// <summary>输入框占位随档切换(搜索音乐 / 搜索电台)。</summary>
    public string Placeholder => Tr.R(IsRadioScope ? Lang.Search.TitlebarRadioPlaceholder : Lang.Search.TitlebarMusicPlaceholder);

    partial void OnScopeChanged(string value)
    {
        OnPropertyChanged(nameof(IsRadioScope));
        OnPropertyChanged(nameof(Placeholder));
        RefreshAll();
    }

    partial void OnTextChanged(string value)
    {
        _search.SearchBoxText = value; // 同步搜歌页:assist 显隐与结果页逐字过滤,与旧顶栏同一语义
        RefreshSuggestions();
    }

    /// <summary>点输入框 / 聚焦:弹层打开并按当下状态重算内容。</summary>
    public void OpenPopup()
    {
        PopupOpen = true;
        RefreshAll();
    }

    public void ClosePopup() => PopupOpen = false;

    /// <summary>回车提交(词取输入框;按档路由)。</summary>
    [RelayCommand]
    private Task Submit() => SubmitAsync(Text);

    /// <summary>提交:音乐档落在线搜歌页真搜,电台档落在线电台页筛选;词回填输入框,弹层收起。</summary>
    public async Task SubmitAsync(string? keyword)
    {
        var query = (keyword ?? Text).Trim();
        if (query.Length == 0)
        {
            if (!IsRadioScope)
            {
                Text = string.Empty;
                _search.SearchBoxText = string.Empty;
                await _search.RunSearchAsync(string.Empty); // 空词回车 = 清空搜索回开屏(与旧顶栏同语义)
            }

            return;
        }

        Text = query;
        ClosePopup();
        if (IsRadioScope)
        {
            _radioRecent.Remove(query);
            _radioRecent.Insert(0, query);
            if (_radioRecent.Count > RecentLimit)
            {
                _radioRecent.RemoveRange(RecentLimit, _radioRecent.Count - RecentLimit);
            }

            _radio.StationFilter = query;
            RefreshRecent(); // 电台档最近词不在搜索历史里:提交后立即重算
            _radioSubmitted(query);
            return;
        }

        await _musicSubmitted(query);
    }

    /// <summary>切搜索档(标题栏单选;弹层开着就按新档重算内容)。</summary>
    [RelayCommand]
    private void SetScope(string? scope)
    {
        if (!string.IsNullOrWhiteSpace(scope))
        {
            Scope = scope;
        }
    }

    /// <summary>点最近关键词:填入输入框并立即按档提交(原型:点击自动填入输入框自动搜索)。</summary>
    [RelayCommand]
    private Task UseKeyword(string? keyword) => SubmitAsync(keyword);

    /// <summary>点联想结果:音乐直接播放(行命令走总线到播放中心),电台直接开播;弹层收起。</summary>
    [RelayCommand]
    private void PlaySuggestion(object? row)
    {
        ClosePopup();
        switch (row)
        {
            case SearchResultRowViewModel music:
                music.PlayCommand.Execute(null);
                break;
            case MusicStationRowViewModel station:
                _radio.PlayStationById(station.Station.Id);
                break;
        }
    }

    /// <summary>语言切换后重译(占位词 + 曲库源显示名)。</summary>
    public void RefreshLocalized()
    {
        Replace(GdSourceDisplays, GdMusicSourceCatalog.Options
            .Select(o => new GdSourceDisplay(o.Id, Tr.R(GdSourceTitleKeys.GetValueOrDefault(o.Id, o.Id)))));
        OnPropertyChanged(nameof(Placeholder));
    }

    /// <summary>按当下档位与文本重算最近词与联想。</summary>
    private void RefreshAll()
    {
        OnPropertyChanged(nameof(Placeholder));
        OnPropertyChanged(nameof(IsRadioScope));
        RefreshRecent();
        RefreshSuggestions();
    }

    private void RefreshRecent()
    {
        var words = (IsRadioScope ? _radioRecent : _search.History.Items.ToList())
            .Take(RecentLimit)
            .ToList();
        Replace(Recent, words.Select(w => new TitleSearchKeywordRow(w)));
    }

    private void RefreshSuggestions()
    {
        Suggestions.Clear();
        if (!PopupOpen)
        {
            ShowNoSuggestion = false; // 关着不花功夫:打开时会整算一遍
            OnPropertyChanged(nameof(HasSuggestions));
            return;
        }

        var q = Text.Trim();
        if (q.Length == 0)
        {
            ShowNoSuggestion = false; // 空词:只有最近词区,没有结果区
            OnPropertyChanged(nameof(HasSuggestions));
            return;
        }

        if (IsRadioScope)
        {
            foreach (var station in _radio.Stations
                .Where(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || s.Group.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Take(SuggestionLimit))
            {
                Suggestions.Add(station);
            }
        }
        else
        {
            foreach (var row in _search.SearchResults
                .Where(r => r.Matches(q))
                .Take(SuggestionLimit))
            {
                Suggestions.Add(row);
            }
        }

        ShowNoSuggestion = Suggestions.Count == 0;
        OnPropertyChanged(nameof(HasSuggestions));
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
