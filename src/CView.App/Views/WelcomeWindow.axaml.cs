using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.App.ViewModels;

namespace CView.App.Views;

/// <summary>欢迎窗:打开图库或走建库向导(选模块与缩略图档位);图库就绪自动关闭。</summary>
public partial class WelcomeWindow : Window
{
    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    public WelcomeWindow()
    {
        InitializeComponent();
        HighlightProfile(1);
        if (Vm is not null)
        {
            HighlightProfile(Vm.ThumbProfileIndex);
        }
    }

    private async void OnOpenClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择照片文件夹(打开图库)",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
        {
            return;
        }

        Vm.SaveAppSettings();
        await Vm.OpenLibraryAsync(folders[0].Path.LocalPath);
        Close();
    }

    private void OnNewClicked(object? sender, RoutedEventArgs e)
    {
        LauncherPane.IsVisible = false;
        WizardPane.IsVisible = true;
    }

    private void OnWizardBackClicked(object? sender, RoutedEventArgs e)
    {
        WizardPane.IsVisible = false;
        LauncherPane.IsVisible = true;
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
        HighlightProfile(Vm.ThumbProfileIndex);
    }

    private void HighlightProfile(int index)
    {
        ProfileSpace.Variant = index == 0 ? TKCode.Arc.ButtonVariant.Primary : TKCode.Arc.ButtonVariant.Ghost;
        ProfileBalanced.Variant = index == 1 ? TKCode.Arc.ButtonVariant.Primary : TKCode.Arc.ButtonVariant.Ghost;
        ProfileBig.Variant = index == 2 ? TKCode.Arc.ButtonVariant.Primary : TKCode.Arc.ButtonVariant.Ghost;
    }

    private async void OnCreateClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择位置并创建(新图库放这里)",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
        {
            return;
        }

        var path = folders[0].Path.LocalPath;
        Directory.CreateDirectory(path);
        Vm.SaveAppSettings();
        await Vm.OpenLibraryAsync(path);
        Close();
    }
}
