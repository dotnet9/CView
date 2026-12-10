using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using CView.Shell;
using CView.Shell.Themes;
using CView.Shell.ViewModels;
using TKCode.Arc;
using TKCode.Arc.Fonts;

namespace CView.Snaps;

/// <summary>
/// Snaps 专用 Application:手动加载拾光的品牌字典作应用级缺省(卡带窗口在窗口级挂自家那份,见 SnapsWindow),
/// 不在应用级合并产品画刷——同名键几份撞在一起,只有一份能赢。
/// </summary>
public class SnapsApp : Avalonia.Application
{
    public override void Initialize()
    {
        // 不调 AvaloniaXamlLoader.Load(this):没有 App.axaml,资源在代码里手动注册。
        // 品牌色画刷字典(CViewPalette.axaml)从 Shell 资源装载:产品宿主各自合并自家副本,
        // 快照宿主不依赖产品工程,直接挂共享原件——否则 CView* 画刷全部落空,
        // 播放页氛围底/侧栏渐变等在快照里永远不可见,色值问题无从暴露。
        Resources.MergedDictionaries.Add(new SnapsPalette());
        // Arc 主题(WithTheme)由 ShellProgram.ConfigureApp 注册,ShellSidebarView 等运行时
        // 仍从 DynamicResource 读品牌色;headless 快照用 Skia 渲染,品牌色缺失只影响色值不影响布局。
    }
}

/// <summary>Snaps 用的 ShellProduct(与产品宿主 App.axaml.cs 里的定义一致)。</summary>
public static class SnapsProducts
{
    public static readonly ShellProduct CViewer = new(
        Id: "cviewer", Brand: "CViewer", WindowTitle: "本地优先的相册",
        WelcomeTagline: "本地优先的照片库", WelcomeOpenLabel: "📁 打开图库",
        WelcomeCreateLabel: "✨ 新建图库", WelcomeHint: "打开一个照片文件夹。",
        WizardHeadline: "这个图库想拾起哪些能力?",
        DefaultModule: "gallery", AlwaysModules: ["gallery"], OptionalModules: ["ai"],
        DefaultMcpPort: 17900, AssetAssembly: null)
    {
        WizardLabels = [],
        RecommendedModelId = "cview-qwen3vl:4b",
        AccentHex = "#17A88F", // 与 brand/cviewer/product.json 同源,快照即真机配色
    };
}
