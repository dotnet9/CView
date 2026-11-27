using System.Text;
using System.Text.Json;

namespace CView.Infrastructure.Interop;

/// <summary>一条外部资源清单条目(字段全集,按 scope 取用;缺字段为 null)。</summary>
public sealed record ExternalSourceItem(
    string? Kind,
    string? Name,
    string? BaseUrl,
    string? Url,
    string? EpgUrl,
    string? Region,
    bool? IsEnabled);

/// <summary>一份外部资源清单 JSON(scope 区分 catalogResource / networkCinema / television)。</summary>
public sealed record ExternalSourcesFile(
    string Scope,
    string ExportedAt,
    IReadOnlyList<ExternalSourceItem> Items)
{
    /// <summary>清单格式标签;取值沿用上游导出文件,保证两边文件互通(仓库中唯一字面量)。</summary>
    public const string WireFormatTag = "luma.sources";

    public const string ScopeResource = "catalogResource";
    public const string ScopeCinema = "networkCinema";
    public const string ScopeTelevision = "television";
}

/// <summary>
/// 外部资源清单 JSON 的解析与生成(纯逻辑,离线可测),让 CView 与上游资源清单互通:
/// 电视条目是 M3U+EPG 地址,CView 直接可导;资源/影院条目多为上游内置网页适配器源
/// (kind=knit/fofo/…),CView 资源模块只吃苹果 CMS 接口源,网页源明确跳过并回报。
/// </summary>
public static class SourcesFileCodec
{
    /// <summary>
    /// 解析一份清单 JSON;坏 JSON / 根或条目形态不符 / 字段类型跑偏一律宽松回退
    /// (根非对象、条目非对象、scope 非字符串等第三方影视 JSON 常见形态不能抛异常,只取能用的部分)。
    /// </summary>
    public static ExternalSourcesFile? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var format)
                || format.ValueKind != JsonValueKind.String
                || !format.GetString()!.EndsWith(".sources", StringComparison.Ordinal)
                || !root.TryGetProperty("items", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var scope = Str(root, "scope") ?? string.Empty;
            var exportedAt = Str(root, "exportedAt") ?? string.Empty;
            var list = new List<ExternalSourceItem>();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                list.Add(new ExternalSourceItem(
                    Str(item, "kind"),
                    Str(item, "name"),
                    Str(item, "baseURL"),
                    Str(item, "urlString"),
                    Str(item, "epgURLString"),
                    Str(item, "region"),
                    Bool(item, "isEnabled")));
            }

            return new ExternalSourcesFile(scope, exportedAt, list);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>生成一份清单 JSON(与上游同形:format/scope/version/items)。</summary>
    public static string Build(string scope, IReadOnlyList<ExternalSourceItem> items, string exportedAt)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("exportedAt", exportedAt);
            writer.WriteString("format", ExternalSourcesFile.WireFormatTag);
            writer.WriteStartArray("items");
            foreach (var item in items)
            {
                writer.WriteStartObject();
                if (item.Kind is not null)
                {
                    writer.WriteString("kind", item.Kind);
                }

                if (item.Name is not null)
                {
                    writer.WriteString("name", item.Name);
                }

                if (item.BaseUrl is not null)
                {
                    writer.WriteString("baseURL", item.BaseUrl);
                }

                if (item.Url is not null)
                {
                    writer.WriteString("urlString", item.Url);
                }

                if (item.EpgUrl is not null)
                {
                    writer.WriteString("epgURLString", item.EpgUrl);
                }

                if (item.Region is not null)
                {
                    writer.WriteString("region", item.Region);
                }

                if (item.IsEnabled is { } enabled)
                {
                    writer.WriteBoolean("isEnabled", enabled);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteString("scope", scope);
            writer.WriteNumber("version", 1);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>是否苹果 CMS 接口源(CView 资源模块可驱动的唯一形态)。</summary>
    public static bool IsCmsApiSource(ExternalSourceItem item) =>
        (item.BaseUrl?.Contains("api.php", StringComparison.OrdinalIgnoreCase) ?? false)
        || (item.Kind?.Contains("cms", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// 是否 IPTV 源(M3U 地址 + 可选 EPG,CView 电视模块直接可导)。
    /// 按字段形态判,不赌 kind 词表:urlString 存在且非 CMS 接口,带 EPG / .m3u 后缀 / iptv 类 kind 即认。
    /// </summary>
    public static bool IsIptvSource(ExternalSourceItem item)
    {
        if (item.Url is null || IsCmsApiSource(item))
        {
            return false;
        }

        return item.EpgUrl is not null
            || item.Url.Contains(".m3u", StringComparison.OrdinalIgnoreCase)
            || (item.Kind?.Contains("iptv", StringComparison.OrdinalIgnoreCase) ?? false);
    }

    /// <summary>电视条目(导出用):kind=iptv,urlString=M3U,epgURLString=节目单。</summary>
    public static ExternalSourceItem TelevisionItem(string name, string url, string? epgUrl) =>
        new("iptv", name, null, url, epgUrl, null, true);

    /// <summary>CMS 接口条目(导出用):baseURL=苹果 CMS api 地址。</summary>
    public static ExternalSourceItem CmsApiItem(string name, string baseUrl) =>
        new("cms", name, baseUrl, null, null, null, true);

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool? Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;
}

/// <summary>一条清单条目的导入去向。</summary>
public enum SourcesImportTarget
{
    /// <summary>M3U+EPG 电视源 → 电视模块播放列表。</summary>
    Television,

    /// <summary>苹果 CMS 接口源 → 资源模块站点。</summary>
    CmsApi,

    /// <summary>上游内置网页适配器源(knit/fofo/…爬虫型),CView 不支持,跳过。</summary>
    Skipped,
}

/// <summary>一份清单 JSON 的导入计划:逐条去向 + 汇总。</summary>
public sealed record SourcesImportPlan(
    IReadOnlyList<(ExternalSourceItem Item, SourcesImportTarget Target)> Items,
    int TelevisionCount,
    int CmsApiCount,
    int SkippedCount);

/// <summary>互导计划器(纯逻辑):清单 JSON → 逐条分类,CView 只吃电视源与 CMS 接口源。</summary>
public static class SourcesImportPlanner
{
    public static SourcesImportPlan Plan(ExternalSourcesFile file)
    {
        var items = new List<(ExternalSourceItem, SourcesImportTarget)>();
        var television = 0;
        var cms = 0;
        var skipped = 0;
        foreach (var item in file.Items)
        {
            var target = SourcesFileCodec.IsCmsApiSource(item) ? SourcesImportTarget.CmsApi
                : SourcesFileCodec.IsIptvSource(item) ? SourcesImportTarget.Television
                : SourcesImportTarget.Skipped;
            switch (target)
            {
                case SourcesImportTarget.CmsApi:
                    cms++;
                    break;
                case SourcesImportTarget.Television:
                    television++;
                    break;
                default:
                    skipped++;
                    break;
            }

            items.Add((item, target));
        }

        return new SourcesImportPlan(items, television, cms, skipped);
    }
}
