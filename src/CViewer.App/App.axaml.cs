using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CView.Infrastructure.Library;
using CView.Infrastructure.Platform;
using CView.Playback.Engine;
using CView.Shell.ViewModels;
using CView.Modules.Gallery.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using CViewer.App.Views;

namespace CViewer.App;

public partial class App : Avalonia.Application
{
    /// <summary>产品身份:品牌文案/模块集/MCP 端口;三个产品各不相同。</summary>
    public static readonly ShellProduct Product = new(
        Id: "cviewer",
        Brand: "CViewer",
        WindowTitle: "本地优先的相册",
        WelcomeTagline: "把光阴,看清楚 · 本地优先 · 不迁移、不上传、免账号",
        WelcomeOpenLabel: "📁  打开图库",
        WelcomeCreateLabel: "✨  新建图库",
        WelcomeHint: "打开一个照片文件夹,元数据旁挂保存,不改你的照片。",
        WizardHeadline: "这个图库想拾起哪些能力?",
        DefaultModule: "gallery",
        AlwaysModules: ["gallery"],
        OptionalModules: ["ai"],
        DefaultMcpPort: 17900,
        AuditPath: null,
        AssetAssembly: "CViewer.App")
    {
        ChineseName = "晰照",
        RecommendedModelId = "cview-qwen3vl:4b",
        AccentHex = "#17A88F",
        WizardLabels =
        [
            
        ],
    };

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
                DataContext = AppHost.Services.GetRequiredService<GalleryAppViewModel>(),
            };
            var mainVm = (GalleryAppViewModel)desktop.MainWindow.DataContext;
            // MCP 服务随应用启动恢复(开关开着就监听);本地模型开关开着也顺手把服务拉起来。
            _ = mainVm.Mcp.InitializeAsync();
            _ = mainVm.LocalLlm.RefreshAsync();
            desktop.ShutdownRequested += (_, _) =>
            {
                mainVm.LocalLlm.Shutdown();
                _ = mainVm.Mcp.ShutdownAsync();
                _ = AppHost.StopAsync(TimeSpan.FromSeconds(3));
            };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime factoryLifetime)
        {
            // 移动端(Avalonia 12):活动生命周期用工厂供给壳层视图。
            factoryLifetime.MainViewFactory = () => new ProductShellView
            {
                DataContext = AppHost.Services.GetRequiredService<GalleryAppViewModel>(),
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            singleView.MainView = new ProductShellView
            {
                DataContext = AppHost.Services.GetRequiredService<GalleryAppViewModel>(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static IHost BuildHost()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();

        // 数据根目录:旁挂数据(元数据/缩略图/设置)都在应用数据区;分产品设置文件,旧 settings.json 回落。
        var dataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CView");
        var settingsPath = Path.Combine(dataRoot, "settings.cviewer.json");
        builder.Services.AddSingleton(new SettingsStore(settingsPath,
            Path.Combine(dataRoot, "settings.json"), App.Product.DefaultMcpPort));
        builder.Services.AddSingleton<ILibrarySessionFactory>(new LibrarySessionFactory(dataRoot));
        builder.Services.AddSingleton<Func<VideoPlayerSession>>(() => VideoPlayerSession.CreateShared());
        builder.Services.AddSingleton<GalleryAppViewModel>(sp => ActivatorUtilities.CreateInstance<GalleryAppViewModel>(
            sp, App.Product, sp.GetRequiredService<ILibrarySessionFactory>(),
            sp.GetRequiredService<Func<VideoPlayerSession>>(),
            sp.GetRequiredService<SettingsStore>()));

        return builder.Build();
    }
}
