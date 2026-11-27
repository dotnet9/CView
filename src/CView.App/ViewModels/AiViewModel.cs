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

namespace CView.App.ViewModels;

/// <summary>
/// AI 助手面板:OpenAI 兼容协议(DeepSeek/Kimi/GLM/Ollama 一套),工具调用代理循环,
/// 73 件工具按三档模式(快速 24/标准 40/深度 73)发给模型,写操作按审批档
/// (逐项/仅高危/自动)决定是否先问用户;执行轨迹(每次调用与结果)全量落在对话流里,结果即事实。
/// </summary>
public partial class AiViewModel : ObservableObject
{
    private const string SystemPrompt =
        "你是本地照片与媒体库应用 CView 的助手。回答用中文,简洁。" +
        "工具覆盖五模块:图库(检索/相簿/智能相簿/标签/体检)、影院(影片/剧集/收藏/重扫)、" +
        "网络资源(CMS 站点搜索与播放)、网盘(账号/云影片)、电视(频道/节目单/播放)。" +
        "工具返回的 JSON 是唯一事实来源:只报告工具实际返回的结果,绝不虚构执行结果;" +
        "写操作的工具调用会按审批档先经过用户批准。路径用返回值里的 file/id 字段。";

    private readonly AiTools _tools;
    private readonly SettingsStore _settings;
    private readonly LlmClient _client = new();
    private readonly List<AiMessage> _history = [AiMessage.System(SystemPrompt)];

    /// <summary>挂起的待审批工具调用批(批准后整批执行)。</summary>
    private List<AiToolCall>? _pendingCalls;
    private AiChatItemViewModel? _pendingCard;

    public AiViewModel(AiTools tools, SettingsStore settings)
    {
        _tools = tools;
        _settings = settings;
        Messages.Add(new AiChatItemViewModel("assistant",
            "我是 CView 助手,工具箱 73 件,覆盖图库/影院/网络资源/网盘/电视五个模块:能检索、能统计," +
            "也能收藏、加关键词、建相簿、删片、起播(写操作默认先问你,审批档在设置页调)。" +
            "先在设置页填好接口地址与 Key。"));
    }

    public ObservableCollection<AiChatItemViewModel> Messages { get; } = new();

    /// <summary>跟进建议 chips(每轮回复后刷新;点按即发送)。</summary>
    public ObservableCollection<string> Suggestions { get; } = new();

    public bool HasSuggestions => Suggestions.Count > 0;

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
        Messages.Add(AiChatItemViewModel.User(text));
        _history.Add(AiMessage.User(text));
        await RunLoopAsync();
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
            var specs = _tools.Specs.Where(s => AiPolicy.InCandidates(s, toolMode)).ToList();
            var turnStart = Messages.Count;
            var toolLines = new List<string>();
            var steps = 0;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            for (var round = 0; round < maxRounds; round++)
            {
                StatusLine = $"思考中…(第 {round + 1}/{maxRounds} 轮)";
                var result = await _client.ChatAsync(baseUrl, apiKey, model, _history,
                    specs.Select(s => s.Def).ToList());

                if (!result.HasToolCalls)
                {
                    // 折叠本轮中间过程:工具卡片收进「执行轨迹」折叠卡,回复正文富文本呈现。
                    CollapseTurn(turnStart);
                    var reply = string.IsNullOrWhiteSpace(result.Content) ? "(模型没有返回内容)" : result.Content;
                    Messages.Insert(turnStart, AiChatItemViewModel.Assistant(
                        reply, toolLines, steps, stopwatch.Elapsed.TotalSeconds));
                    RefreshSuggestions();
                    StatusLine = "就绪。";
                    return;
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
