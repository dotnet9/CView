using Avalonia.Controls;
using CView.Shell.ViewModels;
using CView.Modules.Music.ViewModels;
using CView.Shell.Views;

namespace CMusic.App.Views;

/// <summary>
/// CMusic 壳组装:数据驱动侧栏 + 产品模块面板。启动链路(载设置/恢复库/欢迎窗)
/// 与播放器就绪接线在这里。
/// </summary>
public partial class ProductShellView : UserControl
{
    private ShellViewModel Vm => (ShellViewModel)DataContext!;

    public ProductShellView()
    {
        InitializeComponent();

        Loaded += async (_, _) =>
        {
            Vm.LoadAppSettings();
            // 恢复上次库是尽力而为:库里任何坏数据都不该让启动链路崩掉。
            try
            {
                await Vm.OpenLastLibraryAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"[CMusic] 恢复上次库失败:{ex}");
                Vm.StatusLine = $"恢复上次库失败:{ex.Message};可重新选择文件夹。";
            }

            if (!Vm.HasLibrary)
            {
                ShowWelcome();
            }
        };

        DataContextChanged += (_, _) =>
        {
            if (DataContext is MusicAppViewModel viewModel)
            {
                // 播放器就绪收编进常驻播放条(QQ 音乐式),不再弹模态窗。
                viewModel.PlayerReady += (_, player) => _ = viewModel.AdoptPlayerAsync(player);
                viewModel.RequestWelcome += (_, _) => ShowWelcome();
            }
        };
    }

    /// <summary>欢迎窗:模态;库就绪(VM.LibraryOpened)后自动关闭。</summary>
    private async void ShowWelcome()
    {
        var welcome = new WelcomeWindow { DataContext = Vm };
        void ReadyHandler(object? s, EventArgs e)
        {
            if (s is ShellViewModel vm)
            {
                vm.LibraryOpened -= ReadyHandler;
            }

            welcome.Close();
        }

        Vm.LibraryOpened += ReadyHandler;
        await AppDialogs.ShowModalAsync(this, welcome);
    }
}
