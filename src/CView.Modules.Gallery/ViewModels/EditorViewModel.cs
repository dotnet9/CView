using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Core.Imaging;
using CView.Infrastructure.Imaging;
using SkiaSharp;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Gallery.ViewModels;

/// <summary>
/// 照片编辑器:基调四参数(亮度/对比度/饱和度/色温)+ 曲线档位,
/// 预览用缩小图即时重渲,另存副本走全分辨率 PNG(不写回原图)。
/// </summary>
public partial class EditorViewModel : ObservableObject
{
    private static readonly string[] CurvePresets = [Tr.R(Lang.Vm.CurvePresetNone), Tr.R(Lang.Vm.CurvePresetBrighten), Tr.R(Lang.Vm.CurvePresetDarken)];

    private readonly SKBitmap _full;
    private readonly SKBitmap _previewSource;
    private readonly string _filePath;
    private DispatcherTimer? _debounce;
    private int _curveIndex;

    public EditorViewModel(string filePath)
    {
        _filePath = filePath;
        using var decoded = SKBitmap.Decode(File.ReadAllBytes(filePath))
            ?? throw new InvalidDataException(Tr.R(Lang.Vm.EditorDecodeFailed));
        _full = decoded.Copy();
        _previewSource = MakePreview(_full, 1100);
        Title = Path.GetFileName(filePath);
        RenderPreview();
    }

    public string SourceFilePath => _filePath;

    [ObservableProperty]
    public partial string Title { get; private set; }

    [ObservableProperty]
    public partial IImage? Preview { get; private set; }

    [ObservableProperty]
    public partial float Brightness { get; set; }

    [ObservableProperty]
    public partial float Contrast { get; set; }

    [ObservableProperty]
    public partial float Saturation { get; set; }

    [ObservableProperty]
    public partial float Temperature { get; set; }

    /// <summary>曲线档位标签;点按循环 无 → 提亮 → 压暗。</summary>
    [ObservableProperty]
    public partial string CurveLabel { get; private set; } = Tr.R(Lang.Vm.CurveNone);

    /// <summary>几何变换标签(旋转步数 + 镜像)。</summary>
    [ObservableProperty]
    public partial string TransformLabel { get; private set; } = Tr.R(Lang.Vm.GeometryOriginal);

    /// <summary>LUT 标签(导入 .cube 后显示文件名)。</summary>
    [ObservableProperty]
    public partial string CubeLabel { get; private set; } = Tr.R(Lang.Vm.LutNone);

    /// <summary>HSL 标签(任一通道非零显示概要)。</summary>
    [ObservableProperty]
    public partial string HslLabel { get; private set; } = Tr.R(Lang.Vm.HslNone);

    /// <summary>裁剪标签(未设/百分比)。</summary>
    [ObservableProperty]
    public partial string CropLabel { get; private set; } = Tr.R(Lang.Vm.CropUnset);

    // —— 裁剪矩形(归一化 0..1,相对渲染预览所见坐标系;另存时按全分辨率折算) ——
    [ObservableProperty]
    public partial float CropX { get; set; }

    [ObservableProperty]
    public partial float CropY { get; set; }

    [ObservableProperty]
    public partial float CropW { get; set; }

    [ObservableProperty]
    public partial float CropH { get; set; }

    /// <summary>是否已设裁剪(宽高都超过 1% 才算,拖拽误触不算)。</summary>
    public bool HasCrop => CropW > 0.01f && CropH > 0.01f;

    /// <summary>当前编辑的 HSL 通道(0..7 = 红/橙/黄/绿/青/蓝/紫/品红)。</summary>
    [ObservableProperty]
    public partial int HslChannelIndex { get; set; }

    /// <summary>当前通道色相偏移(-1..1 = ∓30°)。</summary>
    [ObservableProperty]
    public partial float HslHue { get; set; }

    /// <summary>当前通道饱和度偏移(-1..1)。</summary>
    [ObservableProperty]
    public partial float HslSat { get; set; }

    /// <summary>当前通道明度偏移(-1..1)。</summary>
    [ObservableProperty]
    public partial float HslLum { get; set; }

    /// <summary>操作反馈行。</summary>
    [ObservableProperty]
    public partial string StatusHint { get; set; } = string.Empty;

    public event EventHandler? RequestClose;

    private int _rotationQuarter;
    private bool _flipH;
    private bool _flipV;
    private CView.Core.Imaging.CubeLut? _cube;
    private readonly CView.Core.Imaging.HslChannelShift[] _hsl =
        new CView.Core.Imaging.HslChannelShift[8];

