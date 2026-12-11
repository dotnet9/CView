using System.Text;
using Xunit;

namespace CView.Architecture.Tests.Repository;

/// <summary>防止其他产品的名称或文件路径意外进入本仓。</summary>
public sealed class RepositoryNamingTests
{
    // 分段拼接，避免守门测试源码自身包含完整禁用词。
    private static readonly string[] ForbiddenNames = ["CV" + "ideo", "CM" + "usic"];

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".axaml", ".xaml", ".csproj", ".props", ".targets", ".slnx",
        ".md", ".json", ".yml", ".yaml", ".ps1", ".sh", ".xml", ".html",
        ".css", ".js", ".ts", ".txt", ".config", ".svg", ".toml", ".gradle",
        ".resx", ".manifest", ".plist",
    };

    [Fact]
    public void RepositoryPaths_DoNotContainAnotherProductName()
    {
        var root = RepoRoot.Locate();
        var offenders = EnumerateRepositoryFiles(root)
            .Select(file => Path.GetRelativePath(root, file))
            .Where(path => ForbiddenNames.Any(name => path.Contains(name, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        Assert.True(offenders.Length == 0, "仓库路径包含其他产品名称：" + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void RepositoryText_DoesNotContainAnotherProductName()
    {
        var root = RepoRoot.Locate();
        var offenders = new List<string>();

        foreach (var file in EnumerateRepositoryFiles(root).Where(file =>
                     TextExtensions.Contains(Path.GetExtension(file)) ||
                     Path.GetFileName(file).Equals(".gitignore", StringComparison.OrdinalIgnoreCase)))
        {
            var content = File.ReadAllText(file, Encoding.UTF8);
            foreach (var name in ForbiddenNames.Where(name => content.Contains(name, StringComparison.OrdinalIgnoreCase)))
            {
                offenders.Add($"{Path.GetRelativePath(root, file)} 包含禁用名称 {name}");
            }
        }

        Assert.True(offenders.Count == 0, "仓库文本包含其他产品名称：" + string.Join(Environment.NewLine, offenders));
    }

    private static IEnumerable<string> EnumerateRepositoryFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part is ".git" or "bin" or "obj" or ".vs" or "artifacts" or "node_modules"));
}
