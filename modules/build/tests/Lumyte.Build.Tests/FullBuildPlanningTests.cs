using System.Collections.Immutable;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Checks full-root planning without treating the graph as one cache entry.</summary>
public sealed class FullBuildPlanningTests
{
    private static string Dotnet => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root ? Path.Combine(root, "dotnet") : "dotnet");

    /// <summary>Full mode selects unchanged roots but preserves independent keys after a source edit.</summary>
    [Fact]
    public async Task IndependentRootsKeepIndependentKeysAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), Project("A.cs"));
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), Project("B.cs"));
        File.WriteAllText(Path.Combine(fixture.Root, "A.cs"), "public class A {} ");
        File.WriteAllText(Path.Combine(fixture.Root, "B.cs"), "public class B {} ");
        string solution = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='b.csproj'/></Solution>"));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, IsolateVariantOutputs = true };
        BuildPlan before = await planner.CreateAsync(request, default);
        Assert.Equal(2, before.Actions.Count(a => a.Kind == ActionKind.Build));
        File.WriteAllText(Path.Combine(fixture.Root, "A.cs"), "public class A { public int Value => 1; }");
        BuildPlan after = await planner.CreateAsync(request, default);
        Assert.Equal(Key(before, "b.csproj"), Key(after, "b.csproj"));
        Assert.NotEqual(Key(before, "a.csproj"), Key(after, "a.csproj"));
        BuildPlan selected = await planner.CreateAsync(request with { Roots = ["b.csproj"] }, default);
        Assert.Equal("b.csproj", Assert.Single(selected.Actions).ProjectPath);
    }

    /// <summary>Explicit all-tests selection verifies unchanged test roots without changing ordinary compile-only plans.</summary>
    [Fact]
    public async Task FullTestSelectionVerifiesUnchangedRootsAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), Project("A.cs").Replace("</PropertyGroup>", "<IsTestProject>true</IsTestProject></PropertyGroup>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "A.cs"), "public class A {} ");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, Roots = ["a.csproj"] };
        BuildPlan compileOnly = await planner.CreateAsync(request, default);
        Assert.DoesNotContain(compileOnly.Actions, action => action.Kind == ActionKind.Verify);
        BuildPlan tests = await planner.CreateAsync(request with { VerifyAllRequestedTests = true }, default);
        Assert.Equal("a.csproj", Assert.Single(tests.Actions.Where(action => action.Kind == ActionKind.Verify)).ProjectPath);
        Assert.Equal(new[] { "a.csproj" }, tests.SelectedRootProjects.ToArray());
    }

    /// <summary>Runtime deployment edges follow evaluated reference intent, not every build prerequisite.</summary>
    [Theory]
    [InlineData("", true)]
    [InlineData("ReferenceOutputAssembly='false'", false)]
    [InlineData("Private='false'", false)]
    [InlineData("OutputItemType='Analyzer'", false)]
    public async Task DeploymentEdgesExcludeToolOnlyReferencesAsync(string metadata, bool deploy)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), Project("A.cs").Replace("</Project>", "<ItemGroup><ProjectReference Include='b.csproj' " + metadata + "/></ItemGroup></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), Project("B.cs"));
        File.WriteAllText(Path.Combine(fixture.Root, "A.cs"), "public class A {} ");
        File.WriteAllText(Path.Combine(fixture.Root, "B.cs"), "public class B {} ");
        string solution = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='b.csproj'/></Solution>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root)).CreateAsync(
            new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, Roots = ["a.csproj"], IsolateVariantOutputs = true }, default);
        PlannedAction root = Assert.Single(plan.Actions.Where(action => action.ProjectPath == "a.csproj"));
        PlannedAction dependency = Assert.Single(plan.Actions.Where(action => action.ProjectPath == "b.csproj"));
        Assert.Contains(dependency.Id, root.PrerequisiteIds);
        Assert.Equal(deploy, root.DeploymentPrerequisiteIds.Contains(dependency.Id));
    }

    /// <summary>Evaluated copy-local changes invalidate consumer identity even when no source file changes.</summary>
    [Fact]
    public async Task EvaluatedDeploymentMetadataInvalidatesConsumerKeyAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string variable = "LUMYTE_REFERENCE_" + Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), Project("A.cs").Replace("</Project>", "<ItemGroup><ProjectReference Include='b.csproj' Private='$(" + variable + ")'/></ItemGroup></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), Project("B.cs"));
        File.WriteAllText(Path.Combine(fixture.Root, "A.cs"), "public class A {} ");
        File.WriteAllText(Path.Combine(fixture.Root, "B.cs"), "public class B {} ");
        string solution = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='b.csproj'/></Solution>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, Roots = ["a.csproj"], IsolateVariantOutputs = true };
        try
        {
            Environment.SetEnvironmentVariable(variable, "true");
            BuildPlan before = await planner.CreateAsync(request, default);
            Environment.SetEnvironmentVariable(variable, "false");
            BuildPlan after = await planner.CreateAsync(request, default);
            Assert.NotEqual(Key(before, "a.csproj"), Key(after, "a.csproj"));
            Assert.NotEmpty(Assert.Single(before.Actions.Where(action => action.ProjectPath == "a.csproj")).DeploymentPrerequisiteIds);
            Assert.Empty(Assert.Single(after.Actions.Where(action => action.ProjectPath == "a.csproj")).DeploymentPrerequisiteIds);
            PlannedAction oldRoot = Assert.Single(before.Actions.Where(action => action.ProjectPath == "a.csproj"));
            InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() =>
                new Lumyte.Build.Execution.MSBuildWorker(fixture.Root, Dotnet).PrepareInvocationAsync(before, oldRoot));
            Assert.Contains("deployment metadata changed", error.Message, StringComparison.Ordinal);
        }
        finally { Environment.SetEnvironmentVariable(variable, null); }
    }

    /// <summary>Only explicit adapter properties are queried; ambient environment values stay out of evaluation JSON.</summary>
    [Fact]
    public async Task EvaluationQueriesOnlyDeclaredPropertiesAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", "<ExplicitAdapterValue>declared</ExplicitAdapterValue></PropertyGroup>", StringComparison.Ordinal));
        string environmentName = "LUMYTE_UNDECLARED_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(environmentName, "must-not-be-returned");
        try
        {
            var planner = new BuildPlanner(fixture.Root, Dotnet, adapter: new ExplicitPropertyAdapter());
            System.Text.Json.JsonElement result = await planner.EvaluateProjectAsync(fixture.Root, project, new Dictionary<string, string>());
            System.Text.Json.JsonElement properties = result.GetProperty("Properties");
            Assert.Equal("declared", properties.GetProperty("ExplicitAdapterValue").GetString());
            Assert.False(properties.TryGetProperty(environmentName, out _));
            Assert.False(properties.TryGetProperty("*", out _));
        }
        finally { Environment.SetEnvironmentVariable(environmentName, null); }
    }

    /// <summary>Unselected reference exceptions are verified by the independent complete graph, not treated as absent references.</summary>
    [Fact]
    public async Task SelectedRootsDoNotInvalidateUnobservedReferenceExceptionsAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string definition = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(definition, File.ReadAllText(definition).Replace("</Solution>", "<Project Path='b.csproj'><Properties Name='Lumyte.Project'><Property Name='AllowInternalReference:c.csproj' Value='Explicit fixture dependency'/></Properties></Project></Solution>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), Project("B.cs").Replace("</Project>", "<ItemGroup><ProjectReference Include='c.csproj'/></ItemGroup></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "c.csproj"), Project("C.cs"));
        File.WriteAllText(Path.Combine(fixture.Root, "C.slnx"), "<Solution><Properties Name='Lumyte.Module'><Property Name='SchemaVersion' Value='1'/><Property Name='Id' Value='c'/></Properties><Project Path='c.csproj'/></Solution>");
        File.WriteAllText(Path.Combine(fixture.Root, "A.cs"), "public class A {}");
        File.WriteAllText(Path.Combine(fixture.Root, "B.cs"), "public class B {}");
        File.WriteAllText(Path.Combine(fixture.Root, "C.cs"), "public class C {}");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture");
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        BuildPlan plan = await planner.CreateAsync(new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        { BuildAll = true, Roots = ["a.csproj"] }, default);
        Assert.Equal("a.csproj", Assert.Single(plan.Actions).ProjectPath);
        Assert.Equal(3, (await planner.ReadBoundaryGraphAsync()).Count);
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), Project("B.cs"));
        await Assert.ThrowsAsync<InvalidDataException>(() => planner.ReadBoundaryGraphAsync());
    }

    /// <summary>Restoring a planned sibling cannot overwrite its consumer's assets with the dependency's packages.</summary>
    [Fact]
    public async Task IsolatedRestorePreservesSiblingConsumerPackagesAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), Project("A.cs").Replace("</Project>", "<ItemGroup><ProjectReference Include='b.csproj'/><PackageReference Include='xunit' Version='2.9.3'/></ItemGroup></Project>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), Project("B.cs"));
        File.WriteAllText(Path.Combine(fixture.Root, "A.cs"), "public class A { public void Check() { Xunit.Assert.Equal(42, B.Answer); } }");
        File.WriteAllText(Path.Combine(fixture.Root, "B.cs"), "public static class B { public static int Answer => 42; }");
        File.WriteAllText(Path.Combine(fixture.Root, ".gitignore"), "artifacts/\n");
        string solution = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='b.csproj'/></Solution>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture");
        var source = new GitBuildSource(fixture.Root);
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, source).CreateAsync(
            new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, Roots = ["a.csproj"], IsolateVariantOutputs = true }, default);
        await new Execution.PlanExecutor(fixture.Root, dotnetPath: Dotnet, source: source)
            .ExecuteAsync(plan, plan.Actions.Select(action => action.Id).ToImmutableArray(), default);
        foreach (PlannedAction action in plan.Actions)
        {
            string assets = Path.Combine(Path.GetFullPath(action.Properties["BaseIntermediateOutputPath"], fixture.Root), "project.assets.json");
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(assets));
            Assert.Equal(Path.Combine(fixture.Root, action.ProjectPath), document.RootElement.GetProperty("project").GetProperty("restore").GetProperty("projectPath").GetString());
        }
    }

    private sealed class ExplicitPropertyAdapter : IProjectBuildAdapter
    {
        public IReadOnlyCollection<string> EvaluationPropertyNames => ["ExplicitAdapterValue"];
        public Task<IReadOnlyList<Lumyte.Build.Native.NativeBuildDefinition>> ReadAsync(string evaluationRoot, string project,
            IReadOnlyDictionary<string, string> effectiveProperties, System.Text.Json.JsonElement evaluation, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Lumyte.Build.Native.NativeBuildDefinition>>([]);
    }

    /// <summary>Cold compilation can feed the first no-build publication without a prior publication artifact.</summary>
    [Fact]
    public async Task ColdCompileFeedsFirstNoBuildPublicationAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", "<DefaultItemExcludes>$(DefaultItemExcludes);artifacts/**</DefaultItemExcludes></PropertyGroup>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(fixture.Root, ".gitignore"), "artifacts/\n");
        File.WriteAllText(Path.Combine(fixture.Root, "Class.cs"), "public class A {}");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        var source = new GitBuildSource(fixture.Root);
        var planner = new BuildPlanner(fixture.Root, Dotnet, source);
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        { BuildAll = true, Roots = ["a.csproj"], IsolateVariantOutputs = true };
        BuildPlan cold = await planner.CreateAsync(request, default);
        Assert.Contains(cold.ToolchainInputs, input => input.Path.EndsWith("Roslyn/bincore/csc.dll", StringComparison.Ordinal) && input.ContentHash is not null);
        await new Execution.PlanExecutor(fixture.Root, dotnetPath: Dotnet, source: source).ExecuteAsync(cold, cold.Actions.Select(action => action.Id).ToImmutableArray(), default);
        string baseObj = Path.GetFullPath(Assert.Single(cold.Actions).Properties["BaseIntermediateOutputPath"], fixture.Root);
        Directory.Delete(baseObj, true);
        var counting = new PreparationCountingWorker(new Execution.MSBuildWorker(fixture.Root, Dotnet));
        await new Execution.PlanExecutor(fixture.Root, dotnetPath: Dotnet, source: source, worker: counting)
            .ExecuteAsync(cold, cold.Actions.Select(action => action.Id).ToImmutableArray(), default);
        Assert.Equal(0, counting.BuildCalls);
        Assert.Equal(1, counting.RestoreCalls);
        Assert.True(File.Exists(Path.Combine(baseObj, "project.assets.json")));
        BuildPlan prepared = await planner.CreateAsync(request with { NoRestore = true, MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt }, default);
        Assert.Equal(Key(cold, "a.csproj"), Key(prepared, "a.csproj"));
        prepared = prepared with { Actions = prepared.Actions.Select(action => action with { Affected = false }).ToImmutableArray() };
        await new Execution.PlanExecutor(fixture.Root, dotnetPath: Dotnet, source: source).ExecuteAsync(prepared, prepared.Actions.Select(action => action.Id).ToImmutableArray(), default);
        Assert.Equal(0, counting.BuildCalls);
        Assert.Equal(1, counting.RestoreCalls);
        var worker = new Execution.MSBuildWorker(fixture.Root, Dotnet);
        (IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment) invocation = await worker.PrepareInvocationAsync(prepared, Assert.Single(prepared.Actions));
        string output = Path.Combine(fixture.Root, "artifacts/publish");
        Assert.False(Directory.Exists(output));
        await Execution.ProcessRunner.RunAsync(Dotnet, new[] { "publish" }.Concat(invocation.Arguments).Concat(["--no-build", "--no-restore", "-o", output]), fixture.Root, default, invocation.Environment);
        Assert.True(File.Exists(Path.Combine(output, "a.dll")));
    }

    /// <summary>Full builds evaluate only current requested roots, including newly added uncommitted projects.</summary>
    [Fact]
    public async Task UncommittedRootDoesNotRequireAnOldGraphVariantAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), "<Project/>");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "dummy ownership baseline");
        File.WriteAllText(Path.Combine(fixture.Root, "b.csproj"), Project("B.cs"));
        File.WriteAllText(Path.Combine(fixture.Root, "B.cs"), "public class B {}");
        string solution = Path.Combine(fixture.Root, "A.slnx");
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='b.csproj'/></Solution>", StringComparison.Ordinal));
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        BuildPlan plan = await planner.CreateAsync(new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
        { BuildAll = true, Roots = ["b.csproj"], IsolateVariantOutputs = true }, default);
        Assert.Equal("b.csproj", Assert.Single(plan.Actions).ProjectPath);
    }

    /// <summary>A valid producer covers only its own artifacts, never unrelated opaque native files.</summary>
    [Fact]
    public async Task NativeProducerDoesNotWaiveUnrelatedOpaqueAssetAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><Content Include='artifacts/known.so'/><Content Include='artifacts/unknown.so'/></ItemGroup></Project>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root), new KnownNativeAdapter());
        NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => planner.CreateAsync(
            new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, Roots = ["a.csproj"] }, default));
        Assert.Contains("Opaque native asset has no declared producer: artifacts/unknown.so", error.Message);
        Assert.DoesNotContain("Opaque native asset has no declared producer: artifacts/known.so", error.Message);
    }

    private sealed class KnownNativeAdapter : IProjectBuildAdapter
    {
        public Task<IReadOnlyList<Lumyte.Build.Native.NativeBuildDefinition>> ReadAsync(string evaluationRoot, string project,
            IReadOnlyDictionary<string, string> effectiveProperties, System.Text.Json.JsonElement evaluation, CancellationToken cancellationToken)
        {
            var definition = new Lumyte.Build.Native.NativeBuildDefinition("known", "Command", evaluationRoot, project, evaluationRoot,
                "Release", "any", new Dictionary<string, string> { ["Executable"] = Dotnet, ["OriginalOutputs"] = "[\"artifacts/known.so\"]" }, [], [], []);
            return Task.FromResult<IReadOnlyList<Lumyte.Build.Native.NativeBuildDefinition>>([definition]);
        }
    }

    private sealed class PreparationCountingWorker(Execution.MSBuildWorker inner) : Execution.IBuildActionWorker, Execution.IBuildPreparationWorker
    {
        public int BuildCalls { get; private set; }
        public int RestoreCalls { get; private set; }
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
        {
            BuildCalls++;
            return inner.ExecuteAsync(plan, action, cancellationToken);
        }
        public Task RestoreAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
        {
            RestoreCalls++;
            return inner.RestoreAsync(plan, action, cancellationToken);
        }
    }

    /// <summary>Evaluated environment-driven compiler settings invalidate otherwise identical source keys.</summary>
    [Fact]
    public async Task EvaluatedCompilerConstantsParticipateInKeyAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string environmentName = "LUMYTE_CONSTANTS_" + Guid.NewGuid().ToString("N");
        string project = Path.Combine(fixture.Root, "a.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", "<DefineConstants>$(" + environmentName + ")</DefineConstants></PropertyGroup>", StringComparison.Ordinal));
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "baseline");
        var planner = new BuildPlanner(fixture.Root, Dotnet, new GitBuildSource(fixture.Root));
        var request = new PlanningRequest("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing) { BuildAll = true, Roots = ["a.csproj"] };
        try
        {
            Environment.SetEnvironmentVariable(environmentName, "FIRST");
            BuildPlan first = await planner.CreateAsync(request, default);
            Environment.SetEnvironmentVariable(environmentName, "SECOND");
            BuildPlan second = await planner.CreateAsync(request, default);
            Assert.NotEqual(Key(first, "a.csproj"), Key(second, "a.csproj"));
        }
        finally { Environment.SetEnvironmentVariable(environmentName, null); }
    }

    /// <summary>Tool byte changes invalidate even a validation-only execution without compiling anything.</summary>
    [Fact]
    public async Task ToolchainInputsAreRevalidatedWithoutActionsAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        string tool = Path.Combine(fixture.Root, "artifacts/tool.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(tool)!);
        File.WriteAllText(tool, "first");
        InputFile input = Assert.Single(Fingerprint.Capture(fixture.Root, [tool])) with { Path = tool };
        var plan = new BuildPlan(1, "base", "head", Fingerprint.Compute([]), []) { ToolchainInputs = [input] };
        var executor = new Execution.PlanExecutor(fixture.Root);
        await executor.ExecuteAsync(plan, [], default);
        File.WriteAllText(tool, "second");
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => executor.ExecuteAsync(plan, [], default));
        Assert.Contains("Toolchain input changed", error.Message);
    }

    private static string Key(BuildPlan plan, string project) => Assert.Single(plan.Actions, a => a.ProjectPath == project && a.Kind == ActionKind.Build).InputKey;
    private static string Project(string source) => $"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><EnableDefaultNoneItems>false</EnableDefaultNoneItems></PropertyGroup><ItemGroup><Compile Include='{source}'/></ItemGroup></Project>";
}
