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
