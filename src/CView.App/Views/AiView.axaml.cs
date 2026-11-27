using System.Collections.Generic;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using CView.App.ViewModels;

namespace CView.App.Views;

/// <summary>AI 助手面板:对话流 + 输入;审批按钮在审批卡片内。</summary>
public partial class AiView : UserControl
{
    public AiView()
    {
        InitializeComponent();
    }

    /// <summary>复制该条正文原文(含 Markdown 标记)到剪贴板(Avalonia 12 DataTransfer 模型)。</summary>
    private async void OnCopyClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Avalonia.Controls.Button { DataContext: AiChatItemViewModel item }
            && TopLevel.GetTopLevel(this) is { } topLevel
            && topLevel.Clipboard is { } clipboard)
        {
            var transfer = new Avalonia.Input.DataTransfer();
            var entry = new Avalonia.Input.DataTransferItem();
            entry.SetText(item.Text);
            transfer.Add(entry);
            await clipboard.SetDataAsync(transfer);
        }
    }
}

/// <summary>角色行转换:用户/助手/工具调用/结果/审批/错误 → 中文标签。</summary>
public sealed class AiRoleConverter : IMultiValueConverter
{
    public static readonly AiRoleConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var kind = values.Count > 0 && values[0] is string k ? k : "assistant";
        var tool = values.Count > 1 && values[1] is string t ? t : null;
        return kind switch
        {
            "user" => "我",
            "toolcall" => $"🔧 调用 {tool}",
            "toolresult" => $"📋 {tool} 结果",
            "approval" => $"⏸ 待批准:{tool}",
            "error" => "⚠ 出错",
            _ => "助手",
        };
    }
}
