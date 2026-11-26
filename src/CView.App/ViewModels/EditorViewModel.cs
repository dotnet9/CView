using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Core.Imaging;
using CView.Infrastructure.Imaging;
using SkiaSharp;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>
/// 照片编辑器:基调四参数(亮度/对比度/饱和度/色温)+ 曲线档位,
/// 预览用缩小图即时重渲,另存副本走全分辨率 PNG(不写回原图)。
/// </summary>
public partial class EditorViewModel : ObservableObject
{
    private static readonly string[] CurvePresets = ["无", "提亮", "压暗"];

    private readonly SKBitmap _full;
    private readonly SKBitmap _previewSource;
    private readonly string _filePath;
    private DispatcherTimer? _debounce;
    private int _curveIndex;

    public EditorViewModel(string filePath)
    {
        _filePath = filePath;
        using var decoded = SKBitmap.Decode(File.ReadAllBytes(filePath))
            ?? throw new InvalidDataException("编辑器无法解码该图片。");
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
    public partial string CurveLabel { get; private set; } = "曲线:无";

    /// <summary>操作反馈行。</summary>
    [ObservableProperty]
    public partial string StatusHint { get; set; } = string.Empty;

    public event EventHandler? RequestClose;

    partial void OnBrightnessChanged(float value) => QueuePreview();
    partial void OnContrastChanged(float value) => QueuePreview();
    partial void OnSaturationChanged(float value) => QueuePreview();
    partial void OnTemperatureChanged(float value) => QueuePreview();

    [RelayCommand]
    private void CycleCurve()
    {
        _curveIndex = (_curveIndex + 1) % CurvePresets.Length;
        CurveLabel = $"曲线:{CurvePresets[_curveIndex]}";
        QueuePreview();
    }

    [RelayCommand]
    private void Reset()
    {
        Brightness = Contrast = Saturation = Temperature = 0;
        _curveIndex = 0;
        CurveLabel = "曲线:无";
        RenderPreview();
        StatusHint = "已重置。";
    }

    /// <summary>另存副本:全分辨率 PNG 写回同目录「原名-edited.png」,监听器会自动收进库。</summary>
    [RelayCommand]
    private async Task SaveCopyAsync()
    {
        StatusHint = "渲染全分辨率中…";
        var source = _filePath;
        var (adjustments, curve) = CurrentEdit();
        try
        {
            var target = await Task.Run(() =>
            {
                var bytes = PhotoEditor.ApplyToPng(File.ReadAllBytes(source), adjustments, curve);
                var directory = Path.GetDirectoryName(source)!;
                var stem = Path.GetFileNameWithoutExtension(source);
                var target = Path.Combine(directory, $"{stem}-edited.png");
                File.WriteAllBytes(target, bytes);
                return target;
            });
            StatusHint = $"已另存副本:{Path.GetFileName(target)};稍后自动进库。";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StatusHint = $"另存失败:{ex.Message}";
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

    private (Adjustments, CurvePoints?) CurrentEdit() =>
        (new Adjustments(Brightness, Contrast, Saturation, Temperature),
         _curveIndex == 0 ? null : CurvePoints.Lift(_curveIndex == 1 ? 0.6f : -0.6f));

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
        var (adjustments, curve) = CurrentEdit();
        using var rendered = PhotoEditor.Apply(_previewSource, adjustments, curve);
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
