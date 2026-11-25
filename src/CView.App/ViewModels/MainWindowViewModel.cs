using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>主窗口状态树骨架:M1 起按「图库 / 网盘 / 影院 / 电视」分域扩展。</summary>
public partial class MainWindowViewModel : ObservableObject
{
    [ObservableProperty]
    public partial string Title { get; set; } = "CView";

    [ObservableProperty]
    public partial string Subtitle { get; set; } =
        "本地优先照片与媒体库 · M0 骨架:分层 / Semi+Ursa / DI 宿主已就绪";

    [RelayCommand]
    private void Ready() =>
        Subtitle = "按钮 → 命令 → 状态通知链路 ✓,下一步 M1:文件夹图库扫描与网格。";
}
