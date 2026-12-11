using System.Xml.Linq;
using Xunit;

namespace CView.Architecture.Tests.Solutions;

/// <summary>
/// 全仓库解决方案必须包含 src/ 与 tests/ 下的每一个工程。
/// 本仓只维护 CView.slnx,新增工程漏归时直接失败。
/// </summary>
public sealed class SolutionOrganizationTests
{
    private static readonly ProjectGraph Graph = ProjectGraph.Load(RepoRoot.Locate());

    [Fact]
    public void FullSolution_ListsEveryProjectUnderSrcAndTests()
    {
        var listed = XDocument.Load(Path.Combine(RepoRoot.Locate(), "CView.slnx"))
            .Descendants("Project")
            .Select(project => Path.GetFileNameWithoutExtension(project.Attribute("Path")!.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(
            Graph.Projects.Keys.Order(StringComparer.OrdinalIgnoreCase),
            listed.Order(StringComparer.OrdinalIgnoreCase));
    }
}
