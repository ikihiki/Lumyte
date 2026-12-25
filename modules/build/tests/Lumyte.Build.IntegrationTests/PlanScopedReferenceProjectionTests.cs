using System.Collections.Immutable;
using Lumyte.Build.Execution;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.IntegrationTests;

/// <summary>Checks immutable-plan reference metadata reuse without caching away integrity or source validation.</summary>
public sealed class PlanScopedReferenceProjectionTests
{
    /// <summary>Concurrent owners and property variants query once, repair bytes, and reset for new plans.</summary>
    [Fact]
    public async Task UniqueVariantsReuseQueriesAndRepairGeneratedTargetsAsync()
    {
        using var fixture = new Fixture();
        BuildPlan plan = await fixture.PlanAsync();
        var worker = new MSBuildWorker(fixture.Root, fixture.Dotnet);
        await Task.WhenAll(plan.Actions.Select(action => worker.PrepareInvocationAsync(plan, action)));
        Assert.Equal(5, worker.ReferenceEvaluationCount);
        string directory = Path.Combine(fixture.Root, "artifacts/build/planned-references");
        Dictionary<string, byte[]> expected = Directory.GetFiles(directory).ToDictionary(path => path, File.ReadAllBytes);
        Assert.Equal(5, expected.Count);
        string[] paths = expected.Keys.ToArray();
        DateTime timestamp = File.GetLastWriteTimeUtc(paths[0]);
        File.WriteAllText(paths[0], "tampered target"); File.SetLastWriteTimeUtc(paths[0], timestamp);
        File.Delete(paths[1]);
        foreach (PlannedAction action in plan.Actions) { await worker.PrepareInvocationAsync(plan, action); }
        Assert.Equal(5, worker.ReferenceEvaluationCount);
        foreach ((string path, byte[] bytes) in expected) { Assert.Equal(bytes, File.ReadAllBytes(path)); }
        BuildPlan replanned = plan with { RequiresReplanning = true };
        await new PlanExecutor(fixture.Root, dotnetPath: fixture.Dotnet, source: fixture.Source).ExecuteAsync(replanned, [], default);
        await worker.PrepareInvocationAsync(replanned, fixture.Owner(replanned));
        Assert.Equal(10, worker.ReferenceEvaluationCount);
        BuildPlan changed = await fixture.PlanAsync("changed");
        await worker.PrepareInvocationAsync(changed, fixture.Owner(changed));
        Assert.Equal(15, worker.ReferenceEvaluationCount);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.PrepareInvocationAsync(changed, fixture.Owner(changed), cancelled.Token));
        await worker.PrepareInvocationAsync(changed, fixture.Owner(changed));
        Assert.Equal(15, worker.ReferenceEvaluationCount);
    }

    /// <summary>Unvalidated plans remain one-shot; only successful executor validation enables reuse.</summary>
    [Fact]
    public async Task UnvalidatedPlansDoNotReuseMetadataUntilValidationAsync()
    {
        using var fixture = new Fixture();
        BuildPlan validated = await fixture.PlanAsync();
        BuildPlan plan = validated with { };
        var worker = new MSBuildWorker(fixture.Root, fixture.Dotnet);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        Assert.Equal(10, worker.ReferenceEvaluationCount);
        await new PlanExecutor(fixture.Root, dotnetPath: fixture.Dotnet, source: fixture.Source).ExecuteAsync(plan, [], default);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        Assert.Equal(15, worker.ReferenceEvaluationCount);
    }

    /// <summary>Source and tool failures reject execution and invalidate already queried reference metadata.</summary>
    [Fact]
    public async Task SourceAndToolFailuresInvalidateProjectionReuseAsync()
    {
        using var fixture = new Fixture();
        BuildPlan plan = await fixture.PlanAsync();
        var worker = new MSBuildWorker(fixture.Root, fixture.Dotnet);
        var executor = new PlanExecutor(fixture.Root, dotnetPath: fixture.Dotnet, source: fixture.Source);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        string source = Path.Combine(fixture.Root, "Left/Api.cs"); string original = File.ReadAllText(source);
        File.AppendAllText(source, "// source mutation");
        InvalidDataException sourceError = await Assert.ThrowsAsync<InvalidDataException>(() => executor.ExecuteAsync(plan, [], default));
        Assert.Contains("Stale plan input", sourceError.Message);
        File.WriteAllText(source, original);
        await executor.ExecuteAsync(plan, [], default);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        Assert.Equal(10, worker.ReferenceEvaluationCount);
        string tool = fixture.Root + "-selected-tool"; File.WriteAllText(tool, "tool-v1");
        try
        {
            BuildPlan toolPlan = plan with { ToolchainInputs = plan.ToolchainInputs.Add(new InputFile(tool, Fingerprint.Capture(fixture.Root, [tool]).Single().ContentHash)) };
            await executor.ExecuteAsync(toolPlan, [], default);
            await worker.PrepareInvocationAsync(toolPlan, fixture.Owner(toolPlan));
            File.WriteAllText(tool, "tool-v2");
            InvalidDataException toolError = await Assert.ThrowsAsync<InvalidDataException>(() => executor.ExecuteAsync(toolPlan, [], default));
            Assert.Contains("Toolchain input changed", toolError.Message);
            File.WriteAllText(tool, "tool-v1");
            await executor.ExecuteAsync(toolPlan, [], default);
            await worker.PrepareInvocationAsync(toolPlan, fixture.Owner(toolPlan));
            Assert.Equal(20, worker.ReferenceEvaluationCount);
        }
        finally { File.Delete(tool); }
    }

    /// <summary>A partially evaluated cancelled generation never leaves a poisoned cache or held recursive lock.</summary>
    [UnixProjectionFact]
    public async Task InterruptedGenerationCanBeRetriedWithoutCachedPartialStateAsync()
    {
        if (OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("Unix shell fixture"); }
        using var fixture = new Fixture();
        BuildPlan plan = await fixture.PlanAsync();
        string marker = Path.Combine(fixture.Root, "artifacts/interrupted");
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        string wrapper = Path.Combine(fixture.Root, "artifacts/dotnet-wrapper");
        File.WriteAllText(wrapper, "#!/bin/sh\ncase \"$2\" in */Left.csproj) if test ! -f '" + marker + "'; then : > '" + marker + "'; sleep 10; fi;; esac\nexec '" + fixture.Dotnet + "' \"$@\"\n");
        File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var worker = new MSBuildWorker(fixture.Root, wrapper);
        using var cancellation = new CancellationTokenSource();
        Task pending = worker.PrepareInvocationAsync(plan, fixture.Owner(plan), cancellation.Token);
        async Task WaitForMarkerAsync()
        {
            while (!File.Exists(marker))
            {
                if (pending.IsCompleted) { await pending; throw new InvalidOperationException("Expected an interrupted child query."); }
                await Task.Delay(20);
            }
        }
        try
        {
            await WaitForMarkerAsync().WaitAsync(TimeSpan.FromSeconds(30));
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        }
        finally
        {
            cancellation.Cancel();
            try { await pending; } catch (OperationCanceledException) { }
        }
        int before = worker.ReferenceEvaluationCount;
        await new PlanExecutor(fixture.Root, dotnetPath: fixture.Dotnet, source: fixture.Source).ExecuteAsync(plan, [], default);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        Assert.Equal(before + 5, worker.ReferenceEvaluationCount);
    }

    /// <summary>Projection repair cannot overwrite an external file through a tampered target symlink.</summary>
    [UnixProjectionTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinkedProjectionIsRejectedRatherThanRepairedOutsideRootAsync(bool targetExists)
    {
        if (OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("Unix link fixture"); }
        using var fixture = new Fixture();
        BuildPlan plan = await fixture.PlanAsync();
        var worker = new MSBuildWorker(fixture.Root, fixture.Dotnet);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        string path = Directory.GetFiles(Path.Combine(fixture.Root, "artifacts/build/planned-references"))[0];
        string outside = fixture.Root + "-outside";
        if (targetExists) { File.WriteAllText(outside, "do not overwrite"); }
        File.Delete(path); File.CreateSymbolicLink(path, outside);
        try
        {
            InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => worker.PrepareInvocationAsync(plan, fixture.Owner(plan)));
            Assert.Contains("Symbolic link rejected", error.Message);
            if (targetExists) { Assert.Equal("do not overwrite", File.ReadAllText(outside)); } else { Assert.False(File.Exists(outside)); }
        }
        finally { File.Delete(path); File.Delete(outside); }
    }

    /// <summary>The executable's bytes, not only its path or timestamp, delimit a metadata context.</summary>
    [UnixProjectionFact]
    public async Task ChangedToolContentResetsMetadataAtTheSamePathAsync()
    {
        if (OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("Unix tool fixture"); }
        using var fixture = new Fixture();
        BuildPlan plan = await fixture.PlanAsync();
        string wrapper = Path.Combine(fixture.Root, "artifacts/dotnet-scope"); Directory.CreateDirectory(Path.GetDirectoryName(wrapper)!);
        File.WriteAllText(wrapper, "#!/bin/sh\nexec '" + fixture.Dotnet + "' \"$@\"\n");
        File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var worker = new MSBuildWorker(fixture.Root, wrapper);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        Assert.Equal(5, worker.ReferenceEvaluationCount);
        DateTime timestamp = File.GetLastWriteTimeUtc(wrapper);
        File.AppendAllText(wrapper, "# changed executable content\n"); File.SetLastWriteTimeUtc(wrapper, timestamp);
        await worker.PrepareInvocationAsync(plan, fixture.Owner(plan));
        Assert.Equal(10, worker.ReferenceEvaluationCount);
    }

    private sealed class Fixture : IDisposable
    {
        internal string Root { get; } = Path.Combine(Path.GetTempPath(), "plan-reference-reuse-" + Guid.NewGuid().ToString("N"));
        internal string Dotnet => Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } sdk ? Path.Combine(sdk, "dotnet") : "dotnet";
        internal GitBuildSource Source { get; }
        internal Fixture()
        {
            Directory.CreateDirectory(Root); Source = new GitBuildSource(Root);
            const string Properties = "<PropertyGroup><TargetFramework>net10.0</TargetFramework><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>";
            Write(".gitignore", "artifacts/\n**/bin/\n**/obj/\n"); Write("Directory.Build.rsp", "-nodeReuse:false\n");
            Write("Root/Root.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Left/Left.csproj' AdditionalProperties='Flavor=One'/><ProjectReference Include='../Right/Right.csproj' AdditionalProperties='Flavor=Two'/></ItemGroup></Project>");
            foreach (string name in new[] { "Left", "Right" })
            { Write(name + "/" + name + ".csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "<ItemGroup><ProjectReference Include='../Leaf/Leaf.csproj'/></ItemGroup></Project>"); Write(name + "/Api.cs", "public class " + name + " {}"); }
            Write("Leaf/Leaf.csproj", "<Project Sdk='Microsoft.NET.Sdk'>" + Properties + "</Project>"); Write("Leaf/Api.cs", "public class Leaf {}");
            Write("Module.slnx", "<Solution><Properties Name='Lumyte.Module'><Property Name='Id' Value='fixture'/><Property Name='SchemaVersion' Value='1'/></Properties>" + string.Join("", new[] { "Root", "Left", "Right", "Leaf" }.Select(name => "<Project Path='" + name + "/" + name + ".csproj'/>")) + "</Solution>");
        }
        private void Write(string path, string text)
        { string full = Path.Combine(Root, path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, text); }
        internal PlannedAction Owner(BuildPlan plan) => Assert.Single(plan.Actions, action => action.ProjectPath == "Root/Root.csproj");
        internal async Task<BuildPlan> PlanAsync(string profile = "initial")
        {
            if (!Directory.Exists(Path.Combine(Root, ".git")))
            {
                await ProcessRunner.RunAsync("git", ["init", "-q"], Root, default);
                await ProcessRunner.RunAsync("git", ["add", "."], Root, default);
                await ProcessRunner.RunAsync("git", ["-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "projection fixture"], Root, default);
            }
            BuildPlan plan = await new BuildPlanner(Root, Dotnet, Source).CreateAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing)
            {
                BuildAll = true,
                Roots = ["Root/Root.csproj"],
                IsolateVariantOutputs = true,
                NoRestore = true,
                Properties = ImmutableDictionary<string, string>.Empty.Add("Profile", profile)
            }, default);
            await new PlanExecutor(Root, dotnetPath: Dotnet, source: Source).ExecuteAsync(plan, [], default);
            return plan;
        }
        public void Dispose() => Directory.Delete(Root, true);
    }
}

/// <summary>Reports the Unix-only cancellation subprocess fixture as skipped on other hosts.</summary>
public sealed class UnixProjectionFactAttribute : FactAttribute
{
    /// <summary>Requires a Unix shell for the deterministic interrupted query.</summary>
    public UnixProjectionFactAttribute() { if (OperatingSystem.IsWindows()) { Skip = "Unix shell cancellation fixture"; } }
}

/// <summary>Requires Unix support for dangling and existing file link integrity cases.</summary>
public sealed class UnixProjectionTheoryAttribute : TheoryAttribute
{
    /// <summary>Reports unsupported link hosts rather than omitting the test cases silently.</summary>
    public UnixProjectionTheoryAttribute() { if (OperatingSystem.IsWindows()) { Skip = "Unix projection link fixture"; } }
}
