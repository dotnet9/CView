using System.Collections.ObjectModel;
using System.Text.Json;
using CView.Content.Ai;
using CView.Infrastructure.Cinema;
using CView.Infrastructure.Intelligence;
using CView.Infrastructure.Data;
using CView.Infrastructure.Platform;
using CView.Infrastructure.TV;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lang = CView.Shell.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Shell.ViewModels;

/// <summary>
/// AI 助手面板:OpenAI 兼容协议(DeepSeek/Kimi/GLM/Ollama 一套),工具调用代理循环,
/// 73 件工具按三档模式(快速 24/标准 40/深度 73)发给模型,写操作按审批档
/// (逐项/仅高危/自动)决定是否先问用户;执行轨迹(每次调用与结果)全量落在对话流里,结果即事实。
/// </summary>
public partial class AiViewModel : ObservableObject
{
    /// <summary>基础工具规则(角色提示词之后拼接)。</summary>
    private const string ToolRulesPrompt =
        "回答用中文,简洁。工具返回的 JSON 是唯一事实来源:只报告工具实际返回的结果,绝不虚构执行结果;" +
        "写操作的工具调用会按审批档先经过用户批准。路径用返回值里的 file/id 字段。" +
        "信息不足时用 ask_user 带选项追问,不要瞎猜。";

    private readonly AiTools _tools;
    private readonly SettingsStore _settings;
    private readonly IReadOnlySet<AiToolModule>? _modules;

    /// <summary>运行时能力边界:设置页模块开关的即时交集(空 = 不再收窄)。</summary>
    private IReadOnlySet<AiToolModule>? _runtimeModules;

    /// <summary>控制工具:任何模块集下都保留(过滤豁免)。</summary>
    public const string AskUserTool = "ask_user";

    /// <summary>ask_user 挂起:等用户点选项或自由输入,TCS 结果即工具回执。</summary>
    private TaskCompletionSource<string>? _pendingAsk;
    private AiChatItemViewModel? _pendingAskCard;
    private AiToolCall? _pendingAskCall;

    /// <summary>输入历史(最多 50 条,↑↓ 翻查)。</summary>
    private readonly List<string> _inputHistory = [];
    private int _historyIndex = -1;
    private string _draftBeforeBrowsing = string.Empty;

    /// <summary>生成循环的取消源(停止生成)。</summary>
    private CancellationTokenSource? _loopCts;

    /// <summary>模块中文名(欢迎语与提示词拼装)。</summary>
    private static readonly IReadOnlyDictionary<AiToolModule, string> ModuleNames =
        new Dictionary<AiToolModule, string>
        {
            [AiToolModule.Gallery] = "图库",
            [AiToolModule.Cinema] = "影院",
            [AiToolModule.Resource] = "网络资源",
            [AiToolModule.Tv] = "电视",
            [AiToolModule.NetCinema] = "网络影院",
            [AiToolModule.Music] = "音乐",
        };
    private readonly LlmClient _client = new();
    private readonly List<AiMessage> _history;

    /// <summary>挂起的待审批工具调用批(批准后整批执行)。</summary>
    private List<AiToolCall>? _pendingCalls;
    private AiChatItemViewModel? _pendingCard;

