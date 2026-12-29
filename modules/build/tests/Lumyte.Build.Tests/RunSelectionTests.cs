using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks runner-independent test and benchmark selection and literal argument transport.</summary>
public sealed class RunSelectionTests
{
    private static readonly RunCandidate[] _projects =
    [
        new("tests/a/A.Tests.csproj", "Cpu"),
        new("tests/a/A.Tests.Integration.csproj", "Integration"),
        new("tests/b/B.Tests.csproj", "Cpu"),
        new("benchmarks/Core/B.Benchmark/B.Benchmark.csproj", "Core"),
    ];

    /// <summary>Alternatives within a scope are intersected with the other scopes.</summary>
    [Fact]
    public void CombinesCategoryProjectAndAffectedSelection()
    {
        var affected = new HashSet<string>(StringComparer.Ordinal) { _projects[0].ProjectPath, _projects[2].ProjectPath };
        Assert.Equal([_projects[0]], RunSelection.Select(_projects, ["cpu", "Integration"], ["tests/a"], affected).ToArray());
        Assert.Equal([_projects[0], _projects[2]], RunSelection.Select(_projects, ["Cpu"], []).ToArray());
        Assert.Empty(RunSelection.Select(_projects, [], [], new HashSet<string>()));
        Assert.Equal(_projects.Length, RunSelection.Select(_projects, [], []).Length);
    }

    /// <summary>Paths, names, directories, and wildcard alternatives share one selector.</summary>
    [Theory]
    [InlineData("A.Tests")]
    [InlineData("tests/a/A.Tests")]
    [InlineData("./tests/a/A.Tests.csproj")]
    [InlineData("tests\\a\\A.Tests.csproj")]
    [InlineData("A.Tes*")]
    public void AcceptsProjectSelectorForms(string pattern)
        => Assert.Equal([_projects[0]], RunSelection.Select(_projects, ["Cpu"], [pattern]).ToArray());

    /// <summary>Shell metacharacters and spaces remain literal process arguments.</summary>
    [Fact]
    public void PreservesLiteralRunnerArguments()
    {
        string[] expected = ["--filter", "FullyQualifiedName~A & Trait=fast", "--", "xUnit.MaxParallelThreads=2", "$(touch forbidden)", ""];
        Assert.Equal(expected, RunSelection.Arguments(System.Text.Json.JsonSerializer.Serialize(expected)));
        Assert.Empty(RunSelection.Arguments(null));
        Assert.Throws<ArgumentException>(() => RunSelection.Arguments("[null]"));
        Assert.Throws<ArgumentException>(() => RunSelection.Arguments("[1]"));
        Assert.Throws<ArgumentException>(() => RunSelection.Arguments("{}"));
        Assert.Throws<ArgumentException>(() => RunSelection.Arguments("[\"\\u0000\"]"));
    }

    /// <summary>Runner options cannot override compiler, restore, or variant isolation controls.</summary>
    [Theory]
    [InlineData("--no-build=false")]
    [InlineData("--configuration")]
    [InlineData("-p:BuildProjectReferences=true")]
    [InlineData("/property:NoBuild=false")]
    [InlineData("-target:Build")]
    public void RejectsBuildControlsInRunnerArguments(string argument)
        => Assert.Throws<ArgumentException>(() => RunSelection.ValidateTestArguments([argument]));

    /// <summary>Only selected action prerequisites run; missing and cyclic edges fail before execution.</summary>
    [Fact]
    public void ExpandsOnlySelectedDependencyClosure()
    {
        var build = new PlannedAction("build", ActionKind.Build, "a.csproj", "Release", "a", [], []);
        var publish = new PlannedAction("publish", ActionKind.Publish, "a.csproj", "Release", "b", ["build"], []);
        var verify = new PlannedAction("verify", ActionKind.Verify, "a.csproj", "Release", "c", ["publish"], []);
        PlannedAction unrelated = build with { Id = "unrelated" };
        var plan = new BuildPlan(1, "base", "head", "inputs", [build, publish, verify, unrelated]);
        Assert.Equal(new[] { "build", "publish", "verify" }, RunSelection.Prerequisites(plan, ["verify"]).ToArray());
        Assert.Throws<InvalidDataException>(() => RunSelection.Prerequisites(plan, ["missing"]));
        Assert.Throws<InvalidDataException>(() => RunSelection.Prerequisites(plan with { Actions = [build with { PrerequisiteIds = ["verify"] }, publish, verify] }, ["verify"]));
    }

    /// <summary>An empty selection pattern is an error, rather than silently selecting all projects.</summary>
    [Fact]
    public void RejectsEmptyPatterns()
    {
        Assert.Throws<ArgumentException>(() => RunSelection.Select(_projects, [""], []));
        Assert.Throws<ArgumentException>(() => RunSelection.Select(_projects, [], [" "]));
    }
}
