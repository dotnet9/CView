using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Core.Layout;
using CView.Core.Media;
using CView.Infrastructure.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>
/// 胶片条单项:Index 即查看器查询位次;Tiny 档缩略图建项即渲染一次(图库卡片同款模式),
/// 解码失败留白不炸胶片条。
/// </summary>
public sealed partial class FilmstripItemViewModel : ObservableObject
{
    private bool _thumbnailRequested;

    public FilmstripItemViewModel(int index, AssetRecord asset)
    {
        Index = index;
        Asset = asset;
    }

    /// <summary>查询位次,点击跳转直接换 Index。</summary>
    public int Index { get; }

    public AssetRecord Asset { get; }

    [ObservableProperty]
    public partial IImage? Thumbnail { get; private set; }

    /// <summary>当前查看项高亮;由 ViewerViewModel 换页时同步(跨类写,公开 set)。</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>后台渲染 Tiny 档缩略图,只请求一次;完成后回 UI 线程赋值。</summary>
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
                // 解码失败的资产留白;不挡胶片条其余项。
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

    /// <summary>窗口关闭时释放位图。</summary>
    public void Unload()
    {
        (Thumbnail as Bitmap)?.Dispose();
        Thumbnail = null;
    }
}