    /// <summary>八通道名(与 HslMixer.Centers 同序)。</summary>
    public static readonly string[] HslChannelNames = [Tr.R(Lang.Vm.HslRed), Tr.R(Lang.Vm.HslOrange), Tr.R(Lang.Vm.HslYellow), Tr.R(Lang.Vm.HslGreen), Tr.R(Lang.Vm.HslCyan), Tr.R(Lang.Vm.HslBlue), Tr.R(Lang.Vm.HslPurple), Tr.R(Lang.Vm.HslMagenta)];

    partial void OnBrightnessChanged(float value) => QueuePreview();
    partial void OnContrastChanged(float value) => QueuePreview();
    partial void OnSaturationChanged(float value) => QueuePreview();
    partial void OnTemperatureChanged(float value) => QueuePreview();

    partial void OnHslHueChanged(float value) => SaveHslChannel();

    /// <summary>框选落定:由视图把归一化矩形写进来(拖拽过程只画框,松手才提交)。</summary>
    public void SetCrop(float x, float y, float w, float h)
    {
        if (w < 0.02f || h < 0.02f)
        {
            ClearCrop();
            return;
        }

        CropX = Math.Clamp(x, 0f, 1f);
        CropY = Math.Clamp(y, 0f, 1f);
        CropW = Math.Clamp(w, 0f, 1f);
        CropH = Math.Clamp(h, 0f, 1f);
        StatusHint = Tr.R(Lang.Vm.CropSelected);
    }

    /// <summary>清除裁剪。</summary>
    [RelayCommand]
    private void ClearCrop()
    {
        CropX = CropY = CropW = CropH = 0;
        StatusHint = Tr.R(Lang.Vm.CropCleared);
    }

    private void RefreshCropLabel()
    {
        CropLabel = HasCrop
            ? Tr.F(Lang.Vm.CropPercentFormat, CropW * 100, CropH * 100)
            : Tr.R(Lang.Vm.CropUnset);
    }
    partial void OnHslSatChanged(float value) => SaveHslChannel();
    partial void OnHslLumChanged(float value) => SaveHslChannel();

    /// <summary>切通道:滑杆换载目标通道现值(换载写回同值,幂等)。</summary>
    partial void OnHslChannelIndexChanged(int value)
    {
        var shift = _hsl[Math.Clamp(value, 0, 7)];
        HslHue = shift.Hue;
        HslSat = shift.Saturation;
        HslLum = shift.Lightness;
    }

    private void SaveHslChannel()
    {
        if (HslChannelIndex is < 0 or > 7)
        {
            return;
        }

        _hsl[HslChannelIndex] = new CView.Core.Imaging.HslChannelShift(HslHue, HslSat, HslLum);
        RefreshHslLabel();
        QueuePreview();
    }

    private void RefreshHslLabel()
    {
        var touched = HslChannelNames
            .Select((name, i) => (name, shift: _hsl[i]))
            .Where(p => !p.shift.IsIdentity)
            .Select(p => p.name)
            .ToList();
        HslLabel = touched.Count == 0 ? Tr.R(Lang.Vm.HslNone) : Tr.F(Lang.Vm.HslJoinedFormat, string.Join("/", touched));
    }

    /// <summary>选 HSL 通道(通道芯片)。</summary>
    [RelayCommand]
    private void SelectHslChannel(string? name)
    {
        var index = Array.FindIndex(HslChannelNames, n => n == name);
        if (index >= 0)
        {
            HslChannelIndex = index;
        }
    }

    /// <summary>组装当前 HSL 混合器;全零返回 null(管线跳过像素遍历)。</summary>
    private CView.Core.Imaging.HslMixer? BuildHsl() =>
        _hsl.Any(shift => !shift.IsIdentity)
            ? new CView.Core.Imaging.HslMixer(
                _hsl[0], _hsl[1], _hsl[2], _hsl[3], _hsl[4], _hsl[5], _hsl[6], _hsl[7])
            : null;

    [RelayCommand]
    private void CycleCurve()
    {
        _curveIndex = (_curveIndex + 1) % CurvePresets.Length;
        CurveLabel = Tr.F(Lang.Vm.CurveFormat, CurvePresets[_curveIndex]);
        QueuePreview();
    }

    /// <summary>顺时针转 90°(0→90→180→270 循环)。</summary>
    [RelayCommand]
    private void Rotate()
    {
        _rotationQuarter = (_rotationQuarter + 1) % 4;
        RefreshTransformLabel();
        RenderPreview();
    }

    [RelayCommand]
    private void FlipHorizontal()
    {
        _flipH = !_flipH;
        RefreshTransformLabel();
        RenderPreview();
    }

    /// <summary>导入 .cube 3D LUT(解析失败给状态行,不动现有参数)。</summary>
    public void SetCubeLut(string path)
    {
        try
        {
            _cube = CView.Core.Imaging.CubeLut.Parse(File.ReadAllText(path));
            CubeLabel = Tr.F(Lang.Vm.LutFileFormat, Path.GetFileNameWithoutExtension(path), _cube.Size);
            QueuePreview();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            StatusHint = Tr.F(Lang.Vm.LutImportFailedFormat, ex.Message);
        }
    }

