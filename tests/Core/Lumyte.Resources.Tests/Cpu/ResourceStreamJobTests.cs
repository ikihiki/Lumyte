using Lumyte.Execution;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies that streaming uses the configured CPU jobs and cooperative host.</summary>
public sealed partial class ResourceStreamJobTests
{
    /// <summary>Opening, refilling, seeking and reader cleanup only execute through pumped jobs.</summary>
    [Fact]
    public void CooperativeReaderLifecycleRequiresPumping()
    {
        using Host host = new();
        using ResourceReference<Factory> reference = host.Complete(host.Manager.RetainAsync(_key).AsTask());
        Task<ResourceStreamSession<int>> opening = host.OpenAsync();
        Assert.Equal(0, host.State.Opened);
        Assert.False(opening.IsCompleted);
        ResourceStreamSession<int> session = host.Track(host.Complete(opening));
        int[] values = new int[4];
        Assert.Equal(4, session.ReadAvailable(values));
        int reads = host.State.Reads;
        Thread.Sleep(20);
        Assert.Equal(reads, host.State.Reads);
        host.Until(() => host.State.Reads > reads);
        Assert.Equal(4, session.ReadAvailable(values));
        Assert.Equal(new[] { 4, 5, 6, 7 }, values);

        Task seeking = session.SeekAsync(20).AsTask();
        Assert.Equal(0, host.State.Seeks);
        host.Complete(seeking);
        Assert.Equal(1, host.State.Seeks);
        Assert.Equal(4, session.ReadAvailable(values));
        Assert.Equal(new[] { 20, 21, 22, 23 }, values);

        Task disposal = session.DisposeAsync().AsTask();
        Assert.Equal(0, host.State.Disposed);
        host.Complete(disposal);
        Assert.Equal(1, host.State.Disposed);
        Assert.All(host.State.Calls, call => Assert.NotNull(call.Context));
        Assert.All(host.State.Calls, call => Assert.Equal(Environment.CurrentManagedThreadId, call.Thread));
    }

