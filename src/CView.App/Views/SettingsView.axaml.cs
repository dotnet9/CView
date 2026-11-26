using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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

    private async void OnImportModelClicked(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel || Vm is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择包含 SigLIP2 ONNX 的目录",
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
            Vm.StatusLine = "导入失败:目录里没有 .onnx 文件。";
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
            Title = "选择包含 PP-OCR det/rec ONNX 与字典的目录",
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
            Vm.StatusLine = $"OCR 导入失败:{error}";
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
                Title = "选择包含 YOLO 检测模型(yolov8n / yolo11n ONNX)的目录",
                AllowMultiple = false,
            });
            if (folders.Count == 0)
            {
                return;
            }

            var error = Vm.ImportYoloModelFromFolder(folders[0].Path.LocalPath);
            if (error is not null)
            {
                Vm.StatusLine = $"YOLO 模型导入失败:{error}";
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
            Title = "选择包含 YuNet(小)与 SFace(大)两个 ONNX 的目录",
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
            Vm.StatusLine = $"人脸模型导入失败:{error}";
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
            Title = "选择备份目标目录(照片原件按清单增量拷贝)",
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
            Vm.StatusLine = $"备份失败:{ex.Message}";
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
            Title = "选择要校验的备份目录",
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
            Vm.StatusLine = $"校验失败:{ex.Message}";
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
            ? $"人脸模型已安装:{Vm.FaceModelPath}"
            : "人脸模型未安装:准备 face_detection_yunet 与 face_recognition_sface 两个 ONNX(OpenCV Zoo 发布包)后导入。";
    }

    /// <summary>OCR 模型状态行。</summary>
    private void RefreshOcrModelStatus()
    {
        if (Vm is null)
        {
            return;
        }

        OcrModelStatus.Text = Vm.OcrModelInstalled
            ? $"OCR 模型已安装:{Vm.OcrModelPath}"
            : "OCR 模型未安装:准备 det/rec 两个 ONNX 与 ppocr_keys_v1.txt(RapidOCR 发布包)后导入。";
    }

    /// <summary>模型状态行:已安装显示落位路径,未安装提示导入。</summary>
    private void RefreshModelStatus()
    {
        if (Vm is null)
        {
            return;
        }

        ModelStatus.Text = Vm.ModelInstalled
            ? $"模型已安装:{Vm.ModelPath}"
            : "模型未安装:准备 SigLIP2 ONNX(约 92MB 图像编码器)后导入。";
    }

    private void OnWelcomeClicked(object? sender, RoutedEventArgs e) => Vm?.OpenWelcomeCommand.Execute(null);

    /// <summary>AI 预设一键填地址与模型名;Key 需要自己填(Ollama 免 Key)。</summary>
    private void OnAiPresetClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not Avalonia.Controls.Button button || button.Tag is not string preset)
        {
            return;
        }

        (Vm.AiBaseUrl, Vm.AiModel) = preset switch
        {
            "deepseek" => ("https://api.deepseek.com", "deepseek-chat"),
            "kimi" => ("https://api.moonshot.cn/v1", "moonshot-v1-8k"),
            "glm" => ("https://open.bigmodel.cn/api/paas/v4", "glm-4-flash"),
            _ => ("http://localhost:11434/v1", string.Empty),
        };
        Vm.StatusLine = preset == "ollama"
            ? "已填 Ollama 地址;模型名填你本地已拉取的(如 qwen2.5:7b)。"
            : "已填预设地址与模型名;再填 API Key 并点保存。";
    }

    /// <summary>写操作审批档芯片:each 逐项 / highrisk 仅高危 / auto 自动。</summary>
    private void OnAiApprovalClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not Avalonia.Controls.Button button || button.Tag is not string mode)
        {
            return;
        }

        Vm.AiApprovalMode = mode;
        UpdateAiChips();
    }

    /// <summary>工具档芯片:fast 24 / standard 40 / deep 73。</summary>
    private void OnAiToolModeClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not Avalonia.Controls.Button button || button.Tag is not string mode)
        {
            return;
        }

        Vm.AiToolMode = mode;
        UpdateAiChips();
    }

    private void OnSaveClicked(object? sender, RoutedEventArgs e)
    {
        Vm?.SaveAppSettings();
        HighlightProfile();
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RefreshModelStatus();
        RefreshOcrModelStatus();
        RefreshFaceModelStatus();
        UpdateAiChips();
    }

    /// <summary>激活档位加 ▸ 前缀;两排芯片一起刷。</summary>
    private void UpdateAiChips()
    {
        if (Vm is null)
        {
            return;
        }

        MarkChip(AiApprovalEach, "each", Vm.AiApprovalMode, "逐项审批");
        MarkChip(AiApprovalHighRisk, "highrisk", Vm.AiApprovalMode, "仅高危审批");
        MarkChip(AiApprovalAuto, "auto", Vm.AiApprovalMode, "自动执行");
        MarkChip(AiToolFast, "fast", Vm.AiToolMode, "快速 24");
        MarkChip(AiToolStandard, "standard", Vm.AiToolMode, "标准 40");
        MarkChip(AiToolDeep, "deep", Vm.AiToolMode, "深度 73");
    }

    private static void MarkChip(Avalonia.Controls.Button button, string tag, string mode, string label) =>
        button.Content = tag == mode ? "▸ " + label : label;
}
