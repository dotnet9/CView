using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CView.App.ViewModels;
using CView.App.Views;
using CView.Infrastructure.Library;
using CView.Infrastructure.Platform;
using CView.Playback.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CView.App;

public partial class App : Avalonia.Application
{
    /// <summary>应用级宿主:服务注册集中在 <see cref="BuildHost" />,界面只取用。</summary>
    public IHost AppHost { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        AppHost = BuildHost();
        AppHost.Start();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = AppHost.Services.GetRequiredService<MainWindowViewModel>(),
            };
            var mainVm = (MainWindowViewModel)desktop.MainWindow.DataContext;
            // MCP 服务随应用启动恢复(开关开着就监听);本地模型开关开着也顺手把服务拉起来,
            // 助手不用等用户先去设置页。退出时两样一起收掉。
            _ = mainVm.Mcp.InitializeAsync();
            _ = mainVm.LocalLlm.RefreshAsync();
            desktop.ShutdownRequested += (_, _) =>
            {
                // 本地模型服务跟着应用走:退出即停,模型文件保留,下次启动再拉起。
                mainVm.LocalLlm.Shutdown();
                _ = mainVm.Mcp.ShutdownAsync();
                _ = AppHost.StopAsync(TimeSpan.FromSeconds(3));
            };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime factoryLifetime)
        {
            // 移动端(Avalonia 12):活动生命周期用工厂供给壳层视图。
            factoryLifetime.MainViewFactory = () => new ShellView
            {
                DataContext = AppHost.Services.GetRequiredService<MainWindowViewModel>(),
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            // 兜底:平台只提供单视图生命周期时直接挂壳层。
            singleView.MainView = new ShellView
            {
                DataContext = AppHost.Services.GetRequiredService<MainWindowViewModel>(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static IHost BuildHost()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();

        // 数据根目录:旁挂数据(元数据/缩略图/设置)都在应用数据区,照片目录保持原样。
        var dataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CView");
        builder.Services.AddSingleton(new SettingsStore(Path.Combine(dataRoot, "settings.json")));
        builder.Services.AddSingleton<ILibrarySessionFactory>(new LibrarySessionFactory(dataRoot));
        builder.Services.AddSingleton<Func<VideoPlayerSession>>(() => VideoPlayerSession.CreateShared());
        builder.Services.AddSingleton<MainWindowViewModel>();

        return builder.Build();
    }
}
