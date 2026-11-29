using System.ComponentModel;
using Avalonia;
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

    /// <summary>本地模型开关的程序化回显标记:真事件由用户点击触发,回显事件忽略。</summary>
    private bool _localLlmEcho;
    private bool _localLlmSubscribed;
    private bool _mcpEcho;
    private bool _mcpSubscribed;

    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HighlightProfile();
        // arc:Checkbox 不暴露 Checked/Unchecked 事件,用 IsChecked 属性变化当开关信号。
        LocalLlmToggle.PropertyChanged += OnLocalLlmTogglePropertyChanged;
        McpToggle.PropertyChanged += OnMcpToggleChanged;
        McpConfirmToggle.PropertyChanged += OnMcpConfirmToggleChanged;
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
        UpdateLocalLlmUi();
    }

    // —— 本地语言模型(Ollama + Qwen) ——

    /// <summary>开关点击:与运行时状态不一致才是用户操作,程序化回显只消费标记。</summary>
    private void OnLocalLlmTogglePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name is not nameof(Avalonia.Controls.CheckBox.IsChecked))
        {
            return;
        }

        if (_localLlmEcho)
        {
            _localLlmEcho = false;
            return;
        }

        _ = Vm?.LocalLlm.ToggleCommand.ExecuteAsync(null);
    }

    /// <summary>档位芯片:Tag 是清单里的模型 id;未装时运行时会自动补装。</summary>
    private void OnLocalLlmTierClicked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not Avalonia.Controls.Button button || button.Tag is not string id)
        {
            return;
        }

        _ = Vm.LocalLlm.SelectTierAsync(id);
    }

    private void OnLocalLlmStartClicked(object? sender, RoutedEventArgs e) =>
        _ = Vm?.LocalLlm.StartServerCommand.ExecuteAsync(null);

    private void OnLocalLlmLinkClicked(object? sender, RoutedEventArgs e) =>
        Vm?.LocalLlm.LinkAssistantCommand.Execute(null);

    private void OnLocalLlmDeleteClicked(object? sender, RoutedEventArgs e) =>
        _ = Vm?.LocalLlm.DeleteCommand.ExecuteAsync(null);

    // —— MCP 服务 ——

    private void OnMcpApplyClicked(object? sender, RoutedEventArgs e) =>
        _ = Vm?.Mcp.ApplyCommand.ExecuteAsync(null);

    private void OnMcpRegenerateClicked(object? sender, RoutedEventArgs e) =>
        Vm?.Mcp.RegenerateTokenCommand.Execute(null);

    private void OnMcpTestClicked(object? sender, RoutedEventArgs e) =>
        _ = Vm?.Mcp.TestConnectionCommand.ExecuteAsync(null);

    private async void OnMcpCopyHttpClicked(object? sender, RoutedEventArgs e) =>
        await CopyToClipboardAsync(Vm?.Mcp.ClientConfigHttp, "HTTP 配置");

    private async void OnMcpCopyStdioClicked(object? sender, RoutedEventArgs e) =>
        await CopyToClipboardAsync(Vm?.Mcp.ClientConfigStdio, "stdio 配置");

    /// <summary>复制文本到剪贴板并回状态行(Avalonia 12 DataTransfer 模型);失败不炸界面。</summary>
    private async Task CopyToClipboardAsync(string? text, string label)
    {
        if (string.IsNullOrEmpty(text) || TopLevel.GetTopLevel(this) is not { } topLevel
            || topLevel.Clipboard is not { } clipboard)
        {
            return;
        }

        try
        {
            var transfer = new Avalonia.Input.DataTransfer();
            var entry = new Avalonia.Input.DataTransferItem();
            entry.SetText(text);
            transfer.Add(entry);
            await clipboard.SetDataAsync(transfer);
            if (Vm is not null)
            {
                Vm.StatusLine = $"已复制 MCP {label}。";
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            // 剪贴板不可用:静默,状态行不打扰。
        }
    }

    /// <summary>MCP 卡片:把 VM 状态刷到控件(开关回显用标记防循环)。</summary>
    private void UpdateMcpUi()
    {
        if (Vm?.Mcp is not { } mcp)
        {
            return;
        }

        McpStatus.Text = mcp.StatusText;
        McpHint.Text = mcp.Hint;
        if (McpToggle.IsChecked != mcp.Enabled)
        {
            _mcpEcho = true;
            McpToggle.IsChecked = mcp.Enabled;
        }

        if (McpConfirmToggle.IsChecked != mcp.RequireConfirmation)
        {
            _mcpEcho = true;
            McpConfirmToggle.IsChecked = mcp.RequireConfirmation;
        }
    }

    private void OnMcpToggleChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_mcpEcho)
        {
            _mcpEcho = false;
            return;
        }

        if (Vm is { } vm && sender is Avalonia.Controls.CheckBox toggle)
        {
            vm.Mcp.Enabled = toggle.IsChecked == true;
        }
    }

    private void OnMcpConfirmToggleChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_mcpEcho)
        {
            _mcpEcho = false;
            return;
        }

        if (Vm is { } vm && sender is Avalonia.Controls.CheckBox toggle)
        {
            vm.Mcp.RequireConfirmation = toggle.IsChecked == true;
        }
    }

    /// <summary>把 ViewModel 的可见状态刷到控件(阶段行 / 进度条 / 环境行 / 说明行)。</summary>
    private void UpdateLocalLlmUi()
    {
        if (Vm?.LocalLlm is not { } llm)
        {
            return;
        }

        LocalLlmStage.Text = llm.StageText;
        LocalLlmEnvironment.Text = llm.EnvironmentLine;
        LocalLlmTierDetail.Text = llm.TierDetail;
        LocalLlmHint.Text = llm.Hint;
        LocalLlmProgress.IsVisible = llm.ShowProgress;
        LocalLlmProgress.Value = llm.ProgressPercent;
        LocalLlmDelete.Content = llm.DeleteLabel;
        if (LocalLlmToggle.IsChecked != llm.Enabled)
        {
            _localLlmEcho = true;
            LocalLlmToggle.IsChecked = llm.Enabled;
        }
    }

    private void OnLocalLlmPropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateLocalLlmUi();

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RefreshModelStatus();
        RefreshOcrModelStatus();
        RefreshFaceModelStatus();
        UpdateAiChips();
        if (Vm is { } vm)
        {
            if (!_localLlmSubscribed)
            {
                vm.LocalLlm.PropertyChanged += OnLocalLlmPropertyChanged;
                _localLlmSubscribed = true;
                // 进设置页顺手探测一次环境(拉起服务 / 重建参数都走这里)。
                _ = vm.LocalLlm.RefreshAsync();
            }

            if (!_mcpSubscribed)
            {
                vm.Mcp.PropertyChanged += OnMcpPropertyChanged;
                _mcpSubscribed = true;
            }
        }

        UpdateLocalLlmUi();
        UpdateMcpUi();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Vm is { } vm)
        {
            if (_localLlmSubscribed)
            {
                vm.LocalLlm.PropertyChanged -= OnLocalLlmPropertyChanged;
                _localLlmSubscribed = false;
            }

            if (_mcpSubscribed)
            {
                vm.Mcp.PropertyChanged -= OnMcpPropertyChanged;
                _mcpSubscribed = false;
            }
        }
    }

    /// <summary>MCP VM 任何属性变化都重刷卡片(状态/提示/开关回显)。</summary>
    private void OnMcpPropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateMcpUi();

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
