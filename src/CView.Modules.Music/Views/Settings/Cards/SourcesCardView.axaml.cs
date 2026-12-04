using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels.Radio;
using CView.Modules.Music.ViewModels.Settings.Cards;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Modules.Music.Views.Settings.Cards;

/// <summary>
/// 设置页「在线音源」卡的视图:数据都在 <see cref="SourcesCard" />;
/// 删除源要先确认(弹窗是视图层的事),确认了才交给卡。
/// </summary>
public partial class SourcesCardView : UserControl
{
    public SourcesCardView()
    {
        InitializeComponent();
    }

    /// <summary>删除源:弹窗确认后交卡删(该源的站点一并清理,不可撤销)。</summary>
    private async void OnRemoveSource(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: MusicSourceRowViewModel row } && DataContext is SourcesCard card)
        {
            var confirmed = await CView.Shell.Views.ConfirmWindow.ShowAsync(
                Tr.R(Lang.Status.RemoveSourceTitle),
                Tr.F(Lang.Status.RemoveSourceConfirmFormat, row.Name),
                this);
            if (confirmed)
            {
                card.RemoveSource(row.Source.Id);
            }
        }
    }
}
