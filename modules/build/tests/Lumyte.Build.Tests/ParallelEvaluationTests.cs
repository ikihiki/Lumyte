using System.Security;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Lightweight framework discovery and concurrent evaluation preserve exact conditional import identities.</summary>
public sealed class ParallelEvaluationTests
{
    /// <summary>Retains empty external imports and invalidates only the TFM using a conditional property import.</summary>
    [Fact]
    public async Task ConditionalAndEmptyImportsRemainBoundToEffectiveFrameworkAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string root = fixture.Root;
        string empty = Path.GetTempFileName();
        try
        {
            File.WriteAllText(empty, "<Project/>");
            File.WriteAllText(Path.Combine(root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFrameworks>net10.0;netstandard2.1</TargetFrameworks><EnableDefaultNoneItems>false</EnableDefaultNoneItems></PropertyGroup><Import Project='" + SecurityElement.Escape(empty) + "'/><Import Project='conditional.props' Condition=\"'$(TargetFramework)' == 'net10.0'\"/></Project>");
            string conditional = Path.Combine(root, "conditional.props");
            File.WriteAllText(conditional, "<Project><PropertyGroup><DefineConstants>FIRST</DefineConstants></PropertyGroup></Project>");
            await BuildPlanner.RunAsync("git", root, default, "init", "-q");
            await BuildPlanner.RunAsync("git", root, default, "add", ".");
            await BuildPlanner.RunAsync("git", root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "conditional imports");
            string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
            var planner = new BuildPlanner(root, dotnet, new GitBuildSource(root));
            var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            { BuildAll = true, Roots = ["a.csproj"], NoRestore = true, IsolateVariantOutputs = true };
            BuildPlan before = await planner.CreateAsync(request, default);
            Assert.Equal(2, before.Actions.Length);
            Assert.Contains(before.ToolchainInputs, input => input.Path == empty.Replace('\\', '/'));
            File.WriteAllText(conditional, "<Project><PropertyGroup><DefineConstants>SECOND</DefineConstants></PropertyGroup></Project>");
            BuildPlan after = await planner.CreateAsync(request, default);
            string Key(BuildPlan plan, string tfm) => Assert.Single(plan.Actions, action => action.Properties["TargetFramework"] == tfm).InputKey;
            Assert.NotEqual(Key(before, "net10.0"), Key(after, "net10.0"));
            Assert.Equal(Key(before, "netstandard2.1"), Key(after, "netstandard2.1"));
            File.WriteAllText(empty, "<Project><!--changed empty import--></Project>");
            BuildPlan externalChanged = await planner.CreateAsync(request, default);
            Assert.NotEqual(Key(after, "netstandard2.1"), Key(externalChanged, "netstandard2.1"));
        }
        finally { File.Delete(empty); }
    }
}
