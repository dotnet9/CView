using Avalonia;
using Avalonia.iOS;
using Foundation;

namespace CView.App.Platforms.iOS;

/// <summary>iOS 入口:单视图生命周期由 App(ISingleViewApplicationLifetime)挂 ShellView。</summary>
[Register("AppDelegate")]
public partial class AppDelegate : AvaloniaAppDelegate<App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        global::CView.App.Program.ConfigureApp(builder).LogToTrace();
}
