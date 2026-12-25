using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.ArchitectureTests;

/// <summary>Evaluates the real checkout once, without compiling product or native outputs.</summary>
public sealed class DependencyGraphFixture : IAsyncLifetime
{
    /// <summary>Gets the evaluated project variants indexed by identity.</summary>
    public IReadOnlyDictionary<string, BoundaryProject> Projects { get; private set; } = new Dictionary<string, BoundaryProject>();
    /// <summary>Loads and validates every module and evaluated project reference.</summary>
    public async Task InitializeAsync()
    {
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
            ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root ? Path.Combine(root, "dotnet") : "dotnet");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(25));
        IReadOnlyList<BoundaryProject> projects = await new BuildPlanner(Repository.Root, dotnet).ReadBoundaryGraphAsync(timeout.Token);
        Projects = projects.ToDictionary(p => p.Id, StringComparer.Ordinal);
    }
    /// <summary>Completes fixture cleanup.</summary>
    public Task DisposeAsync() => Task.CompletedTask;
    internal IEnumerable<BoundaryProject> Closure(BoundaryProject root)
    {
        var pending = new Stack<string>(); pending.Push(root.Id);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (pending.TryPop(out string? id))
        {
            if (!visited.Add(id)) { continue; }
            BoundaryProject project = Projects[id];
            yield return project;
            foreach (string dependency in project.Dependencies) { pending.Push(dependency); }
        }
    }
}

/// <summary>Checks actual evaluated dependencies in addition to source-level regression guards.</summary>
public sealed class EvaluatedDependencyTests(DependencyGraphFixture graph) : IClassFixture<DependencyGraphFixture>
{
    /// <summary>Requires all discovered projects to satisfy their slnx ownership and public boundary rules.</summary>
    [Fact]
    public void AllModuleBoundariesAreValid()
    {
        Assert.NotEmpty(graph.Projects);
        Assert.Contains(graph.Projects.Values, p => p.IsTest && p.Category == "Cpu");
    }
    /// <summary>Rejects a CPU test depending on a differently classified test variant.</summary>
    [Fact]
    public void CpuTestsDoNotDependOnOtherTestCategories()
    {
        foreach (BoundaryProject test in graph.Projects.Values.Where(p => p.IsTest && p.Category == "Cpu"))
        {
            Assert.DoesNotContain(graph.Closure(test), p => p.IsTest && p.Category != "Cpu");
        }
    }
    /// <summary>Preserves the intentionally host-free dependency closures of managed test subjects.</summary>
    [Theory]
    [InlineData("src/Maps/Lumyte.Maps.UI/Lumyte.Maps.UI.csproj", false, false)]
    [InlineData("tests/Maps/Lumyte.Maps.Tests/Lumyte.Maps.Tests.csproj", false, false)]
    [InlineData("tests/Maps/Lumyte.Maps.UI.Tests/Lumyte.Maps.UI.Tests.csproj", true, false)]
    [InlineData("tests/Input/Lumyte.Input.Advanced.Tests/Lumyte.Input.Advanced.Tests.csproj", true, true)]
    public void ManagedSubjectsRemainHostFree(string path, bool forbidApplication, bool inputOnly)
    {
        BoundaryProject[] variants = graph.Projects.Values.Where(p => p.Project == path).ToArray();
        Assert.NotEmpty(variants);
        string[] forbidden = ["Lumyte.Graphics.Drawing2D.RenderGraph", "Lumyte.Graphics.RenderGraph", "Lumyte.Graphics.Pipelines", "Lumyte.Pipelines", "Lumyte.Graphics.Hosting", "Lumyte.Documentation.Runner", "Lumyte.Graphics.Wgpu", "Lumyte.Graphics.Vulkan", "Lumyte.Graphics.BenchmarkDevice"];
        foreach (BoundaryProject variant in variants)
        {
            foreach (BoundaryProject dependency in graph.Closure(variant))
            {
                string name = Path.GetFileNameWithoutExtension(dependency.Project);
                Assert.DoesNotContain(name, forbidden);
                if (forbidApplication) { Assert.False(name.StartsWith("Lumyte.UI.Application", StringComparison.Ordinal), dependency.Project); }
                if (inputOnly)
                {
                    Assert.False(new[] { "Lumyte.UI.", "Lumyte.Graphics.", "Lumyte.Platform.", "Lumyte.Windowing", "Lumyte.Documentation.Runner" }.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)), dependency.Project);
                }
            }
        }
    }
}
