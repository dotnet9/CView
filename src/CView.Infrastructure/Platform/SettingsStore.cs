using System.Text.Json;

namespace CView.Infrastructure.Platform;

/// <summary>
/// 应用级持久化设置:最近图库、TMDB 刮削密钥、启用的模块与缩略图档位、AI 助手接口;
/// 新增字段全部可缺省,旧 JSON 直接兼容。
/// </summary>
public sealed record AppSettings(
    string? LastLibraryPath,
    string? TmdbApiKey = null,
    IReadOnlyList<string>? EnabledModules = null,
    string? ThumbProfile = null,
    string? AiBaseUrl = null,
    string? AiApiKey = null,
    string? AiModel = null,
    bool AiAutoApprove = false,
    string? AiApprovalMode = null,
    string? AiToolMode = null,
    bool LocalLlmEnabled = false,
    string? LocalLlmModel = null,
    bool McpEnabled = false,
    int? McpPort = null,
    string? McpToken = null,
    bool McpRequireConfirmation = true)
{
    /// <summary>模块全开(未配置时)。</summary>
    public static readonly string[] AllModules = ["gallery", "cloud", "tv", "cinema", "resources", "netcinema", "ai"];

    /// <summary>生效的启用模块;空配置按全开。</summary>
    public IReadOnlyList<string> Modules => EnabledModules is { Count: > 0 } list ? list : AllModules;
}

/// <summary>JSON 文件存取;文件损坏时回退默认值,不让坏文件挡住启动。</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _filePath;

    public SettingsStore(string filePath) => _filePath = filePath;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new AppSettings(null);
            }

            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_filePath)) ?? new AppSettings(null);
        }
        catch (JsonException)
        {
            return new AppSettings(null);
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, Options));
    }
}
