using System.Collections.Immutable;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;
namespace Lumyte.Build.Tests;

/// <summary>Represents executor tests for the build engine.</summary>
public sealed class ExecutorTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "executor-tests-" + Guid.NewGuid());
    /// <summary>Performs executor tests for the build operation.</summary>
    public ExecutorTests()
    {
        Directory.CreateDirectory(_root);
    }

    PlannedAction Action(string id = "a", ActionKind kind = ActionKind.Build) => new(id, kind, "test.csproj", "Release", Fingerprint.Hash(id), [], []) { OutputDirectories = ["bin/Release"] };
    BuildPlan Plan(params PlannedAction[] actions) => new(1, "base", "head", Fingerprint.Compute([]), actions.ToImmutableArray());
    sealed class Worker(string root) : IBuildActionWorker
    {
        public int Count;
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken token) { Count++; Directory.CreateDirectory(Path.Combine(root, "bin/Release")); File.WriteAllText(Path.Combine(root, "bin/Release/a"), "output"); return Task.CompletedTask; }
    }
    /// <summary>Verifies builds once and restores deleted output.</summary>
    [Fact]
    public async Task BuildsOnceAndRestoresDeletedOutputAsync()
    {
        var w = new Worker(_root); var executor = new PlanExecutor(_root, worker: w); BuildPlan p = Plan(Action());
        await executor.ExecuteAsync(p, ["a"], default); Directory.Delete(Path.Combine(_root, "bin"), true); await executor.ExecuteAsync(p, ["a"], default); Assert.Equal(1, w.Count);
    }
    /// <summary>Allows a caller to forbid restore for a saved plan without changing its receipt identity.</summary>
    [Fact]
    public async Task InvocationNoRestoreDoesNotStartSdkOnCacheHitAsync()
    {
        BuildPlan plan = Plan(Action());
        await new PlanExecutor(_root, worker: new Worker(_root)).ExecuteAsync(plan, ["a"], default);
        Directory.Delete(Path.Combine(_root, "bin"), true);
        string forbidden = Path.Combine(_root, "sdk-must-not-be-started");
        var worker = new MSBuildWorker(_root, forbidden, noRestore: true);
        await new PlanExecutor(_root, dotnetPath: forbidden, worker: worker).ExecuteAsync(plan, ["a"], default);
        Assert.Equal("output", File.ReadAllText(Path.Combine(_root, "bin/Release/a")));
    }
    /// <summary>Rechecks input state after waiting for the cache lock, before restoring any output.</summary>
    [Fact]
    public async Task InputChangedWhileWaitingCannotReplaceOutputsAsync()
    {
        File.WriteAllText(Path.Combine(_root, "source"), "original");
        ImmutableArray<InputFile> inputs = Fingerprint.Capture(_root, ["source"]);
        BuildPlan plan = Plan(Action()) with { Inputs = inputs, InputFingerprint = Fingerprint.Compute(inputs) };
        await new PlanExecutor(_root, worker: new Worker(_root)).ExecuteAsync(plan, ["a"], default);
        File.WriteAllText(Path.Combine(_root, "bin/Release/a"), "prior output");
        var source = new LockObservedSource();
        using IDisposable lease = await new ArtifactStore(_root).AcquireAsync(default);
        Task execution = new PlanExecutor(_root, worker: new Worker(_root), source: source).ExecuteAsync(plan, ["a"], default);
        await source.Observed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        File.WriteAllText(Path.Combine(_root, "source"), "changed while waiting");
        lease.Dispose();
        await Assert.ThrowsAsync<InvalidDataException>(() => execution);
        Assert.Equal("prior output", File.ReadAllText(Path.Combine(_root, "bin/Release/a")));
    }
    private sealed class LockObservedSource : IRepositorySource
    {
        public TaskCompletionSource Observed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<RepositorySnapshot> PrepareAsync(PlanningRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<RepositoryState> ReadStateAsync(CancellationToken cancellationToken)
        {
            Observed.TrySetResult();
            return Task.FromResult(new RepositoryState("head", ["source"]));
        }
    }

    /// <summary>Verifies verify never reused.</summary>
    [Fact]
    public async Task VerifyNeverReusedAsync()
    {
        var w = new Worker(_root); var e = new PlanExecutor(_root, worker: w); BuildPlan p = Plan(Action(kind: ActionKind.Verify)); await e.ExecuteAsync(p, ["a"], default); await e.ExecuteAsync(p, ["a"], default); Assert.Equal(2, w.Count);
    }
    /// <summary>Verifies strict missing fails without worker.</summary>
    [Fact]
    public async Task StrictMissingFailsWithoutWorkerAsync()
    {
        var w = new Worker(_root); var e = new PlanExecutor(_root, worker: w); await Assert.ThrowsAsync<InvalidOperationException>(() => e.ExecuteAsync(Plan(Action() with { Affected = false }) with { MissingArtifacts = MissingArtifactPolicy.RequirePrebuilt }, ["a"], default)); Assert.Equal(0, w.Count);
    }
    /// <summary>Verifies missing external prerequisite does not build.</summary>
    [Fact]
    public async Task MissingExternalPrerequisiteDoesNotBuildAsync()
    {
        var w = new Worker(_root); var e = new PlanExecutor(_root, worker: w); await Assert.ThrowsAsync<InvalidOperationException>(() => e.ExecuteAsync(Plan(Action("a"), Action("b") with { PrerequisiteIds = ["a"] }), ["b"], default)); Assert.Equal(0, w.Count);
    }
    /// <summary>Verifies cycles and duplicates fail before effects.</summary>
    [Fact]
    public async Task CyclesAndDuplicatesFailBeforeEffectsAsync()
    {
        var w = new Worker(_root); var e = new PlanExecutor(_root, worker: w); await Assert.ThrowsAsync<InvalidDataException>(() => e.ExecuteAsync(Plan(Action() with { PrerequisiteIds = ["a"] }), ["a"], default)); await Assert.ThrowsAsync<InvalidDataException>(() => e.ExecuteAsync(Plan(Action(), Action()), ["a"], default)); Assert.Equal(0, w.Count);
    }
    /// <summary>Verifies stale inputs fail before effects.</summary>
    [Fact]
    public async Task StaleInputsFailBeforeEffectsAsync()
    {
        File.WriteAllText(Path.Combine(_root, "source"), "before"); ImmutableArray<InputFile> inputs = Fingerprint.Capture(_root, ["source"]); BuildPlan p = Plan(Action()) with { Inputs = inputs, InputFingerprint = Fingerprint.Compute(inputs) }; File.WriteAllText(Path.Combine(_root, "source"), "after"); var w = new Worker(_root); await Assert.ThrowsAsync<InvalidDataException>(() => new PlanExecutor(_root, worker: w).ExecuteAsync(p, ["a"], default)); Assert.Equal(0, w.Count);
    }
    /// <summary>Rejects inputs changed during a build before the original key can be populated.</summary>
    /// <param name="newInput">Whether the worker adds an input rather than editing an existing one.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MutationDuringBuildCannotPopulateCacheAsync(bool newInput)
    {
        BuildPlan plan = await GitPlanAsync();
        string source = Path.Combine(_root, newInput ? "new-source.cs" : "source");
        var mutating = new MutatingWorker(_root, source);
        await Assert.ThrowsAsync<InvalidDataException>(() => new PlanExecutor(_root, worker: mutating, source: new GitBuildSource(_root)).ExecuteAsync(plan, ["a"], default));
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries", plan.Actions[0].InputKey)));
    }
    sealed class MutatingWorker(string root, string input) : IBuildActionWorker
    {
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.Combine(root, "bin/Release"));
            File.WriteAllText(Path.Combine(root, "bin/Release/a"), "output");
            File.WriteAllText(input, "changed during compilation");
            return Task.CompletedTask;
        }
    }
    sealed class FailingWorker : IBuildActionWorker
    {
        public Task ExecuteAsync(BuildPlan plan, PlannedAction action, CancellationToken cancellationToken) => throw new InvalidOperationException("failed build");
    }
    /// <summary>Verifies failed build does not populate cache.</summary>
    [Fact]
    public async Task FailedBuildDoesNotPopulateCacheAsync()
    {
        BuildPlan p = Plan(Action()); await Assert.ThrowsAsync<InvalidOperationException>(() => new PlanExecutor(_root, worker: new FailingWorker()).ExecuteAsync(p, ["a"], default));
        var w = new Worker(_root); await new PlanExecutor(_root, worker: w).ExecuteAsync(p, ["a"], default); Assert.Equal(1, w.Count);
    }
    /// <summary>Verifies modified fingerprint fails before effects.</summary>
    [Fact]
    public async Task ModifiedFingerprintFailsBeforeEffectsAsync()
    {
        var w = new Worker(_root);
        await Assert.ThrowsAsync<InvalidDataException>(() => new PlanExecutor(_root, worker: w).ExecuteAsync(Plan(Action()) with { InputFingerprint = Fingerprint.Hash("tampered") }, ["a"], default));
        Assert.Equal(0, w.Count);
    }
    /// <summary>Verifies a Git-identified plan cannot execute without a repository reader.</summary>
    [Fact]
    public async Task GitPlanWithoutReaderFailsBeforeEffectsAsync()
    {
        BuildPlan plan = await GitPlanAsync(); var worker = new Worker(_root);
        await Assert.ThrowsAnyAsync<Exception>(() => new PlanExecutor(_root, worker: worker).ExecuteAsync(plan, ["a"], default));
        Assert.Equal(0, worker.Count);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts")));
    }
    /// <summary>Verifies a non-Git manual plan remains executable with the root source adapter.</summary>
    [Fact]
    public async Task NonGitManualPlanWithRootSourceExecutesAsync()
    {
        var worker = new Worker(_root);
        BuildPlan plan = Plan(Action()) with { HeadCommit = "" };
        await new PlanExecutor(_root, worker: worker, source: new GitBuildSource(_root)).ExecuteAsync(plan, ["a"], default);
        Assert.Equal(1, worker.Count);
    }
    async Task<BuildPlan> GitPlanAsync()
    {
        await ProcessRunner.RunAsync("git", ["init", "--quiet"], _root, default);
        File.WriteAllText(Path.Combine(_root, "source"), "before");
        await ProcessRunner.RunAsync("git", ["add", "source"], _root, default);
        await ProcessRunner.RunAsync("git", ["-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "--quiet", "-m", "initial"], _root, default);
        string head = (await ProcessRunner.RunAsync("git", ["rev-parse", "HEAD"], _root, default)).Trim();
        ImmutableArray<InputFile> inputs = Fingerprint.Capture(_root, ["source"]);
        return Plan(Action()) with { HeadCommit = head, Inputs = inputs, InputFingerprint = Fingerprint.Compute(inputs) };
    }
    /// <summary>Verifies new untracked input fails before effects.</summary>
    [Fact]
    public async Task NewUntrackedInputFailsBeforeEffectsAsync()
    {
        BuildPlan plan = await GitPlanAsync(); File.WriteAllText(Path.Combine(_root, "new-source.cs"), "new"); var w = new Worker(_root);
        await Assert.ThrowsAsync<InvalidDataException>(() => new PlanExecutor(_root, worker: w, source: new GitBuildSource(_root)).ExecuteAsync(plan, ["a"], default)); Assert.Equal(0, w.Count);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts")));
    }
    /// <summary>Verifies changed head fails before effects.</summary>
    [Fact]
    public async Task ChangedHeadFailsBeforeEffectsAsync()
    {
        BuildPlan plan = await GitPlanAsync();
        await ProcessRunner.RunAsync("git", ["-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "--quiet", "--allow-empty", "-m", "changed"], _root, default);
        var w = new Worker(_root); await Assert.ThrowsAsync<InvalidDataException>(() => new PlanExecutor(_root, worker: w, source: new GitBuildSource(_root)).ExecuteAsync(plan, ["a"], default)); Assert.Equal(0, w.Count);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts")));
    }
    /// <summary>Verifies native action cannot fall back to managed worker.</summary>
    [Fact]
    public async Task NativeActionCannotFallBackToManagedWorkerAsync()
    {
        var w = new Worker(_root);
        await Assert.ThrowsAsync<NotSupportedException>(() => new PlanExecutor(_root, worker: w).ExecuteAsync(Plan(Action() with { Worker = "CMake" }), ["a"], default));
        Assert.Equal(0, w.Count);
    }
    /// <summary>Verifies loaded engine output is rejected before effects.</summary>
    [Fact]
    public async Task LoadedEngineOutputIsRejectedBeforeEffectsAsync()
    {
        string enginePath = Path.GetFullPath(typeof(PlanExecutor).Assembly.Location);
        string liveDirectory = Path.GetDirectoryName(enginePath)!;
        string repository = Path.GetPathRoot(enginePath)!;
        string output = Path.GetRelativePath(repository, liveDirectory).Replace('\\', '/');
        var w = new Worker(_root);
        BuildPlan plan = Plan(Action() with { OutputDirectories = [output] });
        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => new PlanExecutor(repository, cacheRoot: Path.Combine(_root, "cache"), worker: w).ExecuteAsync(plan, ["a"], default));
        Assert.Contains("running build assembly", exception.Message);
        Assert.Equal(0, w.Count); Assert.True(File.Exists(enginePath));
        Assert.False(Directory.Exists(Path.Combine(_root, "cache")));
    }
    /// <summary>Verifies reference removal executes debug dependency and release consumer.</summary>
    [Fact]
    public async Task ReferenceRemovalExecutesDebugDependencyAndReleaseConsumerAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><EnableDefaultNoneItems>false</EnableDefaultNoneItems><BaseOutputPath>bin/$(Flavor)/</BaseOutputPath><IntermediateOutputPath>obj/$(Flavor)/$(Configuration)/</IntermediateOutputPath></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(fixture.Root, "consumer.csproj"), "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><EnableDefaultNoneItems>false</EnableDefaultNoneItems><BaseOutputPath>bin/consumer/</BaseOutputPath><IntermediateOutputPath>obj/consumer/</IntermediateOutputPath></PropertyGroup><ItemGroup><ProjectReference Include='a.csproj' AdditionalProperties='Flavor=Chosen' GlobalPropertiesToRemove='RuntimeIdentifier;SelfContained;Configuration' /></ItemGroup></Project>");
        string solution = Path.Combine(fixture.Root, "A.slnx"); File.WriteAllText(solution, File.ReadAllText(solution).Replace("</Solution>", "<Project Path='consumer.csproj'/></Solution>"));
        await ProcessRunner.RunAsync("git", ["init", "-q"], fixture.Root, default);
        await ProcessRunner.RunAsync("git", ["add", "."], fixture.Root, default);
        await ProcessRunner.RunAsync("git", ["-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "initial"], fixture.Root, default);
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        File.AppendAllText(Path.Combine(fixture.Root, "consumer.csproj"), "\n");
        BuildPlan plan = await new BuildPlanner(fixture.Root, dotnet, new GitBuildSource(fixture.Root)).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
        PlannedAction dependency = Assert.Single(plan.Actions.Where(a => a.ProjectPath == "a.csproj" && a.Properties.ContainsKey("Flavor")));
        Assert.Equal("Debug", dependency.Properties["Configuration"]);
        PlannedAction consumer = Assert.Single(plan.Actions.Where(a => a.ProjectPath == "consumer.csproj"));
        await new PlanExecutor(fixture.Root, dotnetPath: dotnet, source: new GitBuildSource(fixture.Root)).ExecuteAsync(plan, [dependency.Id, consumer.Id], default);
        Assert.True(File.Exists(Path.Combine(fixture.Root, "bin/Chosen/Debug/net10.0/a.dll")));
        Assert.True(File.Exists(Path.Combine(fixture.Root, "bin/consumer/Release/net10.0/consumer.dll")));
    }
    /// <summary>Performs unsafe cache paths fail without rebuilding asynchronously, observing cancellation.</summary>
    /// <param name="symlink">The symlink used by this operation.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnsafeCachePathsFailWithoutRebuildingAsync(bool symlink)
    {
        PlannedAction action = Action(); BuildPlan plan = Plan(action); var w = new Worker(_root); var executor = new PlanExecutor(_root, worker: w);
        await executor.ExecuteAsync(plan, ["a"], default); Assert.Equal(1, w.Count);
        string entry = Path.Combine(_root, "artifacts/build/cache/entries", action.InputKey);
        string file = Path.Combine(entry, "files/bin/Release/a");
        if (symlink) { File.Delete(file); File.CreateSymbolicLink(file, Path.Combine(_root, "bin/Release/a")); }
        else
        {
            string manifestPath = Path.Combine(entry, "manifest.json");
            ArtifactManifest manifest = System.Text.Json.JsonSerializer.Deserialize<Lumyte.Build.Artifacts.ArtifactManifest>(File.ReadAllText(manifestPath))!;
            File.WriteAllText(manifestPath, System.Text.Json.JsonSerializer.Serialize(manifest with { Files = [new("bin/../../outside", manifest.Files[0].Hash)] }));
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => executor.ExecuteAsync(plan, ["a"], default));
        Assert.Equal(1, w.Count); Assert.Equal("output", File.ReadAllText(Path.Combine(_root, "bin/Release/a")));
        Assert.True(Directory.Exists(entry));
    }
    /// <summary>Verifies semicolon property is literal and cannot override execution guard.</summary>
    [Fact]
    public async Task SemicolonPropertyIsLiteralAndCannotOverrideExecutionGuardAsync()
    {
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        File.WriteAllText(Path.Combine(_root, "test.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            <Target Name="AssertGuard" BeforeTargets="BeforeBuild"><Error Condition="'$(LumytePlanExecution)' != 'true'" Text="Execution guard overridden" /></Target></Project>
            """);
        const string Value = "ONE;LumytePlanExecution=false;%3B";
        string output = await ProcessRunner.RunAsync(dotnet, ["msbuild", "test.csproj", "-getProperty:SampleValue,LumytePlanExecution", "-p:LumytePlanExecution=true", "-p:SampleValue=" + MSBuildWorker.EscapeProperty(Value)], _root, default);
        using var document = System.Text.Json.JsonDocument.Parse(output);
        Assert.Equal(Value, document.RootElement.GetProperty("Properties").GetProperty("SampleValue").GetString());
        Assert.Equal("true", document.RootElement.GetProperty("Properties").GetProperty("LumytePlanExecution").GetString());
        PlannedAction action = Action() with { Properties = System.Collections.Immutable.ImmutableDictionary<string, string>.Empty.Add("SampleValue", Value) };
        await new MSBuildWorker(_root, dotnet).ExecuteAsync(Plan(action), action, default);
        Assert.True(File.Exists(Path.Combine(_root, "bin/Release/net10.0/test.dll")));
    }
    /// <summary>Verifies nested dotnet build inherits active project guard.</summary>
    [Fact]
    public async Task NestedDotnetBuildInheritsActiveProjectGuardAsync()
    {
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_ROOT") is { } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        File.WriteAllText(Path.Combine(_root, "guard.targets"), """
            <Project><Target Name="RejectUnplannedCompile" BeforeTargets="CoreCompile">
            <Error Condition="'$(LUMYTE_PLAN_EXECUTION)' == '1' and '$(MSBuildProjectFullPath)' != '$(LUMYTE_PLAN_PROJECT)'" Text="Unplanned nested compile" />
            </Target></Project>
            """);
        Directory.CreateDirectory(Path.Combine(_root, "sibling"));
        File.WriteAllText(Path.Combine(_root, "sibling/sibling.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><Import Project="../guard.targets" /></Project>
            """);
        File.WriteAllText(Path.Combine(_root, "test.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
            <Import Project="guard.targets" /><Target Name="NestedBuild" AfterTargets="Build"><Exec Command="dotnet build sibling/sibling.csproj --nologo" /></Target></Project>
            """);
        PlannedAction action = Action();
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => new MSBuildWorker(_root, dotnet).ExecuteAsync(Plan(action), action, default));
        Assert.Contains("Unplanned nested compile", error.Message);
        Assert.False(File.Exists(Path.Combine(_root, "sibling/bin/Debug/net10.0/sibling.dll")));
    }
    /// <summary>Performs dispose for the build operation.</summary>
    public void Dispose() => Directory.Delete(_root, true);
}
