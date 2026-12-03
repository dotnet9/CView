using Avalonia.Controls;
using CView.Infrastructure.Library;
using CView.Infrastructure.Platform;
using CView.Modules.Music.TestSupport;
using CView.Modules.Music.ViewModels.Shell;
using CodeWF.Toolkit.EventBus;

namespace CView.Modules.Music.UiTests.Support;

/// <summary>
/// 真外壳的无头宿主:真 <see cref="MusicAppViewModel" />(真会话工厂)+ 真开库链路(首扫入库、挂模块、挂设置页),
/// 主区是 <see cref="MusicTestAppShell" />。设置页这类跨外壳与模块的界面用它验;Dispose 时销毁外壳并关窗。
/// </summary>
public sealed class MusicTestApp : IDisposable
{
    /// <param name="trackCount">音乐文件夹里预先放几首 WAV(开库首扫入库)。</param>
    public MusicTestApp(int trackCount = 2)
    {
        Root = Path.Combine(Path.GetTempPath(), $"cmusic-app-ui-{Guid.NewGuid():N}");
        MusicFolder = Path.Combine(Root, "music");
        Directory.CreateDirectory(MusicFolder);
        for (var i = 1; i <= trackCount; i++)
        {
            WavFile.Write(Path.Combine(MusicFolder, $"歌{i}.wav"));
        }

        App = new MusicAppViewModel(MusicTestProducts.CMusic, new LibrarySessionFactory(Path.Combine(Root, "data")),
            () => null!, new SettingsStore(Path.Combine(Root, "settings.json")), new EventBus());
        Window = new Window
        {
            Title = "CMusic app UI tests",
            Width = 1360,
            Height = 860,
            Content = new MusicTestAppShell { DataContext = App },
        };
        Window.Show();
    }

    public MusicAppViewModel App { get; }

    public Window Window { get; }

    /// <summary>临时根目录(设置文件 / 会话数据都在这下面)。</summary>
    public string Root { get; }

    /// <summary>音乐文件夹(开库扫描入库的那一个)。</summary>
    public string MusicFolder { get; }

    /// <summary>走产品的开库链路(首扫 → 挂模块 → 挂设置页),等装载落定。</summary>
    public async Task OpenAsync()
    {
        await App.OpenLibraryAsync(MusicFolder);
        await HeadlessUi.SettleAsync();
    }

    /// <summary>进设置页并等页面装载。</summary>
    public async Task OpenSettingsAsync()
    {
        await App.NavigateToAsync("settings");
        await HeadlessUi.SettleAsync();
    }

    public void Dispose()
    {
        Window.Close();
        App.Dispose();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // 文件被占用(Windows 时序):留临时文件,不污染断言。
        }
    }
}
