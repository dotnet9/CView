using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels.Player;

namespace CView.Modules.Music.Views.Player;

/// <summary>常驻播放条:进度拖跳按「按下停写、松手落点跳转」(对齐 PlayerWindow);点曲目区展开播放页。</summary>
public partial class MiniPlayerBar : UserControl
{
    public MiniPlayerBar()
    {
        InitializeComponent();
    }

    private NowPlayingViewModel? Vm => DataContext as NowPlayingViewModel;

    /// <summary>播放条滚轮调音量(M107):一格 ±5,0-100 钳制;输入框等不拦(整条无文本控件)。</summary>
    private void OnBarWheel(object? sender, PointerWheelEventArgs e)
    {
        if (Vm is not { } vm)
        {
            return;
        }

        var step = e.Delta.Y > 0 ? 5 : -5;
        vm.VolumePercent = Math.Clamp(vm.VolumePercent + step, 0, 100);
        e.Handled = true;
    }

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
