using System.Collections.Immutable;
using System.Text.Json;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Preparation plans include compiler tools without compiling products with missing generated inputs.</summary>
public sealed class PreparationToolClosureTests
{
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root ? Path.Combine(root, "dotnet") : "dotnet");

    /// <summary>Every native dependency exists, while the generated-input consumer waits for replanning.</summary>
    [Fact]
    public async Task PreparationIncludesManagedToolButNotProductAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        await SetupAsync(fixture.Root);
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root), new ResourceAdapter())
            .CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            { BuildAll = true, Roots = ["Root.csproj"], IsolateVariantOutputs = true, NoRestore = true }, default);
        Assert.True(plan.RequiresReplanning);
        PlannedAction native = Assert.Single(plan.Actions, action => action.Worker == "Command");
        PlannedAction tool = Assert.Single(plan.Actions, action => action.Worker == "MSBuild" && action.ProjectPath == "Tool.csproj");
        PlannedAction dependency = Assert.Single(plan.Actions, action => action.Worker == "MSBuild" && action.ProjectPath == "ToolDependency.csproj");
        Assert.Contains(dependency.Id, tool.PrerequisiteIds);
        Assert.Equal("Tool.csproj", tool.ProjectPath);
        Assert.Contains(tool.Id, native.PrerequisiteIds);
        Assert.All(plan.Actions, action => Assert.All(action.PrerequisiteIds, id => Assert.Contains(plan.Actions, candidate => candidate.Id == id)));
        Assert.DoesNotContain(plan.Actions, action => action.ProjectPath == "Owner.csproj" && action.Worker == "MSBuild");
    }

    /// <summary>Readiness uses the same bound tool identity as execution and converges after the producer runs.</summary>
    [Fact]
    public async Task BoundGeneratorExecutionConvergesAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        await SetupAsync(fixture.Root);
        string tool = Path.Combine(fixture.Root, "Tool.csproj");
        File.WriteAllText(tool, File.ReadAllText(tool).Replace("</Project>", "<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><Compile Include='ToolProgram.cs'/></ItemGroup></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "ToolProgram.cs"), "System.IO.File.WriteAllText(args[0], \"public class GeneratedBinding {}\");");
        var source = new GitBuildSource(fixture.Root);
        var planner = new BuildPlanner(fixture.Root, Dotnet, source, new ResourceAdapter());
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        {
            BuildAll = true,
            Roots = ["Root.csproj"],
            IsolateVariantOutputs = true,
            Properties = ImmutableDictionary<string, string>.Empty.Add("LumyteSamplePlatform", "Browser")
        };
        var executor = new PlanExecutor(fixture.Root, dotnetPath: Dotnet, source: source, nativeWorker: new NativeBuildWorker());
        BuildPlan preparation = await planner.CreateAsync(request, default);
        Assert.True(preparation.RequiresReplanning);
        await executor.ExecuteAsync(preparation, preparation.Actions.Select(action => action.Id).ToImmutableArray(), default);
        BuildPlan ready = await planner.CreateAsync(request, default);
        Assert.False(ready.RequiresReplanning);
        Assert.All(ready.Actions.Where(action => action.Worker == "MSBuild"), action => Assert.Equal("Browser", action.Properties["LumyteSamplePlatform"]));
        await executor.ExecuteAsync(ready, ready.Actions.Select(action => action.Id).ToImmutableArray(), default);
        BuildPlan warm = await planner.CreateAsync(request, default);
        Assert.False(warm.RequiresReplanning);
        Assert.Equal(Assert.Single(ready.Actions, action => action.Worker == "Command").InputKey, Assert.Single(warm.Actions, action => action.Worker == "Command").InputKey);
    }

    private static async Task SetupAsync(string root)
    {
        File.Delete(Path.Combine(root, "a.csproj"));
        File.WriteAllText(Path.Combine(root, "A.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='fixture'/></Properties><Project Path='Root.csproj'/><Project Path='Owner.csproj'/><Project Path='Tool.csproj'/><Project Path='ToolDependency.csproj'/></Solution>");
        const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultNoneItems>false</EnableDefaultNoneItems><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>";
        string rootReferences = "<ProjectReference Include='Owner.csproj'/>";
        File.WriteAllText(Path.Combine(root, "Root.csproj"), "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup>" + rootReferences + "</ItemGroup></Project>");
        string toolReferences = "<ProjectReference Include='Tool.csproj' ReferenceOutputAssembly='false'/>";
        File.WriteAllText(Path.Combine(root, "Owner.csproj"), "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup>" + toolReferences + "</ItemGroup></Project>");
        File.WriteAllText(Path.Combine(root, "Tool.csproj"), "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup><DefineConstants>$(DefineConstants);$(Flavor)</DefineConstants></PropertyGroup><ItemGroup><AdditionalFiles Include='One.txt' Condition=\"'$(Flavor)' == 'One'\"/></ItemGroup></Project>");
        File.WriteAllText(Path.Combine(root, "ToolDependency.csproj"), "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "</Project>");
        string toolFile = Path.Combine(root, "Tool.csproj");
        File.WriteAllText(toolFile, File.ReadAllText(toolFile).Replace("</Project>", "<ItemGroup><ProjectReference Include='ToolDependency.csproj'/></ItemGroup></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(root, "One.txt"), "One");
        Directory.CreateDirectory(Path.Combine(root, "native"));
        File.WriteAllText(Path.Combine(root, "native/input.txt"), "native input");
        await BuildPlanner.RunAsync("git", root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", root, default, "add", ".");
        await BuildPlanner.RunAsync("git", root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "variant fixture");
    }

    private sealed class ResourceAdapter : IProjectBuildAdapter
    {
        public Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string evaluationRoot, string project,
            IReadOnlyDictionary<string, string> effectiveProperties, JsonElement evaluation, CancellationToken cancellationToken)
        {
            if (Path.GetFileName(project) != "Owner.csproj") { return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([]); }
            string source = Path.Combine(evaluationRoot, "native");
            var definition = new NativeBuildDefinition("resource", "Command", evaluationRoot, project, source, "Release", "any",
                new Dictionary<string, string> { ["Executable"] = Dotnet, ["PrerequisiteProjects"] = "[\"Tool.csproj\"]", ["Arguments"] = "[\"{tool:Tool.csproj}\",\"{output}/Generated.cs\"]", ["OutputFiles"] = "{\"resource\":\"Generated.cs\"}" },
                [new("input", source, true, Directory.GetFiles(source))], [], [new("resource", "Artifact", ["Compile"], true, "Generated.cs")]);
            return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([definition]);
        }
    }
}
