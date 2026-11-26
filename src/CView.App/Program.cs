using Avalonia;
using TKCode.Arc;
using TKCode.Arc.Fonts;

namespace CView.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .WithArcFonts()
            .UseArc(arc => arc
                .UseArcControls()
                // 桌面直读内核:Windows=Media Foundation / macOS=AVFoundation / Linux=GStreamer;
                // 原生库随包 runtimes/<rid>/native 分发,失败自动回落 simulated(路由层用 IsReal 门控)。
                .UseArcVideoNative()
                // 不发布具体外观,懒加载的控制主题不会落盘,控件就会"裸奔"。
                .WithTheme(t => t.Appearance(ArcAppearance.System).Accent(ArcAccentPreset.Neutral)))
            .LogToTrace();
}
