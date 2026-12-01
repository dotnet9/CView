using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Core.Layout;
using CView.Core.Media;
using CView.Infrastructure.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>
/// 拼图网格布局(纯逻辑,离线可测):按样张数量加权分配 2×2 网格跨度——
/// 1 张满幅;2 张左右对分(各占整列);3 张一大二小(上整行+下两格);4 张均分 2×2。
/// 超出 4 张只取前 4;顺序即样张顺序(等距抽取已保证代表性)。
/// </summary>
public static class CollageLayout
{
    public static IReadOnlyList<(int Row, int Col, int RowSpan, int ColSpan)> ForCount(int count)
    {
        return count switch
        {
            0 => [],
            1 => [(0, 0, 2, 2)],
            2 => [(0, 0, 2, 1), (0, 1, 2, 1)],
            3 => [(0, 0, 1, 2), (1, 0, 1, 1), (1, 1, 1, 1)],
            _ => [(0, 0, 1, 1), (0, 1, 1, 1), (1, 0, 1, 1), (1, 1, 1, 1)],
        };
    }
}

/// <summary>拼图格子:位置跨度 + 样张引用(缩略图随样张异步就绪转发通知)。</summary>
public sealed partial class CollageCellViewModel : ObservableObject
{
    private TimelineSampleViewModel? _sample;

    public CollageCellViewModel(int row, int col, int rowSpan, int colSpan,
        TimelineSampleViewModel? sample, bool visible = true)
    {
        Row = row;
        Col = col;
        RowSpan = rowSpan;
        ColSpan = colSpan;
        Visible = visible;
        _sample = sample;
        if (sample is not null)
        {
            sample.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TimelineSampleViewModel.Thumbnail))
                {
                    OnPropertyChanged(nameof(Image));
                }
            };
        }
    }

    public int Row { get; private set; }
    public int Col { get; private set; }
    public int RowSpan { get; private set; }
    public int ColSpan { get; private set; }
    public bool Visible { get; private set; }

    public IImage? Image => _sample?.Thumbnail;

    /// <summary>重复利用槽位(卡片重建时更新位置与可见性,保持通知链)。</summary>
    public void Apply(int row, int col, int rowSpan, int colSpan,
        TimelineSampleViewModel? sample, bool visible)
    {
        Row = row;
        Col = col;
        RowSpan = rowSpan;
        ColSpan = colSpan;
        Visible = visible;
        _sample = sample;
        OnPropertyChanged(nameof(Image));
    }
}


/// <summary>时间轴卡片:年/月/日一层一张,标题 + 张数 + 至多 4 张等距样张(Tiny 档懒渲染)。</summary>
public sealed partial class TimelineCardViewModel : ObservableObject
{
    public TimelineCardViewModel(string level, string key, string title, int count,
        IReadOnlyList<AssetRecord> samples)
    {
        Level = level;
        Key = key;
        Title = title;
        Count = count;
        Samples = samples.Select(a => new TimelineSampleViewModel(a)).ToList();
        RebuildCollage();
    }

    /// <summary>四个拼图槽位(S3 在 2 张时隐藏等),XAML 显式四格绑定各自行列跨度。</summary>
    public CollageCellViewModel S0 { get; private set; } = new(0, 0, 1, 1, null, false);
    public CollageCellViewModel S1 { get; private set; } = new(0, 1, 1, 1, null, false);
    public CollageCellViewModel S2 { get; private set; } = new(1, 0, 1, 1, null, false);
    public CollageCellViewModel S3 { get; private set; } = new(1, 1, 1, 1, null, false);

    private void RebuildCollage()
    {
        var slots = new[] { S0, S1, S2, S3 };
        var spans = CollageLayout.ForCount(Samples.Count);
        for (var i = 0; i < slots.Length; i++)
        {
            var sample = i < Samples.Count ? Samples[i] : null;
            var visible = i < Samples.Count;
            var (row, col, rowSpan, colSpan) = visible ? spans[i] : (i / 2, i % 2, 1, 1);
            slots[i].Apply(row, col, rowSpan, colSpan, sample, visible);
        }
    }

    /// <summary>由宿主触发样张渲染(载入缩略图)。</summary>
    public void LoadThumbnails(ThumbnailService thumbnails)
    {
        foreach (var sample in Samples)
        {
            sample.LoadThumbnail(thumbnails);
        }
    }

    /// <summary>层级标签(year/month/day),点卡片下钻的依据。</summary>
    public string Level { get; }

    /// <summary>层级键:年份 "2024"/月份 "2024-05"/日期 "2024-05-12"。</summary>
    public string Key { get; }

    /// <summary>展示标题(年/月/日原文,语言无关)。</summary>
    public string Title { get; }

    public int Count { get; }

    /// <summary>张数文案(本地化)。</summary>
    public string CountLabel => Tr.F(Lang.Vm.TimelinePhotosFormat, Count);

    /// <summary>点卡片下钻的 Tag,窗口代码直接转交 VM。</summary>
    public string TapKey => $"{Level}:{Key}";

    public IReadOnlyList<TimelineSampleViewModel> Samples { get; }

    /// <summary>窗口关闭时释放样张位图。</summary>
    public void Unload()
    {
        foreach (var sample in Samples)
        {
            sample.Unload();
        }
    }
}

/// <summary>样张单格:与胶片条同款 Tiny 懒渲染管线,解码失败留白。</summary>
public sealed partial class TimelineSampleViewModel : ObservableObject
{
    private bool _thumbnailRequested;

    public TimelineSampleViewModel(AssetRecord asset)
    {
        Asset = asset;
    }

    public AssetRecord Asset { get; }

    [ObservableProperty]
    public partial IImage? Thumbnail { get; private set; }

    public void LoadThumbnail(ThumbnailService thumbnails)
    {
        if (_thumbnailRequested)
        {
            return;
        }

        _thumbnailRequested = true;
        _ = Task.Run(() =>
        {
            try
            {
                var path = thumbnails.GetOrRender(Asset, ThumbnailTier.Tiny);
                return (IImage?)new Bitmap(path);
            }
            catch (Exception)
            {
                return null;
            }
        }).ContinueWith(t =>
        {
            if (t.Result is not null)
            {
                Dispatcher.UIThread.Post(() => Thumbnail = t.Result);
            }
        });
    }

    public void Unload()
    {
        (Thumbnail as Bitmap)?.Dispose();
        Thumbnail = null;
    }
}
