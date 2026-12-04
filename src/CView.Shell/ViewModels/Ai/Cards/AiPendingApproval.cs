using CView.Content.Ai;
using CView.Infrastructure.Intelligence;
using CView.Shell.ViewModels.Ai.Presenting;

namespace CView.Shell.ViewModels.Ai.Cards;

/// <summary>
/// 挂起的待审批批:模型(或用户从结果卡的动作键上)发起的写操作,批准后整批执行;对话流里对应一张审批卡
/// (措辞见 <see cref="AiApprovalCard" />)。
/// </summary>
public sealed class AiPendingApproval
{
    private AiPendingApproval(IReadOnlyList<(AiToolCall Call, AiToolRisk Risk)> pending,
        AiChatItemViewModel card, bool fromResultCard)
    {
        Calls = pending.Select(p => p.Call).ToList();
        Card = card;
        FromResultCard = fromResultCard;
    }

    /// <summary>为一批写操作挂起审批:建卡并记下这批调用。<paramref name="note" /> 只对单条调用生效(模块讲好的说明句)。</summary>
    public static AiPendingApproval For(IReadOnlyList<(AiToolCall Call, AiToolRisk Risk)> pending,
        string approvalMode, AiToolPresenters presenters, bool fromResultCard = false, string? note = null) =>
        new(pending, AiApprovalCard.Create(pending, approvalMode, presenters, note), fromResultCard);

    /// <summary>批准后要执行的调用(按模型给出的顺序)。</summary>
    public IReadOnlyList<AiToolCall> Calls { get; }

    public AiChatItemViewModel Card { get; }

    /// <summary>是用户从结果卡的动作键上点出来的(不是模型的回合):执行完不回喂模型、也不续跑对话循环。</summary>
    public bool FromResultCard { get; }

    /// <summary>定案(批准或拒绝):卡上记下结果,动作键收起。</summary>
    public void Resolve(string state) => Card.Resolve(state);
}
