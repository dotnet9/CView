using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.App.ViewModels;
using TKCode.Arc;

namespace CView.App.Views;

/// <summary>设置页:图库入口、模块开关、缩略图档位、外观与 TMDB 密钥。</summary>
public partial class SettingsView : UserControl
{
    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HighlightProfile();
    }

    private void HighlightProfile()
    {
        if (Vm is null)
        {
            return;
        }

        var index = Vm.ThumbProfileIndex;
        ProfileSpace.Variant = index == 0 ? ButtonVariant.Primary : ButtonVariant.Ghost;
        ProfileBalanced.Variant = index == 1 ? ButtonVariant.Primary : ButtonVariant.Ghost;
        ProfileBig.Variant = index == 2 ? ButtonVariant.Primary : ButtonVariant.Ghost;
    }

    private void OnProfileClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not Avalonia.Controls.Button button)
        {
            return;
        }

        Vm.ThumbProfileIndex = button.Name switch
        {
            nameof(ProfileSpace) => 0,
            nameof(ProfileBig) => 2,
            _ => 1,
        };
        HighlightProfile();
    }

    private void OnRescanClicked(object? sender, RoutedEventArgs e)
    {
        _ = Vm?.RescanAsync();
    }

    private void OnWelcomeClicked(object? sender, RoutedEventArgs e) => Vm?.OpenWelcomeCommand.Execute(null);

    private void OnSaveClicked(object? sender, RoutedEventArgs e)
    {
        Vm?.SaveAppSettings();
        HighlightProfile();
    }
}
