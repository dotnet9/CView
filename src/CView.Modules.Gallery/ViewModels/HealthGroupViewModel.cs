using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>体检结论芯片:一类问题(模糊/超大视频/相似/重复/损坏)与张数,点击浏览。</summary>
public partial class HealthGroupViewModel : ObservableObject
{
    private readonly Action<HealthGroupViewModel> _select;

    public HealthGroupViewModel(string kind, string title, IReadOnlyList<string> assetIds,
        Action<HealthGroupViewModel> select, string? keepId = null)
    {
        Kind = kind;
        Title = title;
        AssetIds = assetIds;
        KeepId = keepId;
        _select = select;
    }

    public string Kind { get; }

    public string Title { get; }

    /// <summary>该组资产 ID(体检时快照;浏览时按库存存活过滤;查重组首位即建议保留张)。</summary>
    public IReadOnlyList<string> AssetIds { get; }

    /// <summary>建议保留张(仅查重组有;保留推荐按钮的依据)。</summary>
    public string? KeepId { get; }

    /// <summary>组内当前还在库里的张数(删除后刷新)。</summary>
    [ObservableProperty]
    public partial int LiveCount { get; private set; }

    /// <summary>芯片文案 = 标题 + 存活数;标题里已有体检时计数,删除后以 LiveCount 为准。</summary>
    public string Display => LiveCount > 0 && LiveCount != AssetIds.Count ? Tr.F(Lang.Vm.HealthLiveFormat, Title, LiveCount) : Title;

    [RelayCommand]
    private void Select() => _select(this);

    /// <summary>按库存过滤后刷新张数与文案。</summary>
    public void UpdateLive(int liveCount)
    {
        LiveCount = liveCount;
        OnPropertyChanged(nameof(Display));
    }
}
