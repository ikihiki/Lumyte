using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks publication cache identity independently of compilation identity.</summary>
public sealed class PublishCachePlanningTests
{
    /// <summary>Distribution profile changes miss only the publication key.</summary>
    [Fact]
    public async Task ProfileChangesDoNotChangeCompilationKeyAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root ? Path.Combine(root, "dotnet") : "dotnet";
        var planner = new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, PublishProfile = "first" };
        BuildPlan first = await planner.CreateAsync(request, default);
        BuildPlan second = await planner.CreateAsync(request with { PublishProfile = "second" }, default);
        Assert.Equal(Assert.Single(first.Actions, a => a.Kind == ActionKind.Build).InputKey, Assert.Single(second.Actions, a => a.Kind == ActionKind.Build).InputKey);
        Assert.NotEqual(Assert.Single(first.Actions, a => a.Kind == ActionKind.Publish).InputKey, Assert.Single(second.Actions, a => a.Kind == ActionKind.Publish).InputKey);
        Assert.DoesNotContain(second.Actions, a => a.Kind == ActionKind.Verify);
    }
    /// <summary>Verification consumes compilation entries directly; distribution remains an explicit request.</summary>
    [Fact]
    public async Task TestsDependOnBuildWithoutImplicitPublicationAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup></Project>");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        var planner = new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root));
        BuildPlan plan = await planner.CreateAsync(new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, VerifyAllRequestedTests = true }, default);
        PlannedAction build = Assert.Single(plan.Actions, action => action.Kind == ActionKind.Build);
        PlannedAction verify = Assert.Single(plan.Actions, action => action.Kind == ActionKind.Verify);
        Assert.Equal(build.Id, Assert.Single(verify.PrerequisiteIds));
        Assert.DoesNotContain(plan.Actions, action => action.Kind == ActionKind.Publish);
    }

}
