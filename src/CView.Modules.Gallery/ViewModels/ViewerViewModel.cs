using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Core.Media;
using CView.Infrastructure.Library;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>
/// 查看器状态:按可见序号定位当前资产,翻页按查询现取,大图解码在后台;
/// 缩放与平移是纯视图状态,进出窗口即复位。
/// </summary>
public partial class ViewerViewModel : ObservableObject
{
    private readonly ILibrarySession _session;
    private Bitmap? _currentBitmap;

    public ViewerViewModel(ILibrarySession session, int startIndex)
    {
        _session = session;
        Index = Math.Max(0, startIndex);
        Total = _session.Store.CountVisibleAssets();
        _ = LoadCurrentAsync();
        _ = BuildFilmstripAsync();
    }

    public int Total { get; }

    [ObservableProperty]
    public partial int Index { get; private set; }

    [ObservableProperty]
    public partial AssetRecord? Current { get; private set; }

    [ObservableProperty]
    public partial IImage? Image { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public double Zoom { get; private set; } = 1.0;

    public event EventHandler? RequestClose;

    /// <summary>请求 AI 分析当前照片(携带预填提示词);由宿主接管:关窗 → AI 面板就位。</summary>
    public event EventHandler<string>? AiAnalysisRequested;

    /// <summary>查看器「AI 分析」按钮(对齐原型 .detail-ai):预填提问并请求切到 AI 面板。</summary>
    [RelayCommand]
    private void AiAnalyze()
    {
        if (Current is { } asset)
        {
            AiAnalysisRequested?.Invoke(this, Tr.F(Lang.Main.AiAnalyzePromptFormat, asset.FileName));
        }
    }

    public string PositionLabel => Total == 0 ? string.Empty : $"{Index + 1} / {Total}";

    // —— 胶片条:底部缩略图快速跳转(M39b),建项即渲染 Tiny 档,点击换 Index ——

    /// <summary>全部可见资产的胶片条项;窗口打开后后台构建一次,与翻页同序。</summary>
    public IReadOnlyList<FilmstripItemViewModel> Filmstrip { get; private set; } = [];

    /// <summary>胶片条可用(有资产才显示)。</summary>
    public bool HasFilmstrip => Filmstrip.Count > 0;

    private async Task BuildFilmstripAsync()
    {
        var records = await Task.Run(() => _session.Store.QueryPage(0, Total));
        if (records.Count == 0)
        {
            return;
        }

        Filmstrip = records.Select((asset, index) => new FilmstripItemViewModel(index, asset)).ToList();
        foreach (var item in Filmstrip)
        {
            item.LoadThumbnail(_session.Thumbnails);
        }

        Filmstrip[Math.Min(Index, Filmstrip.Count - 1)].IsCurrent = true;
        OnPropertyChanged(nameof(Filmstrip));
        OnPropertyChanged(nameof(HasFilmstrip));
    }

    /// <summary>胶片条/自动定位跳页:换 Index 重载当前图。</summary>
    public async Task JumpToAsync(int index)
    {
        if (index < 0 || index >= Total || index == Index)
        {
            return;
        }

        Index = index;
        await LoadCurrentAsync();
    }

    /// <summary>翻页后同步胶片条高亮(只对状态变化的项发通知)。</summary>
    private void SyncFilmstripCurrent()
    {
        if (Filmstrip.Count == 0)
        {
            return;
        }

        var clamped = Math.Min(Index, Filmstrip.Count - 1);
        foreach (var item in Filmstrip)
        {
            var shouldBeCurrent = item.Index == clamped;
            if (item.IsCurrent != shouldBeCurrent)
            {
                item.IsCurrent = shouldBeCurrent;
            }
        }
    }

    // —— 信息面板:开关 + 当前资产元数据行 + 评分/旗标/收藏就地编辑(M39a) ——

    /// <summary>右侧信息面板开合;纯视图状态,翻页不重置。</summary>
    [ObservableProperty]
    public partial bool IsInfoOpen { get; private set; }

    [RelayCommand]
    private void ToggleInfo() => IsInfoOpen = !IsInfoOpen;

    public string InfoCaptured => Current is null
        ? string.Empty
        : DateTimeOffset.FromUnixTimeSeconds(Current.CapturedAt).ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string InfoDimensions => Current is { PixelWidth: > 0 } current
        ? $"{current.PixelWidth} × {current.PixelHeight} · {current.PixelWidth * (double)current.PixelHeight / 1_000_000:0.0} MP"
        : string.Empty;

    public string InfoFileSize => Current is null ? string.Empty : FormatFileSize(Current.FileSize);

    public string InfoCamera => Current?.Camera ?? string.Empty;

    public string InfoLens => Current?.Lens ?? string.Empty;

    /// <summary>GPS 坐标(十进制度 + 半球);无坐标给空串(行隐藏)。</summary>
    public string InfoLocation => Current is { GeoLat: { } lat, GeoLon: { } lon }
        ? $"{Math.Abs(lat):0.####}°{(lat >= 0 ? "N" : "S")} · {Math.Abs(lon):0.####}°{(lon >= 0 ? "E" : "W")}"
        : string.Empty;

    /// <summary>光圈/快门/ISO/焦距合成一行曝光三要素;全未知给空串(行隐藏)。</summary>
    public string InfoExposure
    {
        get
        {
            if (Current is null)
            {
                return string.Empty;
            }

            var parts = new List<string>(4);
            if (Current.Aperture is { } aperture)
            {
                parts.Add($"f/{aperture:0.#}");
            }

            if (Current.ExposureSeconds is { } seconds)
            {
                parts.Add(FormatShutter(seconds));
            }

            if (Current.Iso > 0)
            {
                parts.Add($"ISO {Current.Iso}");
            }

            if (Current.FocalLengthMm is { } focal)
            {
                parts.Add($"{focal:0.#} mm");
            }

            return string.Join(" · ", parts);
        }
    }

    public string InfoKeywords => _infoKeywords;

    /// <summary>评分标签:★n / 空(0 星不显示数字)。</summary>
    public string InfoRating => Current is { Rating: > 0 } rated ? new string('★', rated.Rating) : string.Empty;

    /// <summary>旗标/收藏字形(语言中立);就地编辑后随 RefreshInfo 刷新。</summary>
    public string FlagGlyph => Current is { Flag: 1 } ? "⚑" : "⚐";

    public string FavoriteGlyph => Current is { Favorite: true } ? "♥" : "♡";

    private string _infoKeywords = string.Empty;

    /// <summary>评分就地写库;M27 同款批量接口单资产调用。参数走字符串(XAML CommandParameter 免转换坑)。</summary>
    [RelayCommand]
    private void SetRating(string? value)
    {
        if (Current is not { } current || !int.TryParse(value, out var rating) || rating is < 0 or > 5)
        {
            return;
        }

        _session.Store.SetRatings([current.Id], rating);
        Current = current with { Rating = rating };
        OnPropertyChanged(nameof(InfoRating));
    }

    /// <summary>旗标(0=无 1=标红)就地写库。</summary>
    [RelayCommand]
    private void ToggleFlag()
    {
        if (Current is not { } current)
        {
            return;
        }

        var flag = current.Flag == 0 ? 1 : 0;
        _session.Store.SetFlags([current.Id], flag);
        Current = current with { Flag = flag };
        OnPropertyChanged(nameof(FlagGlyph));
    }

    /// <summary>收藏就地写库。</summary>
    [RelayCommand]
    private void ToggleFavorite()
    {
        if (Current is not { } current)
        {
            return;
        }

        var favorite = !current.Favorite;
        _session.Store.SetFavorite(current.Id, favorite);
        Current = current with { Favorite = favorite };
        OnPropertyChanged(nameof(FavoriteGlyph));
    }

    private static string FormatFileSize(long bytes) => bytes switch
    {
        >= 1 << 30 => $"{bytes / (double)(1 << 30):0.0} GB",
        >= 1 << 20 => $"{bytes / (double)(1 << 20):0.0} MB",
        >= 1 << 10 => $"{bytes / (double)(1 << 10):0.0} KB",
        _ => $"{bytes} B",
    };

    /// <summary>快门格式:≥1s 直接秒;不足 1s 归整成 1/n s。</summary>
    private static string FormatShutter(double seconds) => seconds >= 1
        ? $"{seconds:0.#} s"
        : $"1/{Math.Round(1 / seconds)} s";

    /// <summary>信息面板各行绑定刷新(Current 换页或就地编辑后调)。</summary>
    private void RefreshInfo()
    {
        OnPropertyChanged(nameof(InfoCaptured));
        OnPropertyChanged(nameof(InfoDimensions));
        OnPropertyChanged(nameof(InfoFileSize));
        OnPropertyChanged(nameof(InfoCamera));
        OnPropertyChanged(nameof(InfoLens));
        OnPropertyChanged(nameof(InfoLocation));
        OnPropertyChanged(nameof(InfoExposure));
        OnPropertyChanged(nameof(InfoKeywords));
        OnPropertyChanged(nameof(InfoRating));
        OnPropertyChanged(nameof(FlagGlyph));
        OnPropertyChanged(nameof(FavoriteGlyph));
    }

    /// <summary>当前图完整路径(编辑器入口用);视频或空给 null。</summary>
    public string? CurrentFilePath =>
        Current is { Kind: AssetKind.Image } image
            ? Path.Combine(_session.PhotoRoot, image.Id)
            : null;

    [RelayCommand]
    private async Task NextAsync()
    {
        if (Index < Total - 1)
        {
            Index++;
            await LoadCurrentAsync();
        }
    }

    [RelayCommand]
    private async Task PreviousAsync()
    {
        if (Index > 0)
        {
            Index--;
            await LoadCurrentAsync();
        }
    }

    [RelayCommand]
    private void Close() => RequestClose?.Invoke(this, EventArgs.Empty);

    // —— 幻灯片:自动翻页,节拍由窗口定时器驱动,到最后一张回第一张循环 ——

    /// <summary>幻灯间隔秒;0 = 停。循环 5 → 10 → 3 → 停。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SlideshowLabel))]
    public partial int SlideshowSeconds { get; private set; }

    public string SlideshowLabel => SlideshowSeconds == 0 ? Tr.R(Lang.Vm.SlideshowStart) : Tr.F(Lang.Vm.SlideshowStopFormat, SlideshowSeconds);

    /// <summary>幻灯开停;窗口监听该属性变化起停定时器。</summary>
    [RelayCommand]
    private void ToggleSlideshow() =>
        SlideshowSeconds = SlideshowSeconds switch { 0 => 5, 5 => 10, 10 => 3, _ => 0 };

    /// <summary>幻灯节拍:最后一张回第一张,其余进下一张。</summary>
    public void SlideshowTick()
    {
        if (Total == 0)
        {
            return;
        }

        if (Index >= Total - 1)
        {
            Index = 0;
            _ = LoadCurrentAsync();
            return;
        }

        _ = NextCommand.ExecuteAsync(null);
    }

    /// <summary>缩放:wheel 步进,1x~8x。</summary>
    public void ApplyZoomStep(int direction) =>
        Zoom = Math.Clamp(Zoom + direction * 0.25, 1.0, 8.0);

    public void ResetView()
    {
        Zoom = 1.0;
        OnPropertyChanged(nameof(Zoom));
    }

    private async Task LoadCurrentAsync()
    {
        IsLoading = true;
        try
        {
            var page = await Task.Run(() =>
            {
                var records = _session.Store.QueryPage(Index, 1);
                if (records.Count == 0)
                {
                    return (Records: records, Keywords: Array.Empty<string>());
                }

                return (Records: records, Keywords: _session.Store.GetKeywords(records[0].Id).ToArray());
            });
            Current = page.Records.Count > 0 ? page.Records[0] : null;
            _infoKeywords = string.Join(" ", page.Keywords);
            OnPropertyChanged(nameof(PositionLabel));
            RefreshInfo();
            SyncFilmstripCurrent();

            _currentBitmap?.Dispose();
            _currentBitmap = null;
            Image = null;

            if (Current is not null)
            {
                var path = Path.Combine(_session.PhotoRoot, Current.Id);
                var bitmap = await Task.Run(() => File.Exists(path) ? TryDecode(path) : null);
                _currentBitmap = bitmap;
                Image = bitmap;
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static Bitmap? TryDecode(string path)
    {
        try
        {
            return new Bitmap(path);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _currentBitmap?.Dispose();
        _currentBitmap = null;
        foreach (var item in Filmstrip)
        {
            item.Unload();
        }
    }
}
