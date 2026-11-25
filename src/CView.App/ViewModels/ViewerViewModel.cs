using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CView.Core.Media;
using CView.Infrastructure.Library;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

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

    public string PositionLabel => Total == 0 ? string.Empty : $"{Index + 1} / {Total}";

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
            var page = await Task.Run(() => _session.Store.QueryPage(Index, 1));
            Current = page.Count > 0 ? page[0] : null;
            OnPropertyChanged(nameof(PositionLabel));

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
    }
}