    public AiViewModel(AiTools tools, SettingsStore settings,
        IReadOnlySet<AiToolModule>? modules = null,
        IReadOnlyList<WelcomeCaseViewModel>? welcomeCases = null)
    {
        _tools = tools;
        _settings = settings;
        _modules = modules;
        _welcomeCases = welcomeCases;
        _history = [AiMessage.System(CurrentSystemPrompt())];
        Messages.Add(new AiChatItemViewModel("assistant",
            Tr.F(Lang.Ai.Welcome, tools.Specs.Count)));
        // 欢迎页显隐与编辑可用性跟随消息集合变化(种子/清空/重生成都走这里)。
        Messages.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ShowWelcome));
            OnPropertyChanged(nameof(CanEdit));
        };
    }

    public ObservableCollection<AiChatItemViewModel> Messages { get; } = new();

    /// <summary>回复正文追加(流式)时触发,视图据此滚到底。</summary>
    public event EventHandler? ChatAppended;

    /// <summary>跟进建议 chips(每轮回复后刷新;点按即发送)。</summary>
    public ObservableCollection<string> Suggestions { get; } = new();

    public bool HasSuggestions => Suggestions.Count > 0;

    /// <summary>欢迎页:对话还没有真实往来(只有开场白)时展示案例卡。</summary>
    public bool ShowWelcome => Messages.Count <= 1;

    /// <summary>有没有可编辑的最后一条用户消息。</summary>
    public bool CanEdit => Messages.Any(m => m.Kind == "user");

    [ObservableProperty]
    public partial string Input { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusLine { get; set; } = Tr.R(Lang.Ai.Ready);

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [RelayCommand]
    private async Task SendAsync() => await SendTextAsync(Input);

    /// <summary>建议 chips 点按:直接以该文案发送。</summary>
    [RelayCommand]
    private async Task SendSuggestionAsync(string? text) => await SendTextAsync(text ?? string.Empty);

    private async Task SendTextAsync(string raw)
    {
        var text = raw.Trim();
        if (text.Length == 0)
        {
            return;
        }

        // ask_user 挂起:自由输入即回答(不需要暂停等待别的动作)。
        if (_pendingAsk is not null)
        {
            Input = string.Empty;
            await AnswerAskAsync(text);
            return;
        }

        if (IsBusy || _pendingCalls is not null)
        {
            StatusLine = IsBusy ? Tr.R(Lang.Ai.BusyCanStop) : Tr.R(Lang.Ai.WaitingApproval);
            return;
        }

        _historyIndex = -1;
        _draftBeforeBrowsing = string.Empty;
        _inputHistory.Add(text);
        if (_inputHistory.Count > 50)
        {
            _inputHistory.RemoveAt(0);
        }

        Input = string.Empty;
        Suggestions.Clear();
        OnPropertyChanged(nameof(HasSuggestions));
        OnPropertyChanged(nameof(ShowWelcome));
        Messages.Add(AiChatItemViewModel.User(text));
        _history.Add(AiMessage.User(text));
        await RunLoopAsync();
    }

    /// <summary>案例卡点按:把场景提示词填进输入框(用户可改后再发)。</summary>
    [RelayCommand]
    private void UseCase(string prompt) => Input = prompt;

    /// <summary>输入历史翻查:↑ 逐条向更早,↓ 回向更新;首次 ↑ 暂存当前草稿,手动改字退出翻查。</summary>
    public void BrowseInputHistory(int direction)
    {
        if (_inputHistory.Count == 0)
        {
            return;
        }

        if (_historyIndex < 0)
        {
            if (direction >= 0)
            {
                return;
            }

            _draftBeforeBrowsing = Input;
            _historyIndex = _inputHistory.Count - 1;
        }
        else
        {
            _historyIndex += direction;
            if (_historyIndex < 0)
            {
                _historyIndex = 0;
            }
            else if (_historyIndex >= _inputHistory.Count)
            {
                _historyIndex = -1;
                Input = _draftBeforeBrowsing;
                return;
            }
        }

        Input = _inputHistory[_historyIndex];
    }

    private readonly IReadOnlyList<WelcomeCaseViewModel>? _welcomeCases;

    /// <summary>欢迎页案例卡:产品配置优先(product.json 的 welcomeCases),缺省用内置通用集。</summary>
    public IReadOnlyList<WelcomeCaseViewModel> WelcomeCases => _welcomeCases ?? DefaultWelcomeCases;

    private static IReadOnlyList<WelcomeCaseViewModel> DefaultWelcomeCases { get; } =
    [
        new(Tr.R(Lang.Ai.CaseNewTitle), Tr.R(Lang.Ai.CaseNewDetail), Tr.R(Lang.Ai.CaseNewPrompt)),
        new(Tr.R(Lang.Ai.CaseCheckupTitle), Tr.R(Lang.Ai.CaseCheckupDetail), Tr.R(Lang.Ai.CaseCheckupPrompt)),
        new(Tr.R(Lang.Ai.CaseOrganizeTitle), Tr.R(Lang.Ai.CaseOrganizeDetail), Tr.R(Lang.Ai.CaseOrganizePrompt)),
        new(Tr.R(Lang.Ai.CaseTonightTitle), Tr.R(Lang.Ai.CaseTonightDetail), Tr.R(Lang.Ai.CaseTonightPrompt)),
        new(Tr.R(Lang.Ai.CaseSearchTitle), Tr.R(Lang.Ai.CaseSearchDetail), Tr.R(Lang.Ai.CaseSearchPrompt)),
        new(Tr.R(Lang.Ai.CaseCleanupTitle), Tr.R(Lang.Ai.CaseCleanupDetail), Tr.R(Lang.Ai.CaseCleanupPrompt)),
    ];

    /// <summary>语言切换:欢迎案例卡切到对应语言文案。</summary>
    public void WelcomeCasesApplyLanguage(bool isChinese)
    {
        foreach (var welcomeCase in WelcomeCases)
        {
            welcomeCase.ApplyLanguage(isChinese);
        }
    }

    /// <summary>编辑最后一条用户消息:截断该轮(历史与对话流同步),文本回填输入框。</summary>
    [RelayCommand]
    private void EditLastUser()
    {
        if (IsBusy || _pendingCalls is not null)
        {
            return;
        }

        var cut = _history.FindLastIndex(m => m.Role == "user");
        if (cut < 0)
        {
            return;
        }

        var text = _history[cut].Content ?? string.Empty;
        _history.RemoveRange(cut, _history.Count - cut);
        var lastUserCard = -1;
        for (var i = Messages.Count - 1; i >= 0; i--)
        {
            if (Messages[i].Kind == "user")
            {
                lastUserCard = i;
                break;
            }
        }

        if (lastUserCard >= 0)
        {
            for (var i = Messages.Count - 1; i >= lastUserCard; i--)
            {
                Messages.RemoveAt(i);
            }
        }

        Input = text;
        OnPropertyChanged(nameof(ShowWelcome));
        OnPropertyChanged(nameof(CanEdit));
        StatusLine = Tr.R(Lang.Ai.EditedReloaded);
    }

    /// <summary>最新一条助手项标记 IsLast(悬停显示「重新生成」)。</summary>
    private void MarkLastAssistant()
    {
        var marked = false;
        for (var i = Messages.Count - 1; i >= 0; i--)
        {
            if (Messages[i].Kind != "assistant")
            {
                continue;
            }

            Messages[i].IsLast = !marked;
            if (marked)
            {
                Messages[i].IsLast = false;
            }
            else
            {
                marked = true;
            }
        }
    }

    /// <summary>重新生成:回滚到最后一条用户消息(历史与对话流同步截断)后重跑。</summary>
    [RelayCommand]
    private async Task RegenerateAsync()
    {
        if (IsBusy || _pendingCalls is not null)
        {
            return;
        }

        var cut = _history.FindLastIndex(m => m.Role == "user");
        if (cut < 0)
        {
            return;
        }

        _history.RemoveRange(cut + 1, _history.Count - cut - 1);
        var lastUserCard = -1;
        for (var i = Messages.Count - 1; i >= 0; i--)
        {
            if (Messages[i].Kind == "user")
            {
                lastUserCard = i;
                break;
            }
        }

        if (lastUserCard >= 0)
        {
            for (var i = Messages.Count - 1; i > lastUserCard; i--)
            {
                Messages.RemoveAt(i);
            }
        }

        Suggestions.Clear();
        OnPropertyChanged(nameof(HasSuggestions));
        await RunLoopAsync();
    }

    /// <summary>有效模块集 = 产品静态集 ∩ 运行时开关集(ask_user 恒可用,不走模块)。</summary>
    private IReadOnlySet<AiToolModule>? EffectiveModules()
    {
        if (_modules is null)
        {
            return _runtimeModules;
        }

        if (_runtimeModules is null)
        {
            return _modules;
        }

        var both = new HashSet<AiToolModule>(_modules);
        both.IntersectWith(_runtimeModules);
        return both;
    }

    /// <summary>系统提示词组装:角色提示词(设置,≤800)在前,身份+能力边界+工具规则在后。</summary>
    /// <summary>当前系统提示词(检查与诊断可读)。</summary>
    public string CurrentSystemPrompt()
    {
        var app = _settings.Load();
        var role = app.AiRolePrompt?.Trim();
        var modules = EffectiveModules();
        var coverage = modules is null || modules.Count == 0
            ? string.Empty
            : "你是" + modules.Select(m => ModuleNames.GetValueOrDefault(m, m.ToString()))
                .Aggregate((a, b) => $"{a}/{b}") + "模块的助手。";
        var boundary = modules is null
            ? string.Empty
            : $"工具只覆盖已开启模块:{modules.Select(m => ModuleNames.GetValueOrDefault(m, m.ToString()))
                .Aggregate((a, b) => $"{a}/{b}")};未开启模块的工具调用会被拒绝,不要尝试。";
        return (string.IsNullOrEmpty(role) ? string.Empty : role + "\n")
            + coverage
            + (boundary.Length == 0 ? string.Empty : boundary)
            + ToolRulesPrompt;
    }

    /// <summary>Shell 推送运行时模块开关交集(设置页开关变化即生效)。</summary>
    public void ApplyRuntimeModules(IReadOnlySet<AiToolModule>? runtime)
    {
        _runtimeModules = runtime;
        _history[0] = AiMessage.System(CurrentSystemPrompt());
    }

    /// <summary>候选工具(能力边界 + 档位过滤;ask_user 恒在;检查台直接断言这条链)。</summary>
    public IReadOnlyList<AiToolSpec> CandidateSpecs(string toolMode, IReadOnlySet<AiToolModule>? effective)
    {
        var set = effective ?? EffectiveModules();
        return _tools.Specs
            .Where(s => s.Def.Name == AskUserTool
                || set is null || set.Contains(s.Module))
            .Where(s => AiPolicy.InCandidates(s, toolMode))
            .ToList();
    }

    /// <summary>代理循环:调模型 → 有工具调用就执行并回喂,直到给出文本回复或轮数用尽。</summary>
    private async Task RunLoopAsync()
    {
        _loopCts?.Dispose();
        _loopCts = new CancellationTokenSource();
        IsBusy = true;
        OnPropertyChanged(nameof(CanStop));
        try
        {
            var app = _settings.Load();
            var baseUrl = app.AiBaseUrl?.Trim();
            var apiKey = app.AiApiKey?.Trim() ?? string.Empty;
            var model = app.AiModel?.Trim();
            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(model))
            {
                AddAssistant(Tr.R(Lang.Ai.NotConfigured));
                return;
            }

            var toolMode = AiPolicy.NormalizeToolMode(app.AiToolMode);
            var approvalMode = AiPolicy.NormalizeApprovalMode(app.AiApprovalMode, app.AiAutoApprove);
            var maxRounds = AiPolicy.MaxRounds(toolMode);
            var effective = EffectiveModules();
            _history[0] = AiMessage.System(CurrentSystemPrompt());
            var specs = CandidateSpecs(toolMode, effective).ToList();
            var toolDefs = specs.Select(s => s.Def).ToList();
            var turnStart = Messages.Count;
            var toolLines = new List<string>();
            var steps = 0;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            for (var round = 0; round < maxRounds; round++)
            {
                StatusLine = Tr.F(Lang.Ai.ThinkingRounds, round + 1, maxRounds);
                // 流式:内容增量实时打进一张活卡;有工具调用时活卡撤掉走原路径。
                var liveCard = (AiChatItemViewModel?)null;
                var result = await _client.ChatStreamAsync(baseUrl, apiKey, model, _history, toolDefs,
                    cancellationToken: _loopCts!.Token,
                    onDelta: accumulated =>
                    {
                        if (liveCard is null)
                        {
                            liveCard = AiChatItemViewModel.Streaming();
                            Messages.Insert(turnStart, liveCard);
                        }

                        liveCard.Text = accumulated;
                        ChatAppended?.Invoke(this, EventArgs.Empty);
                    });

                if (!result.HasToolCalls)
                {
                    CollapseTurn(turnStart);
                    var reply = string.IsNullOrWhiteSpace(result.Content) ? Tr.R(Lang.Ai.NoModelContent) : result.Content;
                    var finalCard = AiChatItemViewModel.Assistant(
                        reply, toolLines, steps, stopwatch.Elapsed.TotalSeconds);
                    // 流式活卡原地替换成最终卡(否则活卡残留,一次回答上屏两次)。
                    if (liveCard is not null && Messages.IndexOf(liveCard) is >= 0 and var liveIdx)
                    {
                        Messages[liveIdx] = finalCard;
                    }
                    else
                    {
                        Messages.Insert(turnStart, finalCard);
                    }
                    MarkLastAssistant();
                    ExtractActionChoices(reply);
                    RefreshSuggestions();
                    StatusLine = Tr.R(Lang.Ai.Ready);
                    return;
                }

                liveCard?.Text = string.Empty;
                if (liveCard is not null && Messages.IndexOf(liveCard) is >= 0 and var liveIndex)
                {
                    Messages.RemoveAt(liveIndex);
                }

                // 模型要调工具:先补助手消息,再逐个执行或挂审批。
                _history.Add(AiMessage.AssistantWithCalls(result.ToolCalls));
                var pending = new List<(AiToolCall Call, AiToolRisk Risk)>();
                foreach (var call in result.ToolCalls)
                {
                    var spec = specs.FirstOrDefault(s => s.Def.Name == call.Name)
                        ?? _tools.Specs.FirstOrDefault(s => s.Def.Name == call.Name);
                    AddToolCall(call);

                    // ask_user:暂停循环,等用户点选项或自由输入再回执续跑。
                    if (call.Name == AskUserTool)
                    {
                        await PauseForAskAsync(call, toolLines);
                        return;
                    }

                    // 能力边界:模块被运行时关掉的工具直接拒绝并给开启路径。
                    if (spec is { } gated && effective is not null && !effective.Contains(gated.Module))
                    {
                        _history.Add(AiMessage.ToolResult(call.Id,
                            JsonSerializer.Serialize(new
                            {
                                ok = false,
                                error = $"该模块已在设置里放下,工具不可用;到设置页重新开启「{ModuleNames.GetValueOrDefault(gated.Module, gated.Module.ToString())}」后重试。",
                            })));
                        Messages.Add(new AiChatItemViewModel("toolresult",
                            Tr.R(Lang.Ai.GatedResult)) { ToolName = call.Name });
                        toolLines.Add(Tr.F(Lang.Ai.GatedTrace, call.Name));
                        continue;
                    }

                    if (spec is { } found
                        && AiPolicy.ShouldAsk(found.Kind, found.Risk, approvalMode))
                    {
                        pending.Add((call, found.Risk));
                    }
                    else
                    {
                        await ExecuteAndRecordAsync(call, toolLines);
                        steps++;
                    }
                }

                if (pending.Count > 0)
                {
                    // 有写操作等批准:挂起,循环交由批准/拒绝按钮续跑。
                    _pendingCalls = pending.Select(p => p.Call).ToList();
                    var risky = pending.Any(p => p.Risk == AiToolRisk.High);
                    _pendingCard = new AiChatItemViewModel("approval",
                        pending.Count == 1
                            ? Tr.F(Lang.Ai.ApproveOne, pending[0].Call.Name,
                                risky ? Tr.R(Lang.Ai.RiskHigh) : string.Empty)
                            : Tr.F(Lang.Ai.ApproveMany, pending.Count, pending[^1].Call.Name,
                                risky ? Tr.R(Lang.Ai.RiskHighSome) : string.Empty))
                    {
                        ToolName = pending[^1].Call.Name,
                        ArgsPreview = TruncateArgs(pending[^1].Call.ArgumentsJson),
                    };
                    _pendingCard.Resolve(Tr.R(Lang.Ai.PendingState));
                    Messages.Add(_pendingCard);
                    StatusLine = Tr.R(Lang.Ai.WaitingApprovalShort);
                    return;
                }

                // 全部免审批执行完,继续下一轮。
            }

            AddAssistant(Tr.R(Lang.Ai.MaxRounds));
            StatusLine = Tr.R(Lang.Ai.Ready);
        }
        catch (OperationCanceledException)
        {
            // 停止生成:半截回答已留在对话流,原提问放回输入框;历史保留截断文本保持上下文连贯。
            var lastUser = _history.FindLast(m => m.Role == "user");
            if (lastUser is not null)
            {
                Input = lastUser.Content ?? string.Empty;
            }

            var partial = Messages.LastOrDefault(m => m.Kind == "assistant" && m.HasText);
            if (partial is not null && !string.IsNullOrWhiteSpace(partial.Text))
            {
                _history.Add(AiMessage.Assistant(partial.Text));
            }

            StatusLine = Tr.R(Lang.Ai.StoppedKept);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
            or System.Net.Sockets.SocketException or TaskCanceledException or JsonException)
        {
            AddError(Tr.F(Lang.Ai.CallFailed, ex.Message));
            StatusLine = Tr.R(Lang.Ai.Ready);
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanStop));
        }
    }

    /// <summary>正在生成时可点「停止」。</summary>
    public bool CanStop => IsBusy;

    /// <summary>停止生成:取消循环,保留已流出的半截回答。</summary>
    [RelayCommand]
    private void StopGeneration()
    {
        if (IsBusy)
        {
            _loopCts?.Cancel();
            StatusLine = Tr.R(Lang.Ai.Stopping);
        }
    }

    /// <summary>ask_user 暂停:问题卡 + 选项 chips;TCS 等用户点选或自由输入。</summary>
    private Task PauseForAskAsync(AiToolCall call, List<string> toolLines)
    {
        string question = call.Name;
        var options = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(call.ArgumentsJson);
            if (doc.RootElement.TryGetProperty("question", out var q))
            {
                question = q.GetString() ?? question;
            }

            if (doc.RootElement.TryGetProperty("options", out var opts)
                && opts.ValueKind == JsonValueKind.Array)
            {
                options = opts.EnumerateArray()
                    .Select(o => o.GetString() ?? string.Empty)
                    .Where(o => o.Length > 0)
                    .Take(4)
                    .ToList();
            }
        }
        catch (JsonException)
        {
            // 坏参数也照常暂停:只问不给选项,用户可自由回答。
        }

        _pendingAskCall = call;
        _pendingAsk = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingAskCard = new AiChatItemViewModel("question", question);
        foreach (var option in options)
        {
            _pendingAskCard.Options.Add(option);
        }

        Messages.Add(_pendingAskCard);
        toolLines.Add($"ask_user:{(question.Length > 30 ? question[..30] + "…" : question)}");
        StatusLine = Tr.R(Lang.Ai.AwaitingAnswer);
        return _pendingAsk.Task;
    }

    /// <summary>问卡选项点选(问卡 AnswerAskCommand)。</summary>
    [RelayCommand]
    private Task AnswerAsk(string? option) => AnswerAskAsync(option ?? string.Empty);

    /// <summary>点选项或自由输入回答 ask_user:回执进历史,续跑循环。</summary>
    public async Task AnswerAskAsync(string answer)
    {
        if (_pendingAsk is null || _pendingAskCall is null)
        {
            return;
        }

        var call = _pendingAskCall;
        _pendingAskCall = null;
        _pendingAskCard?.Resolve(Tr.F(Lang.Ai.AnsweredState, answer));
        _pendingAskCard = null;
        _pendingAsk.TrySetResult(answer);
        _pendingAsk = null;

        IsBusy = true;
        try
        {
            var json = JsonSerializer.Serialize(new { ok = true, answer });
            _history.Add(AiMessage.ToolResult(call.Id, json));
            await RunLoopAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>ask_user 是否挂起(问卡选项/自由输入都可回答)。</summary>
    public bool PendingAsk => _pendingAsk is not null;

    [RelayCommand]
    private async Task ApproveAsync()
    {
        if (_pendingCalls is null)
        {
            return;
        }

        var calls = _pendingCalls;
        _pendingCalls = null;
        _pendingCard?.Resolve(Tr.R(Lang.Ai.ApprovedState));
        IsBusy = true;
        try
        {
            foreach (var call in calls)
            {
                await ExecuteAndRecordAsync(call, new List<string>());
            }

            await RunLoopAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RejectAsync()
    {
        if (_pendingCalls is null)
        {
            return;
        }

        var calls = _pendingCalls;
        _pendingCalls = null;
        _pendingCard?.Resolve(Tr.R(Lang.Ai.RejectedState));
        IsBusy = true;
        try
        {
            foreach (var call in calls)
            {
                var message = AiMessage.ToolResult(call.Id,
                    JsonSerializer.Serialize(new { ok = false, error = "用户拒绝了该操作" }));
                _history.Add(message);
                Messages.Add(new AiChatItemViewModel("toolresult", Tr.R(Lang.Ai.RejectedResultCard)) { ToolName = call.Name });
            }

            await RunLoopAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>执行工具并把结果回喂历史与对话流(执行轨迹可见);摘要行收进轨迹列表。</summary>
    private async Task ExecuteAndRecordAsync(AiToolCall call, List<string> toolLines)
    {
        var json = await _tools.DispatchAsync(call.Name, call.ArgumentsJson);
        _history.Add(AiMessage.ToolResult(call.Id, json));
        var summary = SummarizeResult(json);
        Messages.Add(new AiChatItemViewModel("toolresult", summary) { ToolName = call.Name });
        var flat = summary.Replace("\n", " ").Trim();
        toolLines.Add($"{call.Name}:{(flat.Length > 46 ? flat[..46] + "…" : flat)}");
    }

    /// <summary>把本轮的中间工具卡片从对话流移除(收进回复项的轨迹折叠卡)。</summary>
    private void CollapseTurn(int turnStart)
    {
        for (var i = Messages.Count - 1; i >= turnStart; i--)
        {
            if (Messages[i].Kind is "toolcall" or "toolresult")
            {
                Messages.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 行动选择:回复里出现「选项A/B/…」或「A) B)」分叉时,把候选抽成可点 chips,
    /// 点按即以该选项文本继续对话。
    /// </summary>
    public ObservableCollection<string> ActionChoices { get; } = new();

    public bool HasActionChoices => ActionChoices.Count > 0;

    /// <summary>有行动候选时隐藏跟进建议(两排 chips 共用一行)。</summary>
    public bool NoActionChoices => !HasActionChoices;

    [RelayCommand]
    private async Task PickActionAsync(string? choice) => await SendTextAsync(choice ?? string.Empty);

    /// <summary>从回复正文抽候选选项(A./B./… 或 选项A:/选项B: 或 A) B))。</summary>
    private void ExtractActionChoices(string reply)
    {
        ActionChoices.Clear();
        OnPropertyChanged(nameof(HasActionChoices));
        OnPropertyChanged(nameof(NoActionChoices));
        if (reply.Length == 0 || reply.Length > 4000)
        {
            return;
        }

        var seen = new HashSet<string>();
        foreach (var line in reply.Split('\n'))
        {
            var trimmed = line.Trim();
            string? choice = null;
            if (trimmed.Length > 2 && trimmed[1] is '.' or '、' or ')' or '）'
                && char.IsAsciiLetter(trimmed[0]))
            {
                choice = trimmed[2..].TrimStart(':', '：', ' ', '-');
            }
            else if (trimmed.StartsWith("选项", StringComparison.Ordinal) && trimmed.Length > 3)
            {
                choice = trimmed[3..].TrimStart('A', 'B', 'C', 'D', ':', '：', ' ', '.');
            }

            if (string.IsNullOrWhiteSpace(choice) || choice.Length < 2 || choice.Length > 60 || !seen.Add(choice))
            {
                continue;
            }

            ActionChoices.Add(choice.TrimEnd('。', '.'));
            if (ActionChoices.Count >= 4)
            {
                break;
            }
        }

        OnPropertyChanged(nameof(HasActionChoices));
        OnPropertyChanged(nameof(NoActionChoices));
    }

    /// <summary>跟进建议:固定三条高频动作(点按即发送)。</summary>
    private void RefreshSuggestions()
    {
        Suggestions.Clear();
        Suggestions.Add(Tr.R(Lang.Ai.SuggestSearch));
        Suggestions.Add(Tr.R(Lang.Ai.SuggestPlayFirst));
        Suggestions.Add(Tr.R(Lang.Ai.SuggestWatchLater));
        OnPropertyChanged(nameof(HasSuggestions));
    }

    /// <summary>工具结果摘要:解析 ok/payload 关键字段,坏 JSON 原样截断。</summary>
    private static string SummarizeResult(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("ok", out var okElement) || !okElement.GetBoolean())
            {
                return root.TryGetProperty("error", out var error) ? error.GetString() ?? Tr.R(Lang.Ai.ExecFailed) : Tr.R(Lang.Ai.ExecFailed);
            }

            return root.TryGetProperty("payload", out var payload)
                ? JsonSerializer.Serialize(payload, new JsonSerializerOptions
                {
                    WriteIndented = false,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                })
                : json;
        }
        catch (JsonException)
        {
            return json.Length > 200 ? json[..200] + "…" : json;
        }
    }

    private void AddAssistant(string text) =>
        Messages.Add(AiChatItemViewModel.Assistant(text));

    private void AddError(string text) =>
        Messages.Add(new AiChatItemViewModel("error", text));

    private void AddToolCall(AiToolCall call) =>
        Messages.Add(new AiChatItemViewModel("toolcall", string.Empty)
        {
            ToolName = call.Name,
            ArgsPreview = TruncateArgs(call.ArgumentsJson),
        });

    private static string TruncateArgs(string argumentsJson) =>
        argumentsJson.Length <= 160 ? argumentsJson : argumentsJson[..160] + "…";
}

/// <summary>展示项构造器收拢到这里,调用点更整齐。</summary>
public static class AiChatItemFactory
{
    public static AiChatItemViewModel User(string text) => new("user", text);

    public static AiChatItemViewModel Assistant(string text) => new("assistant", text);
}

/// <summary>欢迎页案例卡:标题 + 说明 + 提示词。</summary>
/// <summary>欢迎页案例卡:中英双文案,按界面语言切换显示。</summary>
public sealed partial class WelcomeCaseViewModel : ObservableObject
{
    private readonly string _title;
    private readonly string _detail;
    private readonly string _prompt;
    private readonly string? _titleEn;
    private readonly string? _detailEn;
    private readonly string? _promptEn;

    public WelcomeCaseViewModel(string title, string detail, string prompt,
        string? titleEn = null, string? detailEn = null, string? promptEn = null)
    {
        _title = title;
        _detail = detail;
        _prompt = prompt;
        _titleEn = titleEn;
        _detailEn = detailEn;
        _promptEn = promptEn;
        Title = _title;
        Detail = _detail;
        Prompt = _prompt;
    }

    [ObservableProperty]
    public partial string Title { get; private set; }

    [ObservableProperty]
    public partial string Detail { get; private set; }

    [ObservableProperty]
    public partial string Prompt { get; private set; }

    /// <summary>语言切换:英文界面用 En 文案,En 缺省回落中文。</summary>
    public void ApplyLanguage(bool isChinese)
    {
        Title = isChinese || string.IsNullOrEmpty(_titleEn) ? _title : _titleEn;
        Detail = isChinese || string.IsNullOrEmpty(_detailEn) ? _detail : _detailEn;
        Prompt = isChinese || string.IsNullOrEmpty(_promptEn) ? _prompt : _promptEn;
    }
}
