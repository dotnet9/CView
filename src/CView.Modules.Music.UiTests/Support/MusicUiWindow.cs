using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels;
using CView.Modules.Music.ViewModels.Pages;

namespace CView.Modules.Music.UiTests.Support;

/// <summary>
/// 一扇真实渲染的音乐主区窗口:内容顶栏 + 页面区绑到完整模块对象图(夹具),1360×860 与桌面主窗口同量级。
/// 所有用例都经它拿到窗口、模块与播放中心;Dispose 时关窗并销毁整棵对象图。
/// </summary>
public sealed class MusicUiWindow : IDisposable
{
    public MusicUiWindow()
    {
        Library = new MusicTestLibrary();
        Library.SeedThreeTracks();
        Library.Module.Reload();
        Shell = new MusicUiShell(Library);
        Window = new Window
        {
            Title = "CMusic UI Tests",
            Width = 1360,
            Height = 860,
            Content = new MusicTestShell { DataContext = Shell },
        };
        Window.Show();
    }

    public MusicTestLibrary Library { get; }

    /// <summary>测试壳数据面(面包屑 / 播放页占位走真实的 ShellContentState)。</summary>
    public MusicUiShell Shell { get; }

    public Window Window { get; }

    /// <summary>音乐模块门面(页面 VM 都从它取)。</summary>
    public CView.Modules.Music.ViewModels.MusicViewModel Module => Library.Module;

    public MusicPageState Page => Library.Page;

    /// <summary>换到某个分类并等页面装载、绑定落定。</summary>
    public async Task GoToAsync(string category)
    {
        Page.Category = category;
        await HeadlessUi.SettleAsync();
    }

    public void Dispose()
    {
        Window.Close();
        Dispatcher.UIThread.RunJobs();
        Library.Dispose();
    }
}
