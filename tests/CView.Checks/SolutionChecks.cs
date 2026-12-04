using System.Xml.Linq;

namespace CView.Checks;

/// <summary>
/// 解决方案组织守门:全仓库解决方案 CView.slnx 装着 src/ 与 tests/ 下的每一个工程;
/// 三个单产品解决方案(CViewer / CVideo / CMusic .slnx)各自装着、且只装着
/// 「自家产品的引用闭包 + 依赖自家模块的测试与测试支撑件 + 只落在共享层上的单测」。
/// 期望集从各 csproj 的 ProjectReference 现算:新增工程漏归、或把别家产品带进单产品解决方案,这里直接红。
/// </summary>
public static class SolutionChecks
{
    private static readonly HashSet<string> SharedLayers = new(StringComparer.OrdinalIgnoreCase)
    {
        "CView.Core",
        "CView.Playback",
        "CView.Content",
        "CView.Infrastructure",
        "CView.Shell",
    };

    private static readonly (string Product, string Module)[] Products =
    [
        ("CViewer", "CView.Modules.Gallery"),
        ("CVideo", "CView.Modules.Video"),
        ("CMusic", "CView.Modules.Music"),
    ];

    public static void Run(string root, Action<bool, string> expect)
    {
        var projects = LoadProjects(root);

        var full = ProjectsOf(root, "CView.slnx", expect);
        var unlisted = projects.Keys.Where(project => !full.Contains(project)).Order(StringComparer.OrdinalIgnoreCase).ToList();        expect(unlisted.Count == 0, $"架构检查:CView.slnx 漏装工程 [{string.Join(", ", unlisted)}]");

        foreach (var (product, module) in Products)
        {
            var solution = product + ".slnx";
            var actual = ProjectsOf(root, solution, expect);
            var missing = ExpectedFor(product, module, projects)
                .Except(actual).Order(StringComparer.OrdinalIgnoreCase).ToList();
            var extra = actual
                .Except(ExpectedFor(product, module, projects)).Order(StringComparer.OrdinalIgnoreCase).ToList();
            expect(missing.Count == 0 && extra.Count == 0,
                $"架构检查:{solution} 与工程引用闭包不一致(缺 [{string.Join(", ", missing)}];多 [{string.Join(", ", extra)}])");
        }
    }

    /// <summary>某产品解决方案该装的工程:产品薄壳的引用闭包 + src/ 下够得着自家模块的测试与测试支撑件 + 只引用共享层的单测。</summary>
    private static HashSet<string> ExpectedFor(string product, string module, Dictionary<string, Project> projects)
    {
        var expected = Reach(product + ".App", projects);
        foreach (var (name, project) in projects)
        {
            if (!project.UnderSrc)
            {
                continue; // tests/ 下的 Checks / Snaps 是跨三产品的守门工具,只归全仓库解决方案
            }

            if (Reach(name, projects).Contains(module) || IsSharedTest(project))
            {
                expected.Add(name);
            }
        }

        return expected;
    }

    /// <summary>只引用共享层的单测(每个产品都用得上,三个产品解决方案都装)。</summary>
    private static bool IsSharedTest(Project project) =>
        project.Name.EndsWith(".Tests", StringComparison.Ordinal) && project.References.All(SharedLayers.Contains);

    /// <summary>一个工程连同它直接、间接引用的全部工程。</summary>
    private static HashSet<string> Reach(string project, Dictionary<string, Project> projects)
    {
        var reach = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(project);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!reach.Add(current) || !projects.TryGetValue(current, out var metadata))
            {
                continue;
            }

            foreach (var reference in metadata.References)
            {
                pending.Push(reference);
            }
        }

        return reach;
    }

    /// <summary>src/ 与 tests/ 下每个 csproj:工程名 → 工程信息。</summary>
    private static Dictionary<string, Project> LoadProjects(string root)
    {
        var projects = new Dictionary<string, Project>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { Path.Combine(root, "src"), Path.Combine(root, "tests") })
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories))
            {
                var parts = Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (parts.Any(part => part is "bin" or "obj"))
                {
                    continue;
                }

                var references = XDocument.Load(file).Descendants("ProjectReference")
                    .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var name = Path.GetFileNameWithoutExtension(file);
                projects[name] = new Project(name, references, parts[0] == "src");
            }
        }

        return projects;
    }

    /// <summary>解决方案文件里列着的工程名;文件不在就报一项失败并返回空集。</summary>
    private static HashSet<string> ProjectsOf(string root, string solution, Action<bool, string> expect)
    {
        var path = Path.Combine(root, solution);
        if (!File.Exists(path))
        {
            expect(false, $"架构检查:缺少解决方案 {solution}");
            return [];
        }

        return XDocument.Load(path).Descendants("Project")
            .Select(project => Path.GetFileNameWithoutExtension(project.Attribute("Path")!.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>一个工程:名字、直接引用的工程名、是否在 src/ 下(tests/ 下只有跨产品的守门工具)。</summary>
    private sealed record Project(string Name, string[] References, bool UnderSrc);
}
