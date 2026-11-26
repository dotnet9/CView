using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Core.Layout;
using CView.Core.Media;
using CView.Infrastructure.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CView.App.ViewModels;

/// <summary>网格形态:方形 / 完整宽高比 / 瀑布流 / 列表行。</summary>
public enum GridMode
{
    Square,
    Aspect,
    Waterfall,
    List,
}

/// <summary>网格单元格状态:懒加载缩略图,切库时统一释放位图。</summary>
public partial class PhotoCellViewModel : ObservableObject
{
    private bool _thumbnailRequested;

    public PhotoCellViewModel(AssetRecord asset)
    {
        Asset = asset;
        IsFavorite = asset.Favorite;
    }

    public AssetRecord Asset { get; }

    /// <summary>网格形态:由主状态树随模式切换批量下发。</summary>
    public GridMode Mode { get; private set; } = GridMode.Square;

    /// <summary>双击打开查看器;由主状态树订阅转译为查看会话。</summary>
    public event EventHandler? OpenRequested;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>收藏星标(右键收藏/取消后由主状态树刷新)。</summary>
    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    /// <summary>按库里的收藏态初始化星标(构造后再置一次即可)。</summary>
    public void SetFavorite(bool favorite) => IsFavorite = favorite;

    /// <summary>模式驱动的单元格尺寸;列表态加宽、比例态按像素比算高。</summary>
    [ObservableProperty]
    public partial double CellWidth { get; set; } = 150;

    [ObservableProperty]
    public partial double CellHeight { get; set; } = 150;

    public void ApplyMode(GridMode mode)
    {
        Mode = mode;
        switch (mode)
        {
            case GridMode.Aspect:
                CellWidth = 300;
                CellHeight = HeightByRatio(300, clamp: (120, 400));
                break;
            case GridMode.Waterfall:
                CellWidth = 280;
                CellHeight = HeightByRatio(280, clamp: (140, 460), fallback: 210);
                break;
            case GridMode.List:
                CellWidth = 560;
                CellHeight = 88;
                break;
            default:
                CellWidth = 150;
                CellHeight = 150;
                break;
        }
    }

    private int HeightByRatio(double width, (int Min, int Max) clamp, int fallback = 180)
    {
        if (Asset.PixelWidth <= 0 || Asset.PixelHeight <= 0)
        {
            return fallback;
        }

        var height = (int)(width * Asset.PixelHeight / Asset.PixelWidth);
        return Math.Clamp(height, clamp.Min, clamp.Max);
    }

    public void NotifyOpen() => OpenRequested?.Invoke(this, EventArgs.Empty);

    [ObservableProperty]
    public partial IImage? Thumbnail { get; private set; }

    /// <summary>后台渲染缩略图,完成后回 UI 线程赋值;只请求一次。</summary>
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
                var path = thumbnails.GetOrRender(Asset, ThumbnailTier.Small);
                return new Bitmap(path);
            }
            catch (Exception)
            {
                // 解码失败的资产留白;回收站对账与体检负责提示,不炸网格。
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

    /// <summary>切库/换窗口时释放位图。</summary>
    public void Unload()
    {
        (Thumbnail as Bitmap)?.Dispose();
        Thumbnail = null;
    }
}
