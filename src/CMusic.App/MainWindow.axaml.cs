using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CView.Modules.Music.ViewModels.Shell;
using CView.Modules.Music.ViewModels;
using CView.Shell.ViewModels;
using TKCode.Arc;

namespace CMusic.App;

/// <summary>CMusic 主窗口:壳层宿主(ArcWindow 自绘标题栏)。</summary>
public partial class MainWindow : ArcWindow
{
    public MainWindow()
    {
        InitializeComponent();
        KeyDown += OnWindowKeyDown; // 全局键盘控制(M94):输入框聚焦时不抢键
        Opened += (_, _) => RestoreWindowBounds(); // 窗口几何记忆(M102)
        Closing += (_, _) => SaveWindowBounds();
    }

    /// <summary>恢复上次窗口几何:越出当前可视区域的坐标回落居中默认(QQ 音乐式记忆)。</summary>
    private void RestoreWindowBounds()
    {
        var settings = (DataContext as MusicAppViewModel)?.Settings.Load();
        if (settings is not { } saved
            || saved.WindowWidth < 400 || saved.WindowHeight < 300)
        {
            return; // 从未保存或尺寸过小:保持 XAML 默认
        }

        Width = saved.WindowWidth;
        Height = saved.WindowHeight;
        var target = new Avalonia.PixelPoint((int)saved.WindowX, (int)saved.WindowY);
        Position = IsPointOnAnyScreen(target) ? target : Position; // 屏外(拔显示器等)回落居中
    }

    private bool IsPointOnAnyScreen(Avalonia.PixelPoint point)
    {
        foreach (var screen in Screens.All)
        {
            if (screen.WorkingArea.Contains(point))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>关窗时保存几何;设置落盘失败不影响关闭。</summary>
    private void SaveWindowBounds()
    {
        if (DataContext is not MusicAppViewModel vm)
        {
            return;
        }

        try
        {
            vm.Settings.Save(vm.Settings.Load() with
            {
                WindowX = Position.X,
                WindowY = Position.Y,
                WindowWidth = Width,
                WindowHeight = Height,
            });
            vm.NowPlaying?.SaveQueueSnapshot(); // 队列快照(M110):重开恢复播放列表
        }
        catch (Exception)
        {
            // 几何/快照是锦上添花。
        }
    }

    /// <summary>全局键盘:空格=播放/暂停,Media 键四连(PlayPause/Next/Previous/Stop);打字焦点在输入框时让路。</summary>
    private void OnWindowKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (DataContext is not MusicAppViewModel vm || vm.NowPlaying is not { } nowPlaying)
        {
            return;
        }

        // 输入框/可编辑控件不抢空格(文本输入优先;arc:Input 模板内含 TextBox,查祖先覆盖)。
        if (e.Source is Avalonia.Controls.TextBox
            || (e.Source as Avalonia.Visual)?.FindAncestorOfType<Avalonia.Controls.TextBox>() is not null)
        {
            return;
        }

        switch (e.Key)
        {
            case Avalonia.Input.Key.Space:
                nowPlaying.ToggleCommand.Execute(null);
                e.Handled = true;
                break;
            case Avalonia.Input.Key.MediaPlayPause:
                nowPlaying.ToggleCommand.Execute(null);
                e.Handled = true;
                break;
            case Avalonia.Input.Key.MediaNextTrack:
                _ = nowPlaying.NextAsync();
                e.Handled = true;
                break;
            case Avalonia.Input.Key.MediaPreviousTrack:
                _ = nowPlaying.PreviousAsync();
                e.Handled = true;
                break;
        }
    }

    /// <summary>标题栏搜索:回车走功能搜索;Shift+Enter / 右侧按钮发给 AI 助手浮窗。</summary>
    private void OnSearchKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (DataContext is not ShellViewModel vm)
        {
            return;
        }

        if (e.Key == Avalonia.Input.Key.Enter)
        {
            e.Handled = true;
            if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift))
            {
                _ = vm.AskAiCommand.ExecuteAsync(null);
            }
            else
            {
                _ = vm.SubmitTitleSearchCommand.ExecuteAsync(null);
            }
        }
    }

    /// <summary>「问 AI」按钮:展开浮窗并把标题栏输入直接发给助手。</summary>
    private void OnAskAiClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel vm)
        {
            _ = vm.AskAiCommand.ExecuteAsync(null);
        }
    }
}
