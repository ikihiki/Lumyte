using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>SDK test results are generated inventory, while explicitly declared inputs remain tracked.</summary>
public sealed class TestResultInputPlanningTests
{
    /// <summary>Ignored logs do not invalidate compilation; declared additional inputs still do.</summary>
    [Fact]
    public async Task ResultsAreExcludedWithoutHidingExplicitInputsAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string root = fixture.Root;
        File.WriteAllText(Path.Combine(root, ".gitignore"), "TestResults/\n");
        File.WriteAllText(Path.Combine(root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><AdditionalFiles Include='TestResults/declared.txt'/></ItemGroup></Project>");
        Directory.CreateDirectory(Path.Combine(root, "TestResults"));
        string declared = Path.Combine(root, "TestResults/declared.txt"), log = Path.Combine(root, "TestResults/run.trx");
        File.WriteAllText(declared, "first-input");
        File.WriteAllText(log, "first-log");
        await BuildPlanner.RunAsync("git", root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", root, default, "add", ".");
        await BuildPlanner.RunAsync("git", root, default, "-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "source fixture");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        var source = new GitBuildSource(root);
        var planner = new BuildPlanner(root, dotnet, source);
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, NoRestore = true };
        BuildPlan first = await planner.CreateAsync(request, default);
        Assert.DoesNotContain(first.Inputs, input => input.Path == "TestResults/run.trx");
        Assert.Contains(first.Inputs, input => input.Path == "TestResults/declared.txt");
        Assert.DoesNotContain((await source.ReadStateAsync(default)).Inventory, path => path.StartsWith("TestResults/", StringComparison.Ordinal));
        File.WriteAllText(log, "changed-log");
        BuildPlan logsChanged = await planner.CreateAsync(request, default);
        Assert.Equal(Assert.Single(first.Actions).InputKey, Assert.Single(logsChanged.Actions).InputKey);
        File.WriteAllText(declared, "changed-input");
        BuildPlan sourceChanged = await planner.CreateAsync(request, default);
        Assert.NotEqual(Assert.Single(first.Actions).InputKey, Assert.Single(sourceChanged.Actions).InputKey);
    }
}
