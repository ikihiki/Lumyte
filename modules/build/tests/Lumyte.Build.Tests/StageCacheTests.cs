using Lumyte.Build.Artifacts;
using Lumyte.Build.Stages;
using Xunit;

namespace Lumyte.Build.Tests;

/// <summary>Verifies common content-addressed stage cache lifecycle and failure behavior.</summary>
public sealed class StageCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lumyte-stage-" + Guid.NewGuid().ToString("N"));
    /// <summary>Creates an isolated source tree.</summary>
    public StageCacheTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        File.WriteAllText(Path.Combine(_root, "src/input"), "first");
    }
    /// <summary>Restores complete outputs and observes directory membership and profile changes.</summary>
    [Fact]
    public async Task RestoresAndInvalidatesByContentAndProfileAsync()
    {
        var cache = new BuildStageCache(_root);
        var stage = new CachedBuildStage("compile-v1", [], ["bin"], new Dictionary<string, string> { ["Configuration"] = "Release" }) { InputDirectories = ["src"] };
        int runs = 0;
        Task Build(CancellationToken _)
        {
            runs++; Directory.CreateDirectory(Path.Combine(_root, "bin"));
            File.WriteAllText(Path.Combine(_root, "bin/result"), runs.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return Task.CompletedTask;
        }
        Assert.False(await cache.ExecuteAsync(stage, Build));
        Directory.Delete(Path.Combine(_root, "bin"), true);
        Assert.True(await cache.ExecuteAsync(stage, Build));
        Assert.Equal(1, runs);
        File.WriteAllText(Path.Combine(_root, "bin/stale"), "old");
        Assert.True(await cache.ExecuteAsync(stage, Build));
        Assert.False(File.Exists(Path.Combine(_root, "bin/stale")));
        File.WriteAllText(Path.Combine(_root, "src/new-input"), "new");
        Assert.False(await cache.ExecuteAsync(stage, Build));
        Assert.False(await cache.ExecuteAsync(stage with { Properties = new Dictionary<string, string> { ["Configuration"] = "Debug" } }, Build));
        Assert.Equal(3, runs);
    }
    /// <summary>Does not discard nested binaries or newly added tool payloads inside repository-local SDKs.</summary>
    [Fact]
    public async Task ToolDirectoriesIncludeNestedBinariesAndMembershipAsync()
    {
        Directory.CreateDirectory(Path.Combine(_root, "artifacts/sdk/bin"));
        Directory.CreateDirectory(Path.Combine(_root, "artifacts/sdk/obj"));
        File.WriteAllText(Path.Combine(_root, "artifacts/sdk/bin/compiler"), "first");
        File.WriteAllText(Path.Combine(_root, "artifacts/sdk/obj/runtime.dll"), "runtime");
        var cache = new BuildStageCache(_root);
        var stage = new CachedBuildStage("tool-payload", [], ["artifacts/result"], new Dictionary<string, string>()) { ToolDirectories = ["artifacts/sdk"] };
        string first = cache.GetKey(stage);
        File.WriteAllText(Path.Combine(_root, "artifacts/sdk/bin/compiler"), "second");
        string second = cache.GetKey(stage);
        Assert.NotEqual(first, second);
        File.WriteAllText(Path.Combine(_root, "artifacts/sdk/obj/new-runtime.dll"), "new runtime");
        Assert.NotEqual(second, cache.GetKey(stage));
        await Assert.ThrowsAsync<InvalidDataException>(() => cache.ExecuteAsync(stage, _ =>
        {
            Directory.CreateDirectory(Path.Combine(_root, "artifacts/result"));
            File.WriteAllText(Path.Combine(_root, "artifacts/result/output"), "result");
            File.WriteAllText(Path.Combine(_root, "artifacts/sdk/bin/new-helper"), "added while building");
            return Task.CompletedTask;
        }));
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries")));
    }

    /// <summary>Rejects complete payload inputs overlapping an output or the mutable cache before effects.</summary>
    /// <param name="tool">The declared payload directory.</param>
    /// <param name="output">The output directory.</param>
    [Theory]
    [InlineData("artifacts/tool", "artifacts/tool/output")]
    [InlineData("artifacts/build", "artifacts/output")]
    public async Task CompleteToolPayloadCannotContainMutableDirectoriesAsync(string tool, string output)
    {
        Directory.CreateDirectory(Path.Combine(_root, tool));
        var stage = new CachedBuildStage("unsafe-tool-payload", [], [output], new Dictionary<string, string>()) { ToolDirectories = [tool] };
        int calls = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => new BuildStageCache(_root).ExecuteAsync(stage, _ =>
        {
            calls++; return Task.CompletedTask;
        }));
        Assert.Equal(0, calls);
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache")));
    }

    /// <summary>Never invokes a missing build operation when prepared outputs are required.</summary>
    [Fact]
    public async Task RequireCachedNeverCompilesOnMissAsync()
    {
        var cache = new BuildStageCache(_root);
        var stage = new CachedBuildStage("publish-v1", ["src/input"], ["artifacts/publish"], new Dictionary<string, string>());
        int calls = 0;
        Task Build(CancellationToken _)
        {
            calls++; Directory.CreateDirectory(Path.Combine(_root, "artifacts/publish"));
            File.WriteAllText(Path.Combine(_root, "artifacts/publish/program"), "published");
            return Task.CompletedTask;
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.ExecuteAsync(stage, Build, requireCached: true));
        Assert.Equal(0, calls);
        await cache.ExecuteAsync(stage, Build);
        Directory.Delete(Path.Combine(_root, "artifacts/publish"), true);
        Assert.True(await cache.ExecuteAsync(stage, Build, requireCached: true));
        Assert.Equal(1, calls);
    }
    /// <summary>Does not cache failed work or work performed against changing inputs.</summary>
    [Fact]
    public async Task FailureAndInputMutationAreNotCachedAsync()
    {
        var cache = new BuildStageCache(_root);
        var stage = new CachedBuildStage("generated-v1", ["src/input"], ["obj/generated"], new Dictionary<string, string>());
        await Assert.ThrowsAsync<IOException>(() => cache.ExecuteAsync(stage, _ => throw new IOException("fixture")));
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries")));
        await Assert.ThrowsAsync<InvalidDataException>(() => cache.ExecuteAsync(stage, _ =>
        {
            Directory.CreateDirectory(Path.Combine(_root, "obj/generated")); File.WriteAllText(Path.Combine(_root, "obj/generated/a"), "partial");
            File.WriteAllText(Path.Combine(_root, "src/input"), "changed-during-build");
            return Task.CompletedTask;
        }));
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts/build/cache/entries")));
    }
    /// <summary>Supports nested different producers and rejects recursive invocation of the same producer.</summary>
    [Fact]
    public async Task KeyedLocksAllowIndependentNestedStagesAsync()
    {
        var cache = new BuildStageCache(_root);
        var outer = new CachedBuildStage("outer", [], ["bin/outer"], new Dictionary<string, string>());
        var inner = new CachedBuildStage("inner", [], ["bin/inner"], new Dictionary<string, string>());
        Task Write(string directory)
        {
            Directory.CreateDirectory(Path.Combine(_root, directory)); File.WriteAllText(Path.Combine(_root, directory, "result"), "valid"); return Task.CompletedTask;
        }
        await cache.ExecuteAsync(outer, async token =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => cache.ExecuteAsync(outer, _ => Task.CompletedTask, token));
            await cache.ExecuteAsync(inner, _ => Write("bin/inner"), token);
            await Write("bin/outer");
        });
        Assert.True(await cache.ExecuteAsync(inner, _ => throw new InvalidOperationException("must not run")));
    }
    /// <summary>Preserves executable permission bits across cache save and restore.</summary>
    [Fact]
    public void ExecutableModeIsPreserved()
    {
        if (OperatingSystem.IsWindows()) { return; }
        Directory.CreateDirectory(Path.Combine(_root, "bin"));
        string executable = Path.Combine(_root, "bin/helper");
        File.WriteAllText(executable, "executable");
        File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        var store = new ArtifactStore(_root);
        string key = new('a', 64);
        store.Save(store.Capture(key, ["bin"]));
        Directory.Delete(Path.Combine(_root, "bin"), true);
        Assert.True(store.TryRestore(key, ["bin"], out _));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute, File.GetUnixFileMode(executable));
    }
    /// <summary>Hashes explicitly declared built-tool dependency directories even inside bin or artifacts.</summary>
    [Fact]
    public async Task ExplicitToolDirectoryDependenciesInvalidateAsync()
    {
        string tools = Path.Combine(_root, "artifacts/tool/bin/Release");
        Directory.CreateDirectory(tools);
        string dependency = Path.Combine(tools, "dependency.dll");
        await File.WriteAllTextAsync(dependency, "first");
        var cache = new BuildStageCache(_root);
        var stage = new CachedBuildStage("generator", [], ["obj/generated"], new Dictionary<string, string>()) { InputDirectories = [tools] };
        int runs = 0;
        Task Build(CancellationToken _)
        {
            runs++; Directory.CreateDirectory(Path.Combine(_root, "obj/generated")); File.WriteAllText(Path.Combine(_root, "obj/generated/result"), "generated"); return Task.CompletedTask;
        }
        await cache.ExecuteAsync(stage, Build);
        Assert.True(await cache.ExecuteAsync(stage, Build));
        await File.WriteAllTextAsync(dependency, "second");
        Assert.False(await cache.ExecuteAsync(stage, Build));
        Assert.Equal(2, runs);
    }
    /// <summary>Serializes different content keys that share one physical output directory.</summary>
    [Fact]
    public async Task DifferentKeysCannotReplaceTheSameOutputConcurrentlyAsync()
    {
        var cache = new BuildStageCache(_root);
        var first = new CachedBuildStage("first", [], ["bin/shared"], new Dictionary<string, string>());
        CachedBuildStage second = first with { Id = "second" };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Task<bool> one = cache.ExecuteAsync(first, async token =>
        {
            entered.SetResult(); await release.Task.WaitAsync(token);
            Directory.CreateDirectory(Path.Combine(_root, "bin/shared"));
            await File.WriteAllTextAsync(Path.Combine(_root, "bin/shared/result"), "first", token);
        }, timeout.Token);
        await entered.Task.WaitAsync(timeout.Token);
        bool secondEntered = false;
        Task<bool> two = cache.ExecuteAsync(second, async token =>
        {
            secondEntered = true;
            await File.WriteAllTextAsync(Path.Combine(_root, "bin/shared/result"), "second", token);
        }, timeout.Token);
        await Task.Delay(100, timeout.Token);
        Assert.False(secondEntered);
        release.SetResult(); await Task.WhenAll(one, two);
        Assert.True(secondEntered);
        Assert.Equal("second", await File.ReadAllTextAsync(Path.Combine(_root, "bin/shared/result"), timeout.Token));
    }
    /// <summary>Removes the temporary fixture.</summary>
    public void Dispose() => Directory.Delete(_root, true);
}
