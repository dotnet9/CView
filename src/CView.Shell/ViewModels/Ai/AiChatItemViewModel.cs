using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Lang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Shell.ViewModels.Ai;

/// <summary>对话流里的一条展示项。</summary>
public partial class AiChatItemViewModel : ObservableObject
{
    /// <summary>user / assistant / toolcall / toolresult / approval / question / error。</summary>
    public AiChatItemViewModel(string kind, string text)
    {
        Kind = kind;
        Text = text;
    }

    public string Kind { get; }

    /// <summary>问卡(ask_user)的候选选项;点选即回答。</summary>
    public ObservableCollection<string> Options { get; } = new();

    /// <summary>问卡:有正文 + 选项才渲染选项区。</summary>
    public bool IsQuestion => Kind == "question";

    public bool HasOptions => IsQuestion && Options.Count > 0;

    /// <summary>主体文本(回复内容 / 工具结果摘要 / 错误信息;流式增量由宿主 VM 回写)。</summary>
    [ObservableProperty]
    public partial string Text { get; internal set; }

    public string? ToolName { get; init; }

    public string? ArgsPreview { get; init; }

    /// <summary>审批卡片:等待用户批准 / 已批准 / 已拒绝。</summary>
    [ObservableProperty]
    public partial string? ApprovalState { get; private set; }

    /// <summary>回复项:执行轨迹行(每次工具调用一条短摘要),随折叠卡展示。</summary>
    public IReadOnlyList<string> ToolLines { get; init; } = [];

    /// <summary>回复项:工具调用步数。</summary>
    public int Steps { get; init; }

    /// <summary>回复项:本轮耗时(秒)。</summary>
    public double Seconds { get; init; }

    /// <summary>回复项:元信息行(耗时 + 步数;user/error 无)。</summary>
    public string MetaLine => Kind == "assistant" && Steps > 0
        ? Tr.F(Lang.Ai.MetaSteps, Seconds, Steps)
        : string.Empty;

    /// <summary>回复项:执行轨迹折叠卡标题(步数;user/error 无)。</summary>
    public string TraceHeader => HasTrajectory
        ? Tr.F(Lang.Ai.TraceHeader, Steps)
        : string.Empty;

    /// <summary>回复项:有执行轨迹才渲染折叠卡。</summary>
    public bool HasTrajectory => ToolLines.Count > 0;

    public bool IsApproval => Kind == "approval";

    public bool ShowArgs => ToolName is not null;

    /// <summary>正文非空才渲染文本块(工具调用行没有正文)。</summary>
    public bool HasText => Text.Length > 0;

    /// <summary>助手项:正文走 Markdown 渲染。</summary>
    public bool IsAssistant => Kind == "assistant";

    /// <summary>用户消息:右侧强调色气泡(与 CView 对齐)。</summary>
    public bool IsUser => Kind == "user";

    /// <summary>非用户项:左侧助手/动作/审批布局。</summary>
    public bool IsNotUser => Kind != "user";

    /// <summary>非助手项的普通文本块可见性(助手正文由 Markdown 块渲染)。</summary>
    public bool HasPlainText => HasText && !IsAssistant;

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

    /// <summary>流式活卡:正文随增量变化。</summary>
    public static AiChatItemViewModel Streaming() => new("assistant", string.Empty);

    /// <summary>助手回复项:正文 + 执行轨迹 + 耗时步数(效果界面对齐上游)。</summary>
    public static AiChatItemViewModel Assistant(string text,
        IReadOnlyList<string>? toolLines = null, int steps = 0, double seconds = 0) => new("assistant", text)
    {
        ToolLines = toolLines ?? [],
        Steps = steps,
        Seconds = seconds,
    };

    /// <summary>鼠标悬停:复制/编辑按钮只在悬停时显示。</summary>
    [ObservableProperty]
    public partial bool IsHovered { get; set; }

    /// <summary>最后一条助手回复:悬停时才显「重新生成」。</summary>
    [ObservableProperty]
    public partial bool IsLast { get; set; }
}
