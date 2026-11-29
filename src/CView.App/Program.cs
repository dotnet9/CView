using Avalonia;
using Avalonia.Media;
using TKCode.Arc;
using TKCode.Arc.Fonts;
using CView.App.Themes;

namespace CView.App;

public static class Program
{
#if !ANDROID && !IOS
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        ConfigureApp(AppBuilder.Configure<App>())
            .UsePlatformDetect()
            .LogToTrace();
#endif

    /// <summary>
    /// 应用级配置(Arc 控件家族 + 主题 + 字案 + 桌面直读内核),与平台无关;
    /// 正式入口接 UsePlatformDetect,界面快照工具(CView.Snaps)接 UseHeadless。
    /// </summary>
    public static AppBuilder ConfigureApp(AppBuilder builder) =>
        builder
            .WithInterFont()
            .WithArcFonts()
            .UseArc(arc => arc
                .UseArcControls()
                // AI 回复富文本:StreamMark 流式渲染(Arc 同门 Markdown 控件)。
                .UseArcMarkdown()
#if !ANDROID && !IOS
                // 桌面直读内核:Windows=Media Foundation / macOS=AVFoundation / Linux=GStreamer;
                // 原生库随包 runtimes/<rid>/native 分发,失败自动回落 simulated(路由层用 IsReal 门控)。
                // 移动端播放内核 M28 定(AVPlayer/Media3/libvlc),桌面专属包不进移动批。
                .UseArcVideoNative()
#endif
                // 不发布具体外观,懒加载的控制主题不会落盘,控件就会"裸奔"。
                // CView(拾光)视觉复刻:amber 种子 + CView 预设(深浅双主题令牌覆盖)。
                .WithTheme(t => t.Appearance(ArcAppearance.System)
                    .Accent(Color.Parse(CViewThemePreset.AccentHex))
                    .Preset(CViewThemePreset.Create())));
}
