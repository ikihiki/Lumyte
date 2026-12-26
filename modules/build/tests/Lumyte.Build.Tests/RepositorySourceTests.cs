using System.Collections.Immutable;
using Lumyte.Build.Hosting;
using Lumyte.Build.Planning;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Verifies repository providers and their engine-owned snapshot lifetimes.</summary>
public sealed class RepositorySourceTests
{
    private static string Dotnet => Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT")!, "dotnet");

    /// <summary>Verifies planning uses prepared source data without a Git repository and releases its lease.</summary>
    [Fact]
    public async Task PreparedSourcePlansWithoutGitAndReleasesSnapshotAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        var source = new PreparedSource(fixture.Root);
        BuildPlan plan = await new BuildPlanner(fixture.Root, Dotnet, source).CreateAsync(new("base", "head", false, MissingArtifactPolicy.BuildMissing), default);
        Assert.NotEmpty(plan.Actions);
        Assert.Equal(1, source.Released);
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, ".git")));
    }

    /// <summary>Verifies failed or cancelled evaluation still releases the prepared snapshot.</summary>
    /// <param name="cancel">Whether evaluation is cancelled rather than failing.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EvaluationFailureReleasesSnapshotAsync(bool cancel)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        using var cancellation = new CancellationTokenSource();
        var source = new PreparedSource(fixture.Root, cancel ? cancellation : null);
        if (!cancel) { File.WriteAllText(Path.Combine(fixture.Root, "a.csproj"), "<invalid"); }
        await Assert.ThrowsAnyAsync<Exception>(() => new BuildPlanner(fixture.Root, Dotnet, source).CreateAsync(new("base", "head", false, MissingArtifactPolicy.BuildMissing), cancellation.Token));
        Assert.Equal(1, source.Released);
    }

    /// <summary>Verifies disposing a snapshot repeatedly invokes cleanup only once.</summary>
    [Fact]
    public async Task SnapshotCleanupIsIdempotentAsync()
    {
        int released = 0;
        var snapshot = new RepositorySnapshot("base", "head", ".", ".", [], [], () => { released++; return ValueTask.CompletedTask; });
        await snapshot.DisposeAsync(); await snapshot.DisposeAsync();
        Assert.Equal(1, released);
    }

    /// <summary>Verifies the root adapter handles removed and renamed inputs and removes owned snapshots.</summary>
    [Fact]
    public async Task RootAdapterTracksDeletionRenameAndCleansSnapshotsAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        await GitAsync("init", "-q");
        File.WriteAllText(Path.Combine(fixture.Root, "removed.txt"), "removed");
        File.WriteAllText(Path.Combine(fixture.Root, "before.txt"), "renamed");
        await CommitAsync();
        File.Delete(Path.Combine(fixture.Root, "removed.txt"));
        File.Move(Path.Combine(fixture.Root, "before.txt"), Path.Combine(fixture.Root, "after.txt"));
        await CommitAsync();
        var source = new GitBuildSource(fixture.Root);
        RepositorySnapshot snapshot = await source.PrepareAsync(new("HEAD~1", "HEAD", false, MissingArtifactPolicy.BuildMissing), default);
        Assert.Contains("removed.txt", snapshot.ChangedPaths);
        Assert.Contains("before.txt", snapshot.ChangedPaths);
        Assert.Contains("after.txt", snapshot.ChangedPaths);
        Assert.DoesNotContain("removed.txt", snapshot.Inventory);
        string baseline = snapshot.BaseDirectory, head = snapshot.HeadDirectory;
        await snapshot.DisposeAsync();
        Assert.False(Directory.Exists(baseline)); Assert.False(Directory.Exists(head));
        await Assert.ThrowsAnyAsync<Exception>(() => source.PrepareAsync(new("HEAD", "HEAD~1", true, MissingArtifactPolicy.BuildMissing), default));
        await Assert.ThrowsAnyAsync<Exception>(() => source.PrepareAsync(new("HEAD", "--help", false, MissingArtifactPolicy.BuildMissing), default));
        Task<string> GitAsync(params string[] args) => BuildPlanner.RunAsync("git", fixture.Root, default, args);
        async Task CommitAsync()
        {
            await GitAsync("add", "-A");
            await GitAsync("-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", "fixture");
        }
    }

    /// <summary>Does not miss Git-ignored source files included by SDK compile globs.</summary>
    [Fact]
    public async Task RootAdapterIncludesIgnoredCompilationInputsAsync()
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, ".gitignore"), "ignored.cs\nartifacts/\nbin/\nobj/\n");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture");
        File.WriteAllText(Path.Combine(fixture.Root, "ignored.cs"), "public class Ignored {} ");
        var source = new GitBuildSource(fixture.Root);
        await using RepositorySnapshot snapshot = await source.PrepareAsync(new("HEAD", "HEAD", true, MissingArtifactPolicy.BuildMissing), default);
        Assert.Contains("ignored.cs", snapshot.Inventory);
        Assert.Contains("ignored.cs", snapshot.ChangedPaths);
        Assert.Contains("ignored.cs", (await source.ReadStateAsync(default)).Inventory);
    }

    /// <summary>Does not invent a source input for ignored runtime schema metadata, but retains tracked metadata.</summary>
    [Theory]
    [InlineData(".fallout/build.schema.json")]
    [InlineData(".fallout/parameters.json")]
    public async Task IgnoredRuntimeMetadataIsNotAnImplicitCompilationInputAsync(string metadata)
    {
        using var fixture = new ModuleTests.ModuleFixture();
        File.WriteAllText(Path.Combine(fixture.Root, ".gitignore"), ".fallout/\n");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "init", "-q");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", ".");
        await BuildPlanner.RunAsync("git", fixture.Root, default, "-c", "user.name=Fixture", "-c", "user.email=f@example.invalid", "commit", "-qm", "fixture");
        Directory.CreateDirectory(Path.Combine(fixture.Root, ".fallout"));
        File.WriteAllText(Path.Combine(fixture.Root, metadata), "{}");
        var source = new GitBuildSource(fixture.Root);
        Assert.DoesNotContain(metadata, (await source.ReadStateAsync(default)).Inventory);
        await BuildPlanner.RunAsync("git", fixture.Root, default, "add", "-f", metadata);
        Assert.Contains(metadata, (await source.ReadStateAsync(default)).Inventory);
    }

    /// <summary>Verifies Git process invocation remains outside the reusable engine.</summary>
    [Fact]
    public void EngineDoesNotInvokeGit()
    {
        string directory = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(directory, "modules/build/src")))
        {
            directory = Directory.GetParent(directory)?.FullName ?? throw new DirectoryNotFoundException("Repository root not found");
        }
        foreach (string path in Directory.GetFiles(Path.Combine(directory, "modules/build/src"), "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(path);
            Assert.DoesNotContain("\"git\"", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class PreparedSource(string root, CancellationTokenSource? cancellation = null) : IRepositorySource
    {
        public int Released { get; private set; }
        public Task<RepositorySnapshot> PrepareAsync(PlanningRequest request, CancellationToken token)
        {
            cancellation?.Cancel();
            var inventory = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).ToImmutableArray();
            return Task.FromResult(new RepositorySnapshot("base", "head", root, root, ["a.csproj"], inventory, () => { Released++; return ValueTask.CompletedTask; }));
        }
        public Task<RepositoryState> ReadStateAsync(CancellationToken token) => Task.FromResult(new RepositoryState("head", []));
    }
}