    /// <summary>An external I/O completion queues the decoder continuation for the host to pump.</summary>
    [Fact]
    public void AsynchronousReaderContinuationRequiresPumping()
    {
        var state = new State { ReadGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        using Host host = new(state: state);
        Task<ResourceStreamSession<int>> opening = host.OpenAsync();
        host.Until(() => state.Reads == 1);
        Assert.False(opening.IsCompleted);
        state.ReadGate.SetResult();
        Thread.Sleep(20);
        Assert.Equal(0, state.Decoded);
        ResourceStreamSession<int> session = host.Track(host.Complete(opening));
        Assert.Equal(1, state.Decoded);
        Assert.Equal(4, session.ReadAvailable(new int[4]));
        Assert.All(state.Calls, call => Assert.NotNull(call.Context));
        Assert.All(state.Calls, call => Assert.Equal(Environment.CurrentManagedThreadId, call.Thread));
    }

    /// <summary>A full stream buffer suspends its job without occupying the single CPU execution slot.</summary>
    [Fact]
    public void FullProducerLeavesCpuAvailableForAnotherResource()
    {
        using Host host = new();
        _ = host.Track(host.Complete(host.OpenAsync()));
        int reads = host.State.Reads;
        using ResourceReference<Factory> other = host.Complete(host.Manager.RetainAsync(new ResourceKey<Factory>("other")).AsTask());
        Assert.Equal(2, host.State.Builds);
        Assert.Equal(reads, host.State.Reads);
    }

    /// <summary>Slow synchronous readers yield between blocks instead of filling every block in one host turn.</summary>
    [Fact]
    public void SlowReaderYieldsBetweenBlocks()
    {
        using Host host = new(state: new State { DecodeMilliseconds = 3 });
        Task<ResourceStreamSession<int>> opening = host.OpenAsync(new ResourceStreamOptions { BlockSize = 4, MaxBufferedBlocks = 8 });
        host.Until(() => host.State.Reads != 0);
        Assert.Equal(1, host.State.Reads);
        _ = host.Track(host.Complete(opening));
    }

    /// <summary>Seek and cleanup observe the old producer before reserving the only workflow slot again.</summary>
    [Fact]
    public void SingleAdmissionSlotSupportsSeekAndDisposal()
    {
        using Host host = new(capacity: 1);
        using ResourceReference<Factory> reference = host.Complete(host.Manager.RetainAsync(_key).AsTask());
        ResourceStreamSession<int> session = host.Track(host.Complete(host.OpenAsync()));
        host.Complete(session.SeekAsync(12).AsTask());
        Assert.Equal(12UL, session.Position);
        host.Complete(session.DisposeAsync().AsTask());
        Assert.Equal(1, host.State.Seeks);
        Assert.Equal(1, host.State.Disposed);
    }

    /// <summary>A refused producer completes opening with the admission error and releases its ownership.</summary>
    [Fact]
    public void AdmissionFailureDoesNotHangOrRetainAnUnopenedSession()
    {
        using Host host = new(capacity: 1);
        using ResourceReference<Factory> reference = host.Complete(host.Manager.RetainAsync(_key).AsTask());
        ResourceStreamSession<int> first = host.Track(host.Complete(host.OpenAsync()));
        Task<ResourceStreamSession<int>> rejected = host.OpenAsync();
        host.Until(() => rejected.IsCompleted);
        Assert.Throws<ExecutionQueueFullException>(() => rejected.GetAwaiter().GetResult());
        Assert.Equal(1, host.State.Opened);
        host.Complete(first.DisposeAsync().AsTask());
        reference.Dispose();
        host.Complete(host.Manager.TrimAsync().AsTask());
        host.Complete(host.Manager.DisposeAsync().AsTask());
    }

    /// <summary>Canceling a queued producer returns its buffer, lease and only admission without opening a reader.</summary>
    [Fact]
    public void CancelingQueuedOpenReturnsOwnershipAndAdmission()
    {
        using Host host = new(capacity: 1);
        using ResourceReference<Factory> reference = host.Complete(host.Manager.RetainAsync(_key).AsTask());
        ulong baseline = host.CommittedBytes;
        using var cancellation = new CancellationTokenSource();
        Task<ResourceStreamSession<int>> opening = host.OpenAsync(cancellationToken: cancellation.Token);
        Assert.Equal(1, host.Default.Streams);
        Assert.Equal(0, host.State.Opened);
        Assert.False(opening.IsCompleted);
        cancellation.Cancel();
        host.Until(() => opening.IsCompleted);
        Assert.ThrowsAny<OperationCanceledException>(() => opening.GetAwaiter().GetResult());
        Assert.Equal(0, host.State.Opened);
        Assert.Equal(0, host.State.Disposed);
        Assert.Equal(baseline, host.CommittedBytes);

        ResourceStreamSession<int> replacement = host.Track(host.Complete(host.OpenAsync()));
        host.Complete(replacement.DisposeAsync().AsTask());
        reference.Dispose();
        Assert.Equal(1, host.Complete(host.Manager.TrimAsync().AsTask()));
        host.Complete(host.Manager.DisposeAsync().AsTask());
    }

    /// <summary>Canceling post-seek prefetch faults the session and joins the job before admitting replacement work.</summary>
    [Fact]
    public void CancelingSeekJoinsProducerAndFaultsReads()
    {
        var state = new State { SeekReadGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        using Host host = new(capacity: 1, state: state);
        using ResourceReference<Factory> reference = host.Complete(host.Manager.RetainAsync(_key).AsTask());
        ResourceStreamSession<int> session = host.Track(host.Complete(host.OpenAsync()));
        using var cancellation = new CancellationTokenSource();
        Task seeking = session.SeekAsync(12, cancellation.Token).AsTask();
        host.Until(() => state.Seeks == 1 && state.Reads == 2);
        Assert.False(seeking.IsCompleted);
        cancellation.Cancel();
        Thread.Sleep(20);
        Assert.False(seeking.IsCompleted);
        host.Until(() => seeking.IsCompleted);
        Assert.ThrowsAny<OperationCanceledException>(() => seeking.GetAwaiter().GetResult());
        Assert.ThrowsAny<OperationCanceledException>(() => session.ReadAvailable(new int[4]));
        host.Complete(session.DisposeAsync().AsTask());
        Assert.Equal(1, state.Disposed);

        ResourceStreamSession<int> replacement = host.Track(host.Complete(host.OpenAsync()));
        Assert.Equal(2, state.Opened);
        Assert.Equal(4, replacement.ReadAvailable(new int[4]));
    }

    /// <summary>The factory's configured runtime controls all session jobs, including cleanup.</summary>
    [Fact]
    public void FactoryRuntimeSelectsStreamingExecutor()
    {
        using Host host = new(useOverride: true);
        ResourceStreamSession<int> session = host.Track(host.Complete(host.OpenAsync()));
        Assert.Equal(0, host.Default.Streams);
        Assert.Equal(1, host.Override.Streams);
        host.Complete(session.SeekAsync(12).AsTask());
        host.Complete(session.DisposeAsync().AsTask());
        Assert.Equal(0, host.Default.Streams);
        Assert.Equal(3, host.Override.Streams);
    }
}
