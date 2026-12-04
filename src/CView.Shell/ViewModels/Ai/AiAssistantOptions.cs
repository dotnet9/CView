using CView.Content.Ai;
using CView.Shell.ViewModels.Ai.Presenting;

namespace CView.Shell.ViewModels.Ai;

/// <summary>
/// 助手的产品化选项(都可缺省):模型客户端(测试注入脚本化应答)、模块的工具解说员与结果讲解员、开场白。
/// </summary>
public sealed record AiAssistantOptions
{
    /// <summary>模型客户端;缺省真连网。</summary>
    public LlmClient? Client { get; init; }

    /// <summary>各模块的工具解说员(审批卡上的调用说明由他们给)。</summary>
    public IReadOnlyList<IAiToolPresenter> Presenters { get; init; } = [];

    /// <summary>各模块的结果讲解员(只读工具的返回讲成结果卡,画在回复气泡里);没有就永远不出卡。</summary>
    public IReadOnlyList<IAiResultPresenter> ResultPresenters { get; init; } = [];

    /// <summary>开场白(没有往来时对话流里的第一条);缺省是通用欢迎语。每次显示现取,切语言即换。</summary>
    public Func<string>? WelcomeText { get; init; }
}