    private void RefreshTransformLabel()
    {
        var rotation = _rotationQuarter == 0 ? string.Empty : Tr.F(Lang.Vm.RotationFormat, _rotationQuarter * 90);
        var flip = _flipH ? Tr.R(Lang.Vm.MirrorSuffix) : string.Empty;
        TransformLabel = Tr.R(Lang.Vm.GeometryPrefix) + (rotation.Length == 0 && flip.Length == 0
            ? Tr.R(Lang.Vm.GeometryPlain)
            : $"{rotation}{flip}".TrimStart(' ', '·'));
    }

    [RelayCommand]
    private void Reset()
    {
        Brightness = Contrast = Saturation = Temperature = 0;
        _curveIndex = 0;
        CurveLabel = Tr.R(Lang.Vm.CurveNone);
        _rotationQuarter = 0;
        _flipH = _flipV = false;
        _cube = null;
        CubeLabel = Tr.R(Lang.Vm.LutNone);
        Array.Clear(_hsl);
        HslHue = HslSat = HslLum = 0;
        RefreshHslLabel();
        CropX = CropY = CropW = CropH = 0;
        RefreshCropLabel();
        RefreshTransformLabel();
        RenderPreview();
        StatusHint = Tr.R(Lang.Vm.ResetDone);
    }

    /// <summary>另存副本:全分辨率 PNG 写回同目录「原名-edited.png」,监听器会自动收进库。</summary>
    [RelayCommand]
    private async Task SaveCopyAsync()
    {
        StatusHint = Tr.R(Lang.Vm.RenderingFull);
        var source = _filePath;
        var (adjustments, curve, transform, cube, hsl, crop) = CurrentEdit();
        try
        {
            var target = await Task.Run(() =>
            {
                var bytes = PhotoEditor.ApplyToPng(File.ReadAllBytes(source), adjustments, curve, transform, cube, hsl, crop);
                var directory = Path.GetDirectoryName(source)!;
                var stem = Path.GetFileNameWithoutExtension(source);
                var target = Path.Combine(directory, $"{stem}-edited.png");
                File.WriteAllBytes(target, bytes);
                return target;
            });
            StatusHint = Tr.F(Lang.Vm.SavedCopyFormat, Path.GetFileName(target));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StatusHint = Tr.F(Lang.Vm.SaveFailedFormat, ex.Message);
        }
    }

    [RelayCommand]
    private void Close() => RequestClose?.Invoke(this, EventArgs.Empty);

    /// <summary>窗口关闭:释放全图与预览位图。</summary>
    public void DisposePreview()
    {
        _full.Dispose();
        _previewSource.Dispose();
    }

    private (Adjustments, CurvePoints?, CView.Infrastructure.Imaging.TransformOp,
        CView.Core.Imaging.CubeLut?, CView.Core.Imaging.HslMixer?,
        CView.Infrastructure.Imaging.CropRect) CurrentEdit() =>
        (new Adjustments(Brightness, Contrast, Saturation, Temperature),
         _curveIndex == 0 ? null : CurvePoints.Lift(_curveIndex == 1 ? 0.6f : -0.6f),
         new CView.Infrastructure.Imaging.TransformOp(_rotationQuarter, _flipH, _flipV),
         _cube,
         BuildHsl(),
         new CView.Infrastructure.Imaging.CropRect(CropX, CropY, CropW, CropH));

    /// <summary>滑杆连发事件:150ms 去抖再渲染。</summary>
    private void QueuePreview()
    {
        _debounce?.Stop();
        _debounce = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background,
            (_, _) =>
            {
                _debounce?.Stop();
                RenderPreview();
            });
        _debounce.Start();
    }

    private void RenderPreview()
    {
        var (adjustments, curve, transform, cube, hsl, _) = CurrentEdit();
        using var rendered = PhotoEditor.Apply(_previewSource, adjustments, curve, transform, cube, hsl);
        using var data = rendered.Encode(SKEncodedImageFormat.Png, 90);
        Preview = new Bitmap(new MemoryStream(data.ToArray()));
    }

    private static SKBitmap MakePreview(SKBitmap source, int maxEdge)
    {
        var scale = Math.Min(1f, (float)maxEdge / Math.Max(source.Width, source.Height));
        if (scale >= 1f)
        {
            return source.Copy();
        }

        var width = Math.Max(1, (int)(source.Width * scale));
        var height = Math.Max(1, (int)(source.Height * scale));
        var small = new SKBitmap(width, height);
        using var canvas = new SKCanvas(small);
        canvas.DrawBitmap(source, new SKRect(0, 0, width, height));
        return small;
    }
}
