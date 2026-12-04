using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.Modules.Music.Views.Controls;

namespace CView.Modules.Music.Views.Pages;

/// <summary>MusicHomePage:数据与命令都在页面 VM 上;这里管档位版面(窄档 hero 收单列,原型 .hero{grid-template-columns:1fr})。</summary>
public partial class MusicHomePage : UserControl
{
    /// <summary>宽档 hero:文案 1.2fr / 精选唱盘 0.8fr;窄档:单列,唱盘垫底(最小高 180)。</summary>
    private const string WideHeroColumns = "1.2*,0.8*";

    private const string NarrowHeroColumns = "*";

    static MusicHomePage()
    {
        // 窄档沿页面区上的 MusicTiers 附加属性级联而来
        MusicTiers.IsNarrowProperty.Changed.AddClassHandler<MusicHomePage>((page, _) => page.ApplyTier());
    }

    public MusicHomePage()
    {
        InitializeComponent();
        ApplyTier();
    }

    /// <summary>窄档:hero 收单列(文案在上、唱盘垫底);宽档恢复两栏。</summary>
    private void ApplyTier()
    {
        var narrow = GetValue(MusicTiers.IsNarrowProperty);
        HeroGrid.ColumnDefinitions = new ColumnDefinitions(narrow ? NarrowHeroColumns : WideHeroColumns);
        HeroGrid.RowDefinitions = new RowDefinitions(narrow ? "Auto,Auto" : "Auto");
        Grid.SetRow(HeroCopy, 0);
        Grid.SetColumn(HeroCopy, 0);
        Grid.SetRow(FeatureArt, narrow ? 1 : 0);
        Grid.SetColumn(FeatureArt, narrow ? 0 : 1);
        FeatureArt.MinHeight = narrow ? 180 : 220;
    }
}
