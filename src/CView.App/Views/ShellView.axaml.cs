using Avalonia.Controls;
using CView.App.ViewModels;

namespace CView.App.Views;

/// <summary>
/// 壳层组装:数据驱动侧栏 + 各模块面板。启动链路(载设置/恢复库/欢迎窗)
/// 与跨模块的播放器就绪接线在这里;图库交互在 GalleryView,侧栏在 ShellSidebarView。
/// </summary>
public partial class ShellView : UserControl
{
    private MainWindowViewModel Vm => (MainWindowViewModel)DataContext!;

    public ShellView()
    {
        InitializeComponent();

        Loaded += async (_, _) =>
        {
            Vm.LoadAppSettings();
            // 恢复上次图库是尽力而为:库里任何坏数据都不该让启动链路崩掉。
            try
            {
                await Vm.OpenLastLibraryAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[CView] 恢复上次图库失败:{ex}");
                Vm.StatusLine = $"恢复上次图库失败:{ex.Message};可重新选择图库文件夹。";
            }

            if (!Vm.HasLibrary)
            {
                ShowWelcome();
            }
        };

        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.PlayerReady += (_, player) => _ = AppDialogs.ShowModalAsync(this, new PlayerWindow(player))
                    .ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(
                        () => viewModel.CinemaModule?.RefreshProgress()));
                viewModel.RequestWelcome += (_, _) => ShowWelcome();
            }
        };
    }

    /// <summary>欢迎窗:模态;图库就绪(VM.LibraryOpened)后自动关闭。</summary>
    private async void ShowWelcome()
    {
        var welcome = new WelcomeWindow { DataContext = Vm };
        void ReadyHandler(object? s, EventArgs e)
        {
            if (s is MainWindowViewModel vm)
            {
                vm.LibraryOpened -= ReadyHandler;
            }

            welcome.Close();
        }

        Vm.LibraryOpened += ReadyHandler;
        await AppDialogs.ShowModalAsync(this, welcome);
    }
}
