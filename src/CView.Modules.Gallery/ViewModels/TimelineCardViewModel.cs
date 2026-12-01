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
