using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels;

namespace CView.Modules.Music.Views;

/// <summary>常驻播放条:进度拖跳按「按下停写、松手落点跳转」(对齐 PlayerWindow);点曲目区展开播放页。</summary>
public partial class MiniPlayerBar : UserControl
{
    public MiniPlayerBar()
    {
        InitializeComponent();
    }

    private NowPlayingViewModel? Vm => DataContext as NowPlayingViewModel;

    /// <summary>曲目区点击:展开播放页(整行热区,不与按钮冲突)。</summary>
    private void OnBarReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (Vm is { Session: not null } vm)
        {
            vm.IsExpanded = true;
        }
    }

    private void OnSeekPointerPressed(object? sender, PointerPressedEventArgs e) =>
        Vm?.Session?.BeginSeekCommand.Execute(null);

    private void OnSeekPointerReleased(object? sender, PointerReleasedEventArgs e) =>
        Vm?.Session?.EndSeekCommand.Execute(null);
}
