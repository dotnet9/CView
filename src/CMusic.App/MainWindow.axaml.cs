using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Interactivity;
using TKCode.Arc;

using CView.Modules.Music.ViewModels;
using CView.Shell.ViewModels;
namespace CMusic.App;

/// <summary>CMusic 主窗口:壳层宿主(ArcWindow 自绘标题栏)。</summary>
public partial class MainWindow : ArcWindow
{
    public MainWindow()
    {
        InitializeComponent();
        KeyDown += OnWindowKeyDown; // 全局键盘控制(M94):输入框聚焦时不抢键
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
