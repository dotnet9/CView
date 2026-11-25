using System.Text.Json;

namespace CView.Infrastructure.Platform;

/// <summary>应用级持久化设置:最近图库与 TMDB 刮削密钥。</summary>
public sealed record AppSettings(string? LastLibraryPath, string? TmdbApiKey = null);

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
