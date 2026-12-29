using System.Text.Json;
using Lumyte.Build.Hosting;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Verifies native producer tools bind to the exact owning managed variant's evaluated edges.</summary>
public sealed class NativeToolVariantBindingTests
{
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root ? Path.Combine(root, "dotnet") : "dotnet");

    /// <summary>Distinct owner variants each select their own unique direct tool reference.</summary>
    [Fact]
    public async Task NativeToolsBindPerOwnerVariantAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        await SetupAsync(fixture.Root, ambiguous: false);
        BuildPlan plan = await Planner(fixture.Root).CreateAsync(Request(), default);
        Assert.Equal(2, plan.Actions.Count(action => action.Worker == "Command"));
        foreach (PlannedAction owner in plan.Actions.Where(action => action.Kind == ActionKind.Build && action.Worker == "MSBuild" && action.ProjectPath == "Owner.csproj"))
        {
            PlannedAction native = Assert.Single(plan.Actions, action => action.Worker == "Command" && owner.PrerequisiteIds.Contains(action.Id));
            PlannedAction tool = Assert.Single(plan.Actions, action => action.ProjectPath == "Tool.csproj" && action.Worker == "MSBuild" && native.PrerequisiteIds.Contains(action.Id));
            Assert.Equal(owner.Properties["Flavor"], tool.Properties["Flavor"]);
            Assert.Contains(tool.Id, owner.PrerequisiteIds);
            NativeBuildDefinition payload = JsonSerializer.Deserialize<NativeBuildDefinition>(native.Payload!)!;
            Assert.Equal(tool.InputKey, JsonSerializer.Deserialize<Dictionary<string, string>>(payload.Options["PrerequisiteKeys"])!["Tool.csproj"]);
            Assert.Equal(tool.Id, JsonSerializer.Deserialize<Dictionary<string, string>>(payload.Options["PrerequisiteActionIds"])!["Tool.csproj"]);
            NativeBuildDefinition consumer = Assert.Single(JsonSerializer.Deserialize<NativeBuildDefinition[]>(owner.Payload!)!);
            Assert.Equal(native.InputKey, NativeBuildWorker.GetInputKey(consumer));
        }
    }

    /// <summary>A single owner with two direct variants of the requested tool remains genuinely ambiguous.</summary>
    [Fact]
    public async Task AmbiguousDirectToolVariantsStillFailAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        await SetupAsync(fixture.Root, ambiguous: true);
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => Planner(fixture.Root).CreateAsync(Request(), default));
        Assert.Contains("Ambiguous or missing evaluated native tool reference", error.Message);
    }

    /// <summary>Tool changes invalidate only their bound native variant, not another owner's tool.</summary>
    [Fact]
    public async Task NativeKeyChangesOnlyForItsBoundToolVariantAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        await SetupAsync(fixture.Root, ambiguous: false);
        BuildPlanner planner = Planner(fixture.Root);
        BuildPlan before = await planner.CreateAsync(Request(), default);
        File.WriteAllText(Path.Combine(fixture.Root, "One.txt"), "changed only for One");
        BuildPlan after = await planner.CreateAsync(Request(), default);
        Assert.NotEqual(NativeFor(before, "One").InputKey, NativeFor(after, "One").InputKey);
        Assert.Equal(NativeFor(before, "Two").InputKey, NativeFor(after, "Two").InputKey);
    }

    private static PlannedAction NativeFor(BuildPlan plan, string flavor)
    {
        PlannedAction owner = Assert.Single(plan.Actions, action => action.Worker == "MSBuild" && action.Kind == ActionKind.Build && action.ProjectPath == "Owner.csproj" && action.Properties["Flavor"] == flavor);
        return Assert.Single(plan.Actions, action => action.Worker == "Command" && owner.PrerequisiteIds.Contains(action.Id));
    }

    private static BuildPlanner Planner(string root) => new(root, Dotnet, new GitBuildSource(root), new ResourceAdapter());
    private static PlanningRequest Request() => new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
    { BuildAll = true, Roots = ["Root.csproj"], IsolateVariantOutputs = true, NoRestore = true };

    private static async Task SetupAsync(string root, bool ambiguous)
    {
        File.Delete(Path.Combine(root, "a.csproj"));
        File.WriteAllText(Path.Combine(root, "A.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='fixture'/></Properties><Project Path='Root.csproj'/><Project Path='Owner.csproj'/><Project Path='Tool.csproj'/></Solution>");
        const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultNoneItems>false</EnableDefaultNoneItems><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>";
        string rootReferences = "<ProjectReference Include='Owner.csproj' AdditionalProperties='Flavor=One'/>"
            + (ambiguous ? "" : "<ProjectReference Include='Owner.csproj' AdditionalProperties='Flavor=Two'/>");
        File.WriteAllText(Path.Combine(root, "Root.csproj"), "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup>" + rootReferences + "</ItemGroup></Project>");
        string toolReferences = ambiguous
            ? "<ProjectReference Include='Tool.csproj' ReferenceOutputAssembly='false' AdditionalProperties='Flavor=One'/><ProjectReference Include='Tool.csproj' ReferenceOutputAssembly='false' AdditionalProperties='Flavor=Two'/>"
            : "<ProjectReference Include='Tool.csproj' ReferenceOutputAssembly='false'/>";
        File.WriteAllText(Path.Combine(root, "Owner.csproj"), "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup>" + toolReferences + "</ItemGroup></Project>");
        File.WriteAllText(Path.Combine(root, "Tool.csproj"), "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<PropertyGroup><DefineConstants>$(DefineConstants);$(Flavor)</DefineConstants></PropertyGroup><ItemGroup><AdditionalFiles Include='One.txt' Condition=\"'$(Flavor)' == 'One'\"/></ItemGroup></Project>");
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
                new Dictionary<string, string> { ["Executable"] = Dotnet, ["PrerequisiteProjects"] = "[\"Tool.csproj\"]" },
                [new("input", source, true, Directory.GetFiles(source))], [], [new("resource", "Artifact", ["Resource"], true, "resource")]);
            return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([definition]);
        }
    }
}
