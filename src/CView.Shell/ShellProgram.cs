using Avalonia;
using System.IO;
using Avalonia.Media;
using CView.Shell.Themes;
using TKCode.Arc;
using TKCode.Arc.Fonts;

namespace CView.Shell;

/// <summary>
/// 应用级 Avalonia 配置(Arc 控件家族 + 主题 + 字案 + 桌面直读内核),与平台无关;
/// 各产品宿主的 Program 接 UsePlatformDetect,界面快照工具(CView.Snaps)接 UseHeadless。
/// </summary>
public static class ShellProgram
{
    public static AppBuilder ConfigureApp(AppBuilder builder, string? accentHex = null)
    {
        // Android:语言 JSON 在 APK assets,先落盘数据目录再引导(JsonLangPlugin 只认文件夹);
        // BaseDirectory 只读不能当资源根。桌面直用 BaseDirectory\I18n。
        var i18nRoot = OperatingSystem.IsAndroid()
            ? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "CView")
            : null;
        Localization.LangBootstrap.Initialize(i18nRoot);
        return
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
                .WithTheme(t => t.Appearance(ArcAppearance.Light)
                    .Accent(Color.Parse(accentHex ?? CViewThemePreset.AccentHex))
                    .Preset(CViewThemePreset.Create(accentHex ?? CViewThemePreset.AccentHex))));
    }
}
