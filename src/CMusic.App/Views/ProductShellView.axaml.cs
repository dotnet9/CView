using Avalonia.Controls;
using System.IO;
using CView.Shell.ViewModels;
using CView.Modules.Music.ViewModels;
using CView.Modules.Music.Views;
using CView.Shell.Views;

namespace CMusic.App.Views;

/// <summary>
/// CMusic 壳组装:数据驱动侧栏 + 产品模块面板。启动链路(载设置/恢复库/欢迎窗)
/// 与播放器就绪接线在这里。
/// </summary>
public partial class ProductShellView : UserControl
{
    private ShellViewModel Vm => (ShellViewModel)DataContext!;
    private DeskLyricsWindow? _deskLyrics;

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
                // 堆栈落临时日志(状态行只留一句,方便定位启动期问题)。
                System.Diagnostics.Trace.WriteLine($"[CMusic] 恢复上次库失败:{ex}");
                try
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "cview-restore-error.log"), ex.ToString());
                }
                catch
                {
                    // 日志写不进去不拦启动。
                }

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
                // 桌面歌词:随播放中心的开关挂/摘悬浮窗(换库重建模块后重新挂钩)。
                viewModel.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(MusicAppViewModel.NowPlaying))
                    {
                        HookDeskLyrics(viewModel);
                    }
                };
                HookDeskLyrics(viewModel);
            }
        };
    }

    /// <summary>桌面歌词开关 ↔ 悬浮窗单例;移动端无独立窗口模型,不挂(布局专项处理)。</summary>
    private void HookDeskLyrics(MusicAppViewModel viewModel)
    {
        if (viewModel.NowPlaying is not { } nowPlaying || CView.Shell.Views.AppDialogs.IsMobile)
        {
            return;
        }

        nowPlaying.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NowPlayingViewModel.ShowDeskLyrics))
            {
                SyncDeskLyrics(nowPlaying);
            }
        };
        SyncDeskLyrics(nowPlaying);
    }

    private void SyncDeskLyrics(NowPlayingViewModel nowPlaying)
    {
        if (nowPlaying.ShowDeskLyrics && _deskLyrics is null)
        {
            _deskLyrics = new DeskLyricsWindow(nowPlaying);
            _deskLyrics.Closed += (_, _) => _deskLyrics = null;
            _deskLyrics.Show();
        }
        else if (!nowPlaying.ShowDeskLyrics && _deskLyrics is not null)
        {
            _deskLyrics.Close();
            _deskLyrics = null;
        }
    }

    /// <summary>欢迎窗:模态;库就绪(VM.LibraryOpened)后自动关闭。</summary>
    private async void ShowWelcome()
    {
        // 移动端(Android/iOS)无 Window 模型(new 即 NotSupportedException),欢迎页留待移动布局专项。
        if (AppDialogs.IsMobile)
        {
            return;
        }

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
