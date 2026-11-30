using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CView.Shell.ViewModels;
using TKCode.Arc;
using Lang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Shell.Views;

/// <summary>
/// 设置页共享核心:外观 / AI 助手 / 本地语言模型 / MCP 服务。
/// 产品设置视图(图库/影视/音乐)把自家分区拼在这块前后,保存各接产品 SaveAppSettings。
/// </summary>
public partial class SettingsCoreView : UserControl
{
    private ShellViewModel? Vm => DataContext as ShellViewModel;

    /// <summary>本地模型开关的程序化回显标记:真事件由用户点击触发,回显事件忽略。</summary>
    private bool _localLlmEcho;
    private bool _localLlmSubscribed;
    private bool _mcpEcho;
    private bool _mcpSubscribed;

    public SettingsCoreView()
    {
        InitializeComponent();
        // arc:Checkbox 不暴露 Checked/Unchecked 事件,用 IsChecked 属性变化当开关信号。
        LocalLlmToggle.PropertyChanged += OnLocalLlmTogglePropertyChanged;
        McpToggle.PropertyChanged += OnMcpToggleChanged;
        McpConfirmToggle.PropertyChanged += OnMcpConfirmToggleChanged;
    }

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
            ? Tr.R(Lang.Settings.PresetOllamaHint)
            : Tr.R(Lang.Settings.PresetHint);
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

    /// <summary>工具档芯片:fast / standard / deep。</summary>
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
        await CopyToClipboardAsync(Vm?.Mcp.ClientConfigHttp, Tr.R(Lang.Settings.CopyHttpLabel));

    private async void OnMcpCopyStdioClicked(object? sender, RoutedEventArgs e) =>
        await CopyToClipboardAsync(Vm?.Mcp.ClientConfigStdio, Tr.R(Lang.Settings.CopyStdioLabel));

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
                Vm.StatusLine = Tr.F(Lang.Settings.McpCopied, label);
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

        MarkChip(AiApprovalEach, "each", Vm.AiApprovalMode, Tr.R(Lang.Settings.ApprovalEach));
        MarkChip(AiApprovalHighRisk, "highrisk", Vm.AiApprovalMode, Tr.R(Lang.Settings.ApprovalHighRisk));
        MarkChip(AiApprovalAuto, "auto", Vm.AiApprovalMode, Tr.R(Lang.Settings.ApprovalAuto));
        MarkChip(AiToolFast, "fast", Vm.AiToolMode, Tr.R(Lang.Settings.ToolTierFast));
        MarkChip(AiToolStandard, "standard", Vm.AiToolMode, Tr.R(Lang.Settings.ToolTierStandard));
        MarkChip(AiToolDeep, "deep", Vm.AiToolMode, Tr.R(Lang.Settings.ToolTierDeep));
    }

    private static void MarkChip(Avalonia.Controls.Button button, string tag, string mode, string label) =>
        button.Content = tag == mode ? "▸ " + label : label;
}
