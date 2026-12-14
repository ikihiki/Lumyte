using System.Globalization;
using Lumyte.Memory;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Checks transient ownership and publication guarantees while reclamation is batched.</summary>
public sealed partial class ResourcePerformanceLifetimeTests
{
    /// <summary>Completed build work no longer retains its temporary payload through a live output.</summary>
    /// <param name="scenario">The source, dependency, callback or disposable ownership path.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CompletedBuildWorkReleasesManagedPayload(int scenario)
    {
        using RetentionProbe probe = CreateRetentionProbe(scenario);
        Assert.Equal(scenario == 1 ? 1 : 0, probe.TrimmedInputs);
        Assert.Equal(scenario < 2 ? 1 : 0, probe.State.SnapshotDisposals);
        Assert.Equal(scenario >= 2 ? 1 : 0, probe.State.CleanupCalls);
        Assert.Equal(0, probe.State.RootReleases);
        Assert.False(IsAliveAfterCollection(probe.State.Payload!));
        Assert.True(probe.Reference.IsAvailable);
        GC.KeepAlive(probe);
    }

    /// <summary>Disposable cleanup preserves reverse ownership order and retries only incomplete releases.</summary>
    /// <returns>Completion of build cleanup and failed and successful resident cleanup.</returns>
    [Fact]
    public async Task DisposableCleanupPreservesOrderAndRetryAsync()
    {
        await using MemoryManager memory = new();
        List<string> calls = [];
        Stage stage = new(
            context =>
            {
                context.RegisterCleanup(new LoggedDisposable(calls, "resident-first"), ResourceDependencyLifetime.Resident);
                context.RegisterCleanup(new LoggedDisposable(calls, "resident-retry", 1), ResourceDependencyLifetime.Resident);
                context.RegisterCleanup(new LoggedDisposable(calls, "resident-last"), ResourceDependencyLifetime.Resident);
                context.RegisterCleanup(new LoggedDisposable(calls, "build-first"));
                context.RegisterCleanup(new LoggedDisposable(calls, "build-last"));
                return new Output("root");
            },
            _ =>
            {
                calls.Add("output");
                return ValueTask.CompletedTask;
            });
        await using ResourceManager manager = new("disposable-cleanup", new EmptySource(), [stage], memory, new InlineRuntime());
        ResourceReference<Output> reference = await manager.RetainAsync(new ResourceKey<Output>("asset"));
        Assert.Equal(["build-last", "build-first"], calls);

        reference.Dispose();
        await Assert.ThrowsAsync<AggregateException>(async () => await manager.TrimAsync());
        Assert.Equal(["build-last", "build-first", "output", "resident-last", "resident-retry"], calls);
        Assert.Equal(1, await manager.TrimAsync());
        Assert.Equal(["build-last", "build-first", "output", "resident-last", "resident-retry", "resident-retry", "resident-first"], calls);
        Assert.Equal(0, await manager.TrimAsync());
    }

    /// <summary>Independent reclaimable outputs leave one publication while older snapshots keep their values pinned.</summary>
    /// <returns>Completion of batched reclamation and snapshot release.</returns>
    [Fact]
    public async Task BulkTrimPreservesCapturedPublicationAsync()
    {
        await using MemoryManager memory = new();
        List<Output> outputs = [];
        Stage stage = new(context =>
        {
            Output output = new(context.Address.Subresource);
            outputs.Add(output);
            return output;
        });
        await using ResourceManager manager = new("bulk-trim", new EmptySource(), [stage], memory, new InlineRuntime());
        ResourceReference<Output> original = await manager.RetainAsync(new ResourceKey<Output>("asset", "original"));
        using ResourceSnapshot captured = manager.CaptureSnapshot();
        ulong capturedVersion = captured.PublicationVersion;
        original.Dispose();
        for (int index = 0; index < 32; index++)
        {
            using ResourceReference<Output> added = await manager.RetainAsync(new ResourceKey<Output>("asset", index.ToString(CultureInfo.InvariantCulture)));
            Assert.False(added.TryPin(out ResourceLease<Output>? unexpected, captured));
            Assert.Null(unexpected);
        }

        ulong beforeTrim = manager.PublicationVersion;
        Assert.Equal(32, await manager.TrimAsync());
        Assert.Equal(beforeTrim + 1, manager.PublicationVersion);
        Assert.Equal(capturedVersion, captured.PublicationVersion);
        Assert.Equal(0, outputs[0].ReleaseCount);
        Assert.All(outputs.Skip(1), output => Assert.Equal(1, output.ReleaseCount));

        captured.Dispose();
        Assert.Equal(1, await manager.TrimAsync());
        Assert.All(outputs, output => Assert.Equal(1, output.ReleaseCount));
    }

    /// <summary>Cancellation of a reserved reclamation wave leaves unstarted entries available for later cleanup.</summary>
    /// <returns>Completion of cancellation and resumed reclamation.</returns>
    [Fact]
    public async Task CanceledTrimCanResumeWithoutRepeatingCompletedCleanupAsync()
    {
        await using MemoryManager memory = new();
        List<Output> outputs = [];
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int releaseStarts = 0;
        Stage stage = new(
            context =>
            {
                Output output = new(context.Address.Subresource);
                outputs.Add(output);
                return output;
            },
            async _ =>
            {
                if (Interlocked.Increment(ref releaseStarts) == 1)
                {
                    entered.SetResult();
                    await resume.Task;
                }
            });
        await using ResourceManager manager = new("cancel-trim", new EmptySource(), [stage], memory, new InlineRuntime());
        for (int index = 0; index < 16; index++)
        {
            using ResourceReference<Output> reference = await manager.RetainAsync(new ResourceKey<Output>("asset", index.ToString(CultureInfo.InvariantCulture)));
        }

        using CancellationTokenSource cancellation = new();
        Task<int> trimming = manager.TrimAsync(cancellation.Token).AsTask();
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            cancellation.Cancel();
        }
        finally
        {
            resume.TrySetResult();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await trimming.WaitAsync(TimeSpan.FromSeconds(10)));
        await manager.TrimAsync();
        Assert.Equal(16, releaseStarts);
        Assert.All(outputs, output => Assert.Equal(1, output.ReleaseCount));
        Assert.Equal(0, await manager.TrimAsync());
    }
}
