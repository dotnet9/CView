using System.Globalization;
using System.Xml;

namespace CView.Content.Cloud;

/// <summary>WebDAV 目录项。</summary>
public sealed record WebDavEntry(
    string Href,
    string DisplayName,
    bool IsDirectory,
    long Size,
    long ModifiedMs);

/// <summary>PROPFIND multistatus(207)解析:只取常用字段,流式读,容忍命名空间差异。</summary>
public static class WebDavParser
{
    public static IReadOnlyList<WebDavEntry> ParseMultistatus(Stream stream)
    {
        var entries = new List<WebDavEntry>();
        var href = string.Empty;
        var displayName = string.Empty;
        var isDirectory = false;
        var size = 0L;
        var modifiedMs = 0L;
        var inResponse = false;
        var inProp = false;
        string? textTarget = null;

        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            IgnoreComments = true,
            DtdProcessing = DtdProcessing.Ignore,
        });

        while (reader.Read())
        {
            var name = reader.LocalName;
            if (reader.NodeType == XmlNodeType.Element)
            {
                switch (name)
                {
                    case "response" or "Response":
                        href = string.Empty;
                        displayName = string.Empty;
                        isDirectory = false;
                        size = 0;
                        modifiedMs = 0;
                        inResponse = true;
                        break;
                    case "prop" or "Prop" when inResponse:
                        inProp = true;
                        break;
                    case "href" or "Href" when inResponse:
                        textTarget = "href";
                        break;
                    case "displayname" or "DisplayName" when inProp:
                        textTarget = "displayname";
                        break;
                    case "getcontentlength" or "GetContentLength" when inProp:
                        textTarget = "size";
                        break;
                    case "getlastmodified" or "GetLastModified" when inProp:
                        textTarget = "modified";
                        break;
                    case "collection" or "Collection" when inProp:
                        isDirectory = true;
                        break;
                }
            }
            else if (reader.NodeType == XmlNodeType.Text && textTarget is not null)
            {
                var value = reader.Value;
                switch (textTarget)
                {
                    case "href":
                        href = value;
                        break;
                    case "displayname":
                        displayName = value;
                        break;
                    case "size" when long.TryParse(value, out var parsedSize):
                        size = parsedSize;
                        break;
                    case "modified" when DateTimeOffset.TryParse(
                            value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed):
                        modifiedMs = parsed.ToUnixTimeMilliseconds();
                        break;
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                switch (name)
                {
                    case "prop" or "Prop":
                        inProp = false;
                        break;
                    case "response" or "Response" when inResponse:
                        inResponse = false;
                        textTarget = null;
                        var name2 = displayName.Length > 0 ? displayName : Uri.UnescapeDataString(
                            href.TrimEnd('/').Split('/').LastOrDefault() ?? string.Empty);
                        entries.Add(new WebDavEntry(href, name2, isDirectory, size, modifiedMs));
                        break;
                }
            }

            if (reader.NodeType is not (XmlNodeType.EndElement or XmlNodeType.Element))
            {
                continue;
            }

            // 元素闭合后清掉文本收集目标(内容元素都是叶子)。
            if (reader.NodeType == XmlNodeType.EndElement
                && textTarget is not null
                && name is "href" or "Href" or "displayname" or "DisplayName"
                    or "getcontentlength" or "GetContentLength" or "getlastmodified" or "GetLastModified")
            {
                textTarget = null;
            }
        }

        return entries;
    }
}
