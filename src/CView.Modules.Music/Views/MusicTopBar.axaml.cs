using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using CView.Modules.Music.ViewModels.Pages;

namespace CView.Modules.Music.Views;

    /// <summary>
    /// 内容顶栏(原型 .topbar):面包屑、搜歌页 VM、版式档位都是宿主显式给的输入
    /// (<see cref="Crumb" /> / <see cref="Search" /> / <see cref="Compact" />),控件自身不认识任何外壳 VM,
    /// 音乐页面窗口与产品壳都能挂。
    /// </summary>
public partial class MusicTopBar : UserControl
{
    /// <summary>面包屑文字(当前视图名:音乐馆 / 播放中心 / 设置 …)。</summary>
    public static readonly StyledProperty<string?> CrumbProperty =
        AvaloniaProperty.Register<MusicTopBar, string?>(nameof(Crumb));

    /// <summary>搜索框绑定的搜歌页 VM(逐字过滤与回车搜索都在它上面)。</summary>
    public static readonly StyledProperty<MusicSearchViewModel?> SearchProperty =
        AvaloniaProperty.Register<MusicTopBar, MusicSearchViewModel?>(nameof(Search));

    /// <summary>窄档(原型 @media(max-width:700px)):上下留白 18 / 20、面包屑收起、搜索框撑满。</summary>
    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<MusicTopBar, bool>(nameof(Compact));

    /// <summary>搜索框宽(原型 min(420px, 48%),按主区宽算好了递进来);窄档不看它。</summary>
    public static readonly StyledProperty<double> SearchWidthProperty =
        AvaloniaProperty.Register<MusicTopBar, double>(nameof(SearchWidth), 420d);

    public MusicTopBar()
    {
        InitializeComponent();
    }

    public string? Crumb
    {
        get => GetValue(CrumbProperty);
        set => SetValue(CrumbProperty, value);
    }

    public MusicSearchViewModel? Search
    {
        get => GetValue(SearchProperty);
        set => SetValue(SearchProperty, value);
    }

    /// <summary>窄档版式开关。</summary>
    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    /// <summary>搜索框宽。</summary>
    public double SearchWidth
    {
        get => GetValue(SearchWidthProperty);
        set => SetValue(SearchWidthProperty, value);
    }

    /// <summary>搜索框回车:真搜一次(逐字过滤由搜歌页 VM 随文本变化自己做)。</summary>
    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Search is { } search)
        {
            e.Handled = true;
            _ = search.SubmitSearchCommand.ExecuteAsync(null);
        }
    }
}
