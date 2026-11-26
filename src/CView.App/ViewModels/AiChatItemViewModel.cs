using CommunityToolkit.Mvvm.ComponentModel;

namespace CView.App.ViewModels;

/// <summary>对话流里的一条展示项。</summary>
public partial class AiChatItemViewModel : ObservableObject
{
    /// <summary>user / assistant / toolcall / toolresult / approval / error。</summary>
    public AiChatItemViewModel(string kind, string text)
    {
        Kind = kind;
        Text = text;
    }

    public string Kind { get; }

    /// <summary>主体文本(回复内容 / 工具结果摘要 / 错误信息)。</summary>
    [ObservableProperty]
    public partial string Text { get; private set; }

    public string? ToolName { get; init; }

    public string? ArgsPreview { get; init; }

    /// <summary>审批卡片:等待用户批准 / 已批准 / 已拒绝。</summary>
    [ObservableProperty]
    public partial string? ApprovalState { get; private set; }

    public bool IsApproval => Kind == "approval";

    public bool ShowArgs => ToolName is not null;

    /// <summary>正文非空才渲染文本块(工具调用行没有正文)。</summary>
    public bool HasText => Text.Length > 0;

    partial void OnTextChanged(string value) => OnPropertyChanged(nameof(HasText));

    public void Resolve(string state, string? note = null)
    {
        ApprovalState = state;
        if (note is not null)
        {
            Text = note;
        }

        OnPropertyChanged(nameof(IsApproval));
    }

    public static AiChatItemViewModel User(string text) => new("user", text);

    public static AiChatItemViewModel Assistant(string text) => new("assistant", text);
}
