using System.Xml.Linq;
using FluentAssertions;

namespace ClickHouseSharp.Architecture.Tests;

public class DependencyGraphTests
{
    private static readonly string SrcRoot = FindSrcRoot();

    /// <summary>
    /// Maps each project short name (e.g. "Types", "Sql") to its allowed project dependencies.
    /// Only ProjectReference dependencies are tracked; PackageReferences are intentionally ignored.
    /// </summary>
    private static readonly Dictionary<string, string[]> ExpectedDependencies = new()
    {
        ["Types"] = [],
        ["Sql"] = ["Types"],
        ["Schema"] = ["Types", "Sql"],
        ["Modeling"] = ["Schema", "Query", "Types"],
        ["Query"] = ["Sql", "Types"],
        ["Introspection"] = ["Schema", "Types", "Sql"],
        ["Migrations"] = ["Schema", "Sql", "Introspection", "Types"],
        ["Cli"] = ["Introspection", "Migrations"],
        ["DependencyInjection"] = ["Migrations", "Data"],
        ["Data"] = ["Query", "Types"],
        ["ClickHouseSharp"] = ["Types", "Sql", "Schema", "Modeling", "Query", "Introspection", "Migrations", "Data"],
    };

    private static string FindSrcRoot()
    {
        // Walk up from the test assembly location to find the repository root (contains src/)
        var dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            var srcDir = Path.Combine(dir, "src");
            if (Directory.Exists(srcDir) &&
                Directory.GetDirectories(srcDir, "ClickHouseSharp.*").Length > 0)
            {
                return srcDir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new InvalidOperationException(
            "Could not find the repository 'src' directory by walking up from " + AppContext.BaseDirectory);
    }

    /// <summary>
    /// Parses all src/**/*.csproj files and extracts ProjectReference relationships.
    /// Returns a dictionary mapping short project names to their actual project-reference short names.
    /// </summary>
    private static Dictionary<string, HashSet<string>> ParseActualDependencies()
    {
        var csprojFiles = Directory.GetFiles(SrcRoot, "*.csproj", SearchOption.AllDirectories);
        var graph = new Dictionary<string, HashSet<string>>();

        foreach (var csprojPath in csprojFiles)
        {
            var projectName = GetShortName(Path.GetFileNameWithoutExtension(csprojPath));
            var doc = XDocument.Load(csprojPath);

            var refs = doc.Descendants("ProjectReference")
                .Select(e => e.Attribute("Include")?.Value)
                .Where(v => v is not null)
                .Select(v => Path.GetFileNameWithoutExtension(v!))
                .Select(GetShortName)
                .ToHashSet();

            graph[projectName] = refs;
        }

        return graph;
    }

    /// <summary>
    /// Strips the "ClickHouseSharp." prefix to get a short name.
    /// The meta-package "ClickHouseSharp" (no suffix) keeps its full name.
    /// </summary>
    private static string GetShortName(string fullProjectName)
    {
        const string prefix = "ClickHouseSharp.";
        if (fullProjectName == "ClickHouseSharp")
            return "ClickHouseSharp";
        if (fullProjectName.StartsWith(prefix))
            return fullProjectName[prefix.Length..];
        return fullProjectName;
    }

    [Fact]
    public void All_source_projects_are_covered_by_expected_dependency_rules()
    {
        var actual = ParseActualDependencies();
        var missing = actual.Keys.Except(ExpectedDependencies.Keys).ToList();

        missing.Should().BeEmpty(
            "every source project must have an entry in the expected dependency map, " +
            "but these projects are missing: {0}",
            string.Join(", ", missing));
    }

    [Theory]
    [MemberData(nameof(GetProjectNames))]
    public void Project_dependencies_match_expected(string projectName)
    {
        var actual = ParseActualDependencies();

        actual.Should().ContainKey(projectName,
            $"project '{projectName}' should exist under src/");

        var actualDeps = actual[projectName].Order().ToList();
        var expectedDeps = ExpectedDependencies[projectName].Order().ToList();

        actualDeps.Should().BeEquivalentTo(expectedDeps,
            $"project '{projectName}' should depend on [{string.Join(", ", expectedDeps)}] " +
            $"but actually depends on [{string.Join(", ", actualDeps)}]");
    }

    [Fact]
    public void No_circular_dependencies_exist()
    {
        var graph = ParseActualDependencies();
        var visited = new HashSet<string>();
        var recursionStack = new HashSet<string>();
        var cyclePath = new List<string>();

        foreach (var node in graph.Keys)
        {
            if (HasCycle(node, graph, visited, recursionStack, cyclePath))
            {
                // Reverse to show the cycle in dependency order
                cyclePath.Reverse();
                var cycleDescription = string.Join(" -> ", cyclePath);
                cyclePath.Should().BeEmpty(
                    $"a circular dependency was detected: {cycleDescription}");
                return;
            }
        }

        // No cycle found — test passes
        true.Should().BeTrue();
    }

    private static bool HasCycle(
        string node,
        Dictionary<string, HashSet<string>> graph,
        HashSet<string> visited,
        HashSet<string> recursionStack,
        List<string> cyclePath)
    {
        if (recursionStack.Contains(node))
        {
            cyclePath.Add(node);
            return true;
        }

        if (visited.Contains(node))
            return false;

        visited.Add(node);
        recursionStack.Add(node);

        if (graph.TryGetValue(node, out var deps))
        {
            foreach (var dep in deps)
            {
                if (HasCycle(dep, graph, visited, recursionStack, cyclePath))
                {
                    cyclePath.Add(node);
                    return true;
                }
            }
        }

        recursionStack.Remove(node);
        return false;
    }

    public static TheoryData<string> GetProjectNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in ExpectedDependencies.Keys)
        {
            data.Add(name);
        }
        return data;
    }
}
