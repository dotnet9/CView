using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CView.Modules.Gallery.ViewModels;
using CView.Shell.ViewModels;
using TKCode.Arc;

using Lang = CView.Modules.Gallery.Localization.Language;
using Tr = CView.Shell.Localization.Tr;
namespace CView.Modules.Gallery.Views;

/// <summary>CViewer 设置页:图库入口、缩略图档位、端侧智能模型族、保险库备份(共享核心嵌底部)。</summary>
public partial class GallerySettingsView : UserControl
{
    private GalleryAppViewModel? Vm => DataContext as GalleryAppViewModel;

    public GallerySettingsView()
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

    private void OnRescanClicked(object? sender, RoutedEventArgs e) => _ = Vm?.RescanAsync();

    private async void OnImportModelClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.SettingsDialog.SigLipPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count == 0)
        {
            return;
        }

        var ok = Vm.ImportModelFromFolder(folders[0].Path.LocalPath);
        RefreshModelStatus();
        if (!ok)
        {
            Vm.StatusLine = Tr.R(Lang.SettingsDialog.SigLipImportFailed);
        }
    }

    private void OnAnalyzeClicked(object? sender, RoutedEventArgs e)
    {
        _ = Vm?.AnalyzeAssetsCommand.ExecuteAsync(null);
    }

    private void OnUninstallModelClicked(object? sender, RoutedEventArgs e)
    {
        Vm?.UninstallModel();
        RefreshModelStatus();
    }

    private async void OnImportOcrModelClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.SettingsDialog.OcrPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count == 0)
        {
            return;
        }

        var error = Vm.ImportOcrModelFromFolder(folders[0].Path.LocalPath);
        RefreshOcrModelStatus();
        if (error is not null)
        {
            Vm.StatusLine = Tr.F(Lang.SettingsDialog.OcrImportFailedFormat, error);
        }
    }

    private void OnOcrClicked(object? sender, RoutedEventArgs e) => _ = Vm?.OcrAssetsCommand.ExecuteAsync(null);

    private void OnBarcodeClicked(object? sender, RoutedEventArgs e) => _ = Vm?.ScanBarcodesCommand.ExecuteAsync(null);

    private async void OnYoloClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        if (!Vm.YoloModelInstalled)
        {
            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = Tr.R(Lang.SettingsDialog.YoloPickerTitle),
                AllowMultiple = false,
            });
            if (folders.Count == 0)
            {
                return;
            }

            var error = Vm.ImportYoloModelFromFolder(folders[0].Path.LocalPath);
            if (error is not null)
            {
                Vm.StatusLine = Tr.F(Lang.SettingsDialog.YoloImportFailedFormat, error);
                return;
            }
        }

        _ = Vm.ScanObjectsCommand.ExecuteAsync(null);
    }

    private void OnUninstallOcrModelClicked(object? sender, RoutedEventArgs e)
    {
        Vm?.UninstallOcrModel();
        RefreshOcrModelStatus();
    }

    private async void OnImportFaceModelClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.SettingsDialog.FacePickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count == 0)
        {
            return;
        }

        var error = Vm.ImportFaceModelFromFolder(folders[0].Path.LocalPath);
        RefreshFaceModelStatus();
        if (error is not null)
        {
            Vm.StatusLine = Tr.F(Lang.SettingsDialog.FaceImportFailedFormat, error);
        }
    }

    private void OnFaceClicked(object? sender, RoutedEventArgs e) => _ = Vm?.FaceAssetsCommand.ExecuteAsync(null);

    /// <summary>选目录做保险库增量备份;失败写状态行不炸界面。</summary>
    private async void OnVaultBackupClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.SettingsDialog.VaultBackupPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count == 0)
        {
            return;
        }

        try
        {
            await Vm.BackupVaultAsync(folders[0].Path.LocalPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Vm.StatusLine = Tr.F(Lang.SettingsDialog.VaultBackupFailedFormat, ex.Message);
        }
    }

    private async void OnVaultVerifyClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr.R(Lang.SettingsDialog.VaultVerifyPickerTitle),
            AllowMultiple = false,
        });
        if (folders.Count == 0)
        {
            return;
        }

        try
        {
            await Vm.VerifyVaultAsync(folders[0].Path.LocalPath);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Vm.StatusLine = Tr.F(Lang.SettingsDialog.VaultVerifyFailedFormat, ex.Message);
        }
    }

    private void OnUninstallFaceModelClicked(object? sender, RoutedEventArgs e)
    {
        Vm?.UninstallFaceModel();
        RefreshFaceModelStatus();
    }

    /// <summary>人脸模型状态行。</summary>
    private void RefreshFaceModelStatus()
    {
        if (Vm is null)
        {
            return;
        }

        FaceModelStatus.Text = Vm.FaceModelInstalled
            ? Tr.F(Lang.SettingsDialog.FaceInstalledFormat, Vm.FaceModelPath)
            : Tr.R(Lang.SettingsDialog.FaceMissing);
    }

    /// <summary>OCR 模型状态行。</summary>
    private void RefreshOcrModelStatus()
    {
        if (Vm is null)
        {
            return;
        }

        OcrModelStatus.Text = Vm.OcrModelInstalled
            ? Tr.F(Lang.SettingsDialog.OcrInstalledFormat, Vm.OcrModelPath)
            : Tr.R(Lang.SettingsDialog.OcrMissing);
    }

    /// <summary>模型状态行:已安装显示落位路径,未安装提示导入。</summary>
    private void RefreshModelStatus()
    {
        if (Vm is null)
        {
            return;
        }

        ModelStatus.Text = Vm.ModelInstalled
            ? Tr.F(Lang.SettingsDialog.ModelInstalledFormat, Vm.ModelPath)
            : Tr.R(Lang.SettingsDialog.ModelMissing);
    }

    private void OnWelcomeClicked(object? sender, RoutedEventArgs e) => Vm?.OpenWelcomeCommand.Execute(null);

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        HighlightProfile();
        RefreshModelStatus();
        RefreshOcrModelStatus();
        RefreshFaceModelStatus();
    }
}
