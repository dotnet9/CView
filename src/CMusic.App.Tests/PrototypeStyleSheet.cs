using System.Text.RegularExpressions;
using Xunit;

namespace CMusic.App.Tests;

/// <summary>
/// 原型样式表(design/CMusic.html)的读取口:取某个选择器块里声明的 CSS 变量,
/// 并把 CSS 的 8 位色(#RRGGBBAA)换成 Avalonia 色序(#AARRGGBB)——主题与画刷的契约测试共用。
/// </summary>
internal static class PrototypeStyleSheet
{
    private static readonly Lazy<string> Html = new(
        () => File.ReadAllText(Path.Combine(ProductContractTests.FindRepoRoot(), "design", "CMusic.html")));

    /// <summary>原型 HTML 全文。</summary>
    public static string Markup => Html.Value;

    /// <summary>某选择器块声明的 CSS 变量(变量名 → 色值原文)。</summary>
    public static Dictionary<string, string> VariablesOf(string selector)
    {
        var block = Regex.Match(Markup, selector + @"\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        Assert.True(block.Success, $"原型里找不到样式块 {selector}");
        return Regex.Matches(block.Groups["body"].Value, @"(?<name>--[\w-]+)\s*:\s*(?<value>#[0-9a-fA-F]{3,8})")
            .ToDictionary(m => m.Groups["name"].Value, m => m.Groups["value"].Value);
    }

    /// <summary>CSS 色值 → Avalonia 色值:8 位色由 #RRGGBBAA 换成 #AARRGGBB,6 位与更短的原样。</summary>
    public static string Argb(string css) => css.Length == 9
        ? "#" + css.Substring(7, 2) + css.Substring(1, 6)
        : css;

    /// <summary><see cref="Argb"/> 的逆换:Avalonia #AARRGGBB → CSS #RRGGBBAA。</summary>
    public static string Rgba(string argb) => "#" + argb.Substring(3, 6) + argb.Substring(1, 2);
}
