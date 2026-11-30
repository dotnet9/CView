using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.Modules.Music.ViewModels;
using CView.Shell.ViewModels;

namespace CView.Modules.Music.Views;

/// <summary>CMusic 设置页:音乐库入口(共享核心嵌底部)。</summary>
public partial class MusicSettingsView : UserControl
{
    private MusicAppViewModel? Vm => DataContext as MusicAppViewModel;

    public MusicSettingsView()
    {
        InitializeComponent();
    }

    private void OnWelcomeClicked(object? sender, RoutedEventArgs e) => Vm?.OpenWelcomeCommand.Execute(null);
}
