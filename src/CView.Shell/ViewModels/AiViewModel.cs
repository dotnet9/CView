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

namespace CView.Shell.ViewModels;

/// <summary>
/// AI 助手面板:OpenAI 兼容协议(DeepSeek/Kimi/GLM/Ollama 一套),工具调用代理循环,
/// 73 件工具按三档模式(快速 24/标准 40/深度 73)发给模型,写操作按审批档
/// (逐项/仅高危/自动)决定是否先问用户;执行轨迹(每次调用与结果)全量落在对话流里,结果即事实。
/// </summary>
public partial class AiViewModel : ObservableObject
{
    /// <summary>默认系统提示词;产品外壳可注入自家模块说明。</summary>
    private const string DefaultSystemPrompt =
        "你是本地优先的照片与媒体库应用的助手。回答用中文,简洁。" +
        "工具按模块划分(图库/影院/网络资源/电视等,以实际工具清单为准)。" +
        "工具返回的 JSON 是唯一事实来源:只报告工具实际返回的结果,绝不虚构执行结果;" +
        "写操作的工具调用会按审批档先经过用户批准。路径用返回值里的 file/id 字段。";

    private readonly AiTools _tools;
    private readonly SettingsStore _settings;
    private readonly IReadOnlySet<AiToolModule>? _modules;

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
        IReadOnlySet<AiToolModule>? modules = null, string? systemPrompt = null)
    {
        _tools = tools;
        _settings = settings;
        _modules = modules;
        _history = [AiMessage.System(systemPrompt ?? DefaultSystemPrompt)];
        var coverage = modules is null
            ? "图库/影院/网络资源/电视"
            : modules.Select(m => ModuleNames.GetValueOrDefault(m, m.ToString())).Aggregate((a, b) => $"{a}/{b}");
        var count = tools.Specs.Count.ToString();
        Messages.Add(new AiChatItemViewModel("assistant",
            $"我是{coverage}模块的助手,工具箱 {count} 件:能检索、能统计," +
            "也能收藏、加关键词、建相簿、删片、起播(写操作默认先问你,审批档在设置页调)。" +
            "先在设置页填好接口地址与 Key。"));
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
    public partial string StatusLine { get; set; } = "就绪。";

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
        if (text.Length == 0 || IsBusy)
        {
            return;
        }

        if (_pendingCalls is not null)
        {
            StatusLine = "有写操作等待批准;先点批准或拒绝。";
            return;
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

    /// <summary>欢迎页案例卡(覆盖五模块的高频动作)。</summary>
    public IReadOnlyList<WelcomeCaseViewModel> WelcomeCases { get; } =
    [
        new("今天有什么新片", "影院/资源站今日更新", "列出最近更新的电影和电视剧"),
        new("体检我的图库", "模糊片/重复文件/大视频", "给图库做一次体检,汇总问题清单"),
        new("整理去年照片", "按月份/场景建智能相簿", "把去年拍的照片按月份整理成相簿"),
        new("今晚看什么", "电视频道与节目单", "现在有哪些电视频道在播节目?"),
        new("搜索一部片", "跨源找片并起播", "搜索《流浪地球》并告诉我有哪些源可以播放"),
        new("清理重复照片", "回收站前的最后一道把关", "找出图库里的重复照片,先列出来不要删"),
    ];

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
        StatusLine = "已载入原问题,改完回车重发。";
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

    /// <summary>代理循环:调模型 → 有工具调用就执行并回喂,直到给出文本回复或轮数用尽。</summary>
    private async Task RunLoopAsync()
    {
        IsBusy = true;
        try
        {
            var app = _settings.Load();
            var baseUrl = app.AiBaseUrl?.Trim();
            var apiKey = app.AiApiKey?.Trim() ?? string.Empty;
            var model = app.AiModel?.Trim();
            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(model))
            {
                AddAssistant("还没配置 AI 接口:到设置页选一个预设(DeepSeek/Kimi/GLM/Ollama)并填 Key 与模型名。");
                return;
            }

            var toolMode = AiPolicy.NormalizeToolMode(app.AiToolMode);
            var approvalMode = AiPolicy.NormalizeApprovalMode(app.AiApprovalMode, app.AiAutoApprove);
            var maxRounds = AiPolicy.MaxRounds(toolMode);
            var specs = _tools.Specs
                .Where(s => _modules is null || _modules.Contains(s.Module))
                .Where(s => AiPolicy.InCandidates(s, toolMode)).ToList();
            var toolDefs = specs.Select(s => s.Def).ToList();
            var turnStart = Messages.Count;
            var toolLines = new List<string>();
            var steps = 0;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            for (var round = 0; round < maxRounds; round++)
            {
                StatusLine = $"思考中…(第 {round + 1}/{maxRounds} 轮)";
                // 流式:内容增量实时打进一张活卡;有工具调用时活卡撤掉走原路径。
                var liveCard = (AiChatItemViewModel?)null;
                var result = await _client.ChatStreamAsync(baseUrl, apiKey, model, _history, toolDefs,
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
                    var reply = string.IsNullOrWhiteSpace(result.Content) ? "(模型没有返回内容)" : result.Content;
                    Messages.Insert(turnStart, AiChatItemViewModel.Assistant(
                        reply, toolLines, steps, stopwatch.Elapsed.TotalSeconds));
                    MarkLastAssistant();
                    ExtractActionChoices(reply);
                    RefreshSuggestions();
                    StatusLine = "就绪。";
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
                            ? $"请求执行「{pending[0].Call.Name}」{(risky ? "(高危)" : string.Empty)}"
                            : $"请求执行 {pending.Count} 个写操作(最后一次「{pending[^1].Call.Name}」){(risky ? "(含高危)" : string.Empty)}")
                    {
                        ToolName = pending[^1].Call.Name,
                        ArgsPreview = TruncateArgs(pending[^1].Call.ArgumentsJson),
                    };
                    _pendingCard.Resolve("待批准");
                    Messages.Add(_pendingCard);
                    StatusLine = "有写操作等待批准。";
                    return;
                }

                // 全部免审批执行完,继续下一轮。
            }

            AddAssistant("工具调用轮数已达上限,先到这里;你可以继续问。");
            StatusLine = "就绪。";
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
            or System.Net.Sockets.SocketException or TaskCanceledException or JsonException)
        {
            AddError($"调用失败:{ex.Message}");
            StatusLine = "就绪。";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApproveAsync()
    {
        if (_pendingCalls is null)
        {
            return;
        }

        var calls = _pendingCalls;
        _pendingCalls = null;
        _pendingCard?.Resolve("已批准");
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
        _pendingCard?.Resolve("已拒绝");
        IsBusy = true;
        try
        {
            foreach (var call in calls)
            {
                var message = AiMessage.ToolResult(call.Id,
                    JsonSerializer.Serialize(new { ok = false, error = "用户拒绝了该操作" }));
                _history.Add(message);
                Messages.Add(new AiChatItemViewModel("toolresult", "用户拒绝了这个操作") { ToolName = call.Name });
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
        Suggestions.Add("搜一下今天的更新");
        Suggestions.Add("播放第一条结果");
        Suggestions.Add("把今天新片加入稍后看");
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
                return root.TryGetProperty("error", out var error) ? error.GetString() ?? "执行失败" : "执行失败";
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
public sealed record WelcomeCaseViewModel(string Title, string Detail, string Prompt);
