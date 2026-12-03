using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using CView.Modules.Music.ViewModels;

namespace CView.Modules.Music.Views;

/// <summary>
/// 桌面歌词悬浮窗:置顶/无边框/透明,半透明歌词条,悬停右上浮现关闭钮;
/// 整窗可拖动,位置记忆进设置(重开恢复上次位置)。
/// </summary>
public partial class DeskLyricsWindow : Window
{
    private readonly NowPlayingViewModel _vm;

    public DeskLyricsWindow(NowPlayingViewModel vm)
    {
        InitializeComponent();
        Opened += OnOpenedPosition;
        _vm = vm;
        DataContext = vm;
        var saved = vm.Settings.Load();
        if (saved.DeskLyricsX >= 0 && saved.DeskLyricsY >= 0)
        {
            Position = new PixelPoint((int)saved.DeskLyricsX, (int)saved.DeskLyricsY);
        }

        DragRoot.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginMoveDrag(e);
            }
        };
        // 歌词全空(没在放/纯音乐)时不占屏:自适应宽高,此处置零尺寸托底。
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NowPlayingViewModel.DeskLyricsLine))
            {
                if (string.IsNullOrEmpty(vm.DeskLyricsLine) && string.IsNullOrEmpty(vm.DeskLyricsNextLine))
                {
                    Opacity = 0.35; // 待播/无词:弱存在感(可拖走/关闭)
                }
                else
                {
                    Opacity = 1;
                }
            }
        };
    }

    /// <summary>恢复上次位置;首次打开(无记忆位置)落屏幕右下(QQ 音乐默认位)。</summary>
    private void OnOpenedPosition(object? sender, EventArgs e)
    {
        if (Position == default)
        {
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                var work = screen.WorkingArea;
                Position = new PixelPoint(
                    work.X + work.Width - (int)(Bounds.Width + 60),
                    work.Y + work.Height - 140);
            }
        }
    }

    /// <summary>关闭钮:回写开关(宿主监听后统一关窗并存位置)。</summary>
    private void OnCloseClicked(object? sender, RoutedEventArgs e) => _vm.ShowDeskLyrics = false;

    /// <summary>锁定切换(M112):锁定=点击穿透(WS_EX_TRANSPARENT|WS_EX_LAYERED),防误拖。</summary>
    private void OnLockClicked(object? sender, RoutedEventArgs e) => _vm.DeskLyricsLocked = !_vm.DeskLyricsLocked;

    /// <summary>锁定态:按钮弱提示;穿透仅 Windows 实现(其余平台只影响按钮态,行为退化为无穿透)。</summary>
    private void ApplyLock(bool locked)
    {
        LockBtn.Content = locked ? "🔒" : "🔓";
        LockBtn.Opacity = locked ? 0.35 : 0.6;
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        if (TryGetPlatformHandle()?.Handle is not { } hwnd)
        {
            return;
        }

        const int GWL_EXSTYLE = -20;
        const long WS_EX_LAYERED = 0x00080000;
        const long WS_EX_TRANSPARENT = 0x00000020;
        var style = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE,
            locked ? style | WS_EX_LAYERED | WS_EX_TRANSPARENT : style & ~(WS_EX_LAYERED | WS_EX_TRANSPARENT));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern long GetWindowLong(IntPtr hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern void SetWindowLong(IntPtr hWnd, int nIndex, long dwNewLong);

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        SavePosition();
        base.OnClosing(e);
    }

    private void SavePosition()
    {
        try
        {
            _vm.Settings.Save(_vm.Settings.Load() with
            {
                DeskLyricsX = Position.X,
                DeskLyricsY = Position.Y,
            });
        }
        catch (Exception)
        {
            // 位置落盘失败不影响歌词展示。
        }
    }
}
