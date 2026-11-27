using Android.App;
using Avalonia;
using Avalonia.Android;

namespace CView.App.Platforms.Android;

/// <summary>Android 入口:单视图生命周期由 App(ISingleViewApplicationLifetime)挂 ShellView。</summary>
[Activity(
    Label = "CView",
    Theme = "@style/MyTheme.NoActionBar",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize
        | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : AvaloniaMainActivity<App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        Program.ConfigureApp(builder).LogToTrace();
}
