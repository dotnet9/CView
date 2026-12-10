using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CView.Core.Media;
using CView.Infrastructure.Imaging;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>体检结论卡:一类问题(模糊/超大视频/相似/重复/损坏),含样张条与相对占比条(对齐原型 .feature/.issue)。</summary>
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

    /// <summary>占比条宽度(0-100,组内张数 / 最大组张数;宿主体检后统一回填)。</summary>
    [ObservableProperty]
    public partial double BarPercent { get; private set; }

    /// <summary>卡片样张条(前 3 张,Tiny 懒渲染,对齐原型 issue 缩略图)。</summary>
    public ObservableCollection<TimelineSampleViewModel> Thumbs { get; } = new();

    /// <summary>挂样张(体检后由宿主调用;宿主再统一 LoadThumbs 渲染)。</summary>
    public void SetThumbs(IReadOnlyList<AssetRecord> samples)
    {
        Thumbs.Clear();
        foreach (var sample in samples.Take(3))
        {
            Thumbs.Add(new TimelineSampleViewModel(sample));
        }
    }

    public void LoadThumbs(ThumbnailService thumbnails)
    {
        foreach (var sample in Thumbs)
        {
            sample.LoadThumbnail(thumbnails);
        }
    }

    public void UnloadThumbs()
    {
        foreach (var sample in Thumbs)
        {
            sample.Unload();
        }

        Thumbs.Clear();
    }

    /// <summary>占比条回填(宿主按全部组最大张数归一)。</summary>
    public void SetBar(int liveCount, int maxCount) =>
        BarPercent = maxCount <= 0 ? 0 : Math.Clamp(liveCount * 100.0 / maxCount, 4, 100);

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
