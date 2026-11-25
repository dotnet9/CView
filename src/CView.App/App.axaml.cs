using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CView.App.ViewModels;
using CView.App.Views;
using CView.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CView.App;

public partial class App : Application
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
            desktop.ShutdownRequested += (_, _) => _ = AppHost.StopAsync(TimeSpan.FromSeconds(3));
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static IHost BuildHost()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();

        // 图库根目录:首版固定在本地应用数据;M1 建库引导再做成可选路径。
        var libraryRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CView", "Library");
        builder.Services.AddSingleton(new GalleryDatabase(libraryRoot));
        builder.Services.AddSingleton<MainWindowViewModel>();

        return builder.Build();
    }
}
