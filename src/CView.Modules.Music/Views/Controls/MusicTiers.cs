using Avalonia;
using Avalonia.Controls;

namespace CView.Modules.Music.Views.Controls;

/// <summary>
/// 版式档位级联(挂在音乐页面区上,整棵可视树继承):窄档 / 中档的页面级反应(曲目行收列、统计两列、栅格单列)
/// 都从它读——相当于原型媒体查询在 Avalonia 里的落点,页面控件不用各自认识外壳。
/// </summary>
public static class MusicTiers
{
    public static readonly AttachedProperty<bool> IsNarrowProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsNarrow", typeof(MusicTiers), inherits: true);

    public static readonly AttachedProperty<bool> IsMediumProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsMedium", typeof(MusicTiers), inherits: true);

    public static bool GetIsNarrow(Control control) => control.GetValue(IsNarrowProperty);

    public static void SetIsNarrow(Control control, bool value) => control.SetValue(IsNarrowProperty, value);

    public static bool GetIsMedium(Control control) => control.GetValue(IsMediumProperty);

    public static void SetIsMedium(Control control, bool value) => control.SetValue(IsMediumProperty, value);
}
