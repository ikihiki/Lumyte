using System.Text.Json;
using Lumyte.Build.Hosting;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;
using Lumyte.Build.Shaders;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks structural historical evaluation without invoking provisioning/strict current adapters.</summary>
public sealed class HistoricalAdapterTests
{
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root ? Path.Combine(root, "dotnet") : "dotnet");

    /// <summary>A revision removing malformed shader/test metadata can produce an empty current CPU plan.</summary>
    [Fact]
    public async Task RemovedMalformedHistoricalShaderDoesNotBlockEmptyCpuPlanAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        WriteProject(fixture.Root, test: true, shader: true, resource: "../unsafe");
        await InitializeAsync(fixture.Root);
        WriteProject(fixture.Root, test: false, shader: false);
        await CommitAsync(fixture.Root, "remove malformed shader and all tests");
        var adapter = new RecordingAdapter(fixture.Root);
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root), adapter)
            .CreateAsync(Request(), default);
        Assert.Empty(plan.Actions);
        Assert.Equal(fixture.Root, Assert.Single(adapter.EvaluationRoots));
    }

    /// <summary>Removed Python declarations contribute old inputs without resolving a current executable or inventory.</summary>
    [Theory]
    [InlineData("Runtime")]
    [InlineData("Compile")]
    public async Task RemovedHistoricalPythonDoesNotResolveExecutableAsync(string usage)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        WriteProject(fixture.Root, test: false, shader: false);
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(Path.Combine(fixture.Root, "native/generate.py"), "# historical generator");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>",
            "<ItemGroup><LumytePythonBuild Include='native/generate.py' Id='generator' Artifacts='{&quot;payload&quot;:&quot;generated.bin&quot;}'/>"
            + "<LumyteNativeOutput Include='payload' Build='generator' Origin='Artifact' Usage='" + usage + "'/></ItemGroup></Project>", StringComparison.Ordinal));
        await InitializeAsync(fixture.Root);
        WriteProject(fixture.Root, test: false, shader: false);
        await CommitAsync(fixture.Root, "remove Python declaration");
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root))
            .CreateAsync(new PlanningRequest("HEAD~1", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
        Assert.DoesNotContain(plan.Actions, action => action.Worker is "Python" or "Command");
        Assert.Contains(plan.Actions, action => action.ProjectPath == "a.csproj");
    }

    /// <summary>Malformed current metadata remains an error even with a valid historical baseline.</summary>
    [Fact]
    public async Task CurrentMalformedShaderRemainsStrictAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        WriteProject(fixture.Root, test: true, shader: false);
        await InitializeAsync(fixture.Root);
        WriteProject(fixture.Root, test: true, shader: true, resource: "../unsafe");
        await CommitAsync(fixture.Root, "add malformed current shader");
        var adapter = new RecordingAdapter(fixture.Root);
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root), adapter).CreateAsync(Request(), default));
        Assert.Contains("ResourceName", error.Message);
    }

    /// <summary>Valid current native dependency changes still alter native and managed compilation keys.</summary>
    [Fact]
    public async Task ValidCurrentNativeCompilationKeysStillTrackDependencyChangesAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        WriteProject(fixture.Root, test: true, shader: true);
        await InitializeAsync(fixture.Root);
        string dependency = Path.Combine(fixture.Root, "native/dependency.inc");
        File.WriteAllText(dependency, "second");
        await CommitAsync(fixture.Root, "native dependency edit");
        var adapter = new RecordingAdapter(fixture.Root);
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root), adapter);
        BuildPlan before = await planner.CreateAsync(Request(), default);
        File.WriteAllText(dependency, "third");
        BuildPlan after = await planner.CreateAsync(Request(), default);
        Assert.NotEqual(Assert.Single(before.Actions, action => action.Worker == "Command").InputKey,
            Assert.Single(after.Actions, action => action.Worker == "Command").InputKey);
        Assert.NotEqual(Assert.Single(before.Actions, action => action.Kind == ActionKind.Build && action.Worker == "MSBuild").InputKey,
            Assert.Single(after.Actions, action => action.Kind == ActionKind.Build && action.Worker == "MSBuild").InputKey);
        Assert.All(adapter.EvaluationRoots, root => Assert.Equal(fixture.Root, root));
    }

    /// <summary>Current adapter cancellation and I/O failures are never reclassified as historical diagnostics.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CurrentAdapterFailuresPropagateAsync(bool cancellation)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        WriteProject(fixture.Root, test: true, shader: false);
        await InitializeAsync(fixture.Root);
        File.WriteAllText(Path.Combine(fixture.Root, "Current.cs"), "public class Current {}");
        await CommitAsync(fixture.Root, "current change");
        var adapter = new RecordingAdapter(fixture.Root, cancellation ? new OperationCanceledException("current adapter cancellation") : new IOException("current adapter I/O"));
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root), adapter);
        if (cancellation) { await Assert.ThrowsAsync<OperationCanceledException>(() => planner.CreateAsync(Request(), default)); }
        else { await Assert.ThrowsAsync<IOException>(() => planner.CreateAsync(Request(), default)); }
    }

    private static PlanningRequest Request() => new("HEAD~1", "HEAD", true, MissingArtifactPolicy.BuildMissing) { RequestedCategory = "Cpu" };

    private static void WriteProject(string root, bool test, bool shader, string resource = "valid")
    {
        Directory.CreateDirectory(Path.Combine(root, "native"));
        if (!File.Exists(Path.Combine(root, "native/dependency.inc"))) { File.WriteAllText(Path.Combine(root, "native/dependency.inc"), "first"); }
        File.WriteAllText(Path.Combine(root, "shader.slang"), "// shader");
        File.WriteAllText(Path.Combine(root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultNoneItems>false</EnableDefaultNoneItems><IsTestProject>" + test.ToString().ToLowerInvariant() + "</IsTestProject><LumyteTestCategory>Cpu</LumyteTestCategory></PropertyGroup>"
            + (shader ? "<ItemGroup><SlangShader Include='shader.slang'><ResourceName>" + resource + "</ResourceName></SlangShader></ItemGroup>" : "") + "</Project>");
    }

    private static async Task InitializeAsync(string root)
    {
        await BuildPlanner.RunAsync("git", root, default, "init", "-q");
        await CommitAsync(root, "baseline");
    }

    private static async Task CommitAsync(string root, string message)
    {
        await BuildPlanner.RunAsync("git", root, default, "add", ".");
        await BuildPlanner.RunAsync("git", root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", message);
    }

    private sealed class RecordingAdapter(string canonicalRoot, Exception? failure = null) : IProjectBuildAdapter
    {
        public List<string> EvaluationRoots { get; } = [];
        public Task<IReadOnlyList<NativeBuildDefinition>> ReadAsync(string evaluationRoot, string project,
            IReadOnlyDictionary<string, string> effectiveProperties, JsonElement evaluation, CancellationToken cancellationToken)
        {
            EvaluationRoots.Add(evaluationRoot);
            if (failure is not null) { throw failure; }
            JsonElement.ArrayEnumerator shaders = evaluation.GetProperty("Items").GetProperty("SlangShader").EnumerateArray();
            foreach (JsonElement shader in shaders)
            {
                string resource = shader.GetProperty("ResourceName").GetString()!;
                ShaderNativeWorker.Validate(new ShaderInvocation("shader.slang", resource, "main", "compute", "spirv", []));
                // A callback capable of provisioning must never see the old snapshot.
                if (evaluationRoot != canonicalRoot) { throw new InvalidOperationException("Historical tool provisioning is forbidden."); }
                string source = Path.Combine(evaluationRoot, "native");
                var definition = new NativeBuildDefinition("shader", "Command", evaluationRoot, project, source,
                    "Release", "any", new Dictionary<string, string>
                    {
                        ["Executable"] = Dotnet,
                        ["CoveredImports"] = "[\"tools/shaders/Slang.targets\"]"
                    },
                    [new("dependency", source, true, Directory.GetFiles(source))], [], [new(resource + ".lshader", "Artifact", ["Resource"], true, resource + ".lshader")]);
                return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([definition]);
            }
            return Task.FromResult<IReadOnlyList<NativeBuildDefinition>>([]);
        }
    }
}
