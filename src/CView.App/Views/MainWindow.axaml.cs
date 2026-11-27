using Avalonia.Controls;
using CView.App.ViewModels;
using TKCode.Arc;

namespace CView.App.Views;

/// <summary>
/// 桌面主窗口:壳层内容全部在 ShellView(UserControl),窗口只承载标题与尺寸;
/// 移动端(ISingleViewApplicationLifetime)直接挂 ShellView,不走本类。
/// </summary>
public partial class MainWindow : ArcWindow
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
