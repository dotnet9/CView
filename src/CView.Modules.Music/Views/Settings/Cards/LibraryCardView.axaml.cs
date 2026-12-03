using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CView.Modules.Music.ViewModels.Settings;

namespace CView.Modules.Music.Views.Settings.Cards;

/// <summary>
/// 设置页「音乐库」卡:扫描摘要与重新扫描绑 <see cref="ViewModels.Settings.Cards.LibraryCard" />;
/// 「切换文件夹」要弹目录选择器并开库,是视图层的事,在这里处理。
/// </summary>
public partial class LibraryCardView : UserControl
{
    public LibraryCardView()
    {
        InitializeComponent();
    }

    /// <summary>「切换文件夹」:选一个有音乐的文件夹即开库(换库同一条路)。</summary>
    private async void OnSwitchFolder(object? sender, RoutedEventArgs e)
    {
        // 目录选择器要宿主控件、开库要外壳 VM:沿可视树找设置页,经它拿外壳。
        if (this.FindAncestorOfType<MusicSettingsView>()?.DataContext is MusicSettingsViewModel { Shell: { } shell })
        {
            await CView.Shell.Views.ShellNavigation.ChooseLibraryAsync(shell, this);
        }
    }
}
