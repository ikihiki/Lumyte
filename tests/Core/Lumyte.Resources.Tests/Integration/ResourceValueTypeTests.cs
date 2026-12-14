using System.Runtime.CompilerServices;
using Lumyte.Memory;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies value outputs preserve generation ownership.</summary>
public sealed partial class ResourceValueTypeTests
{
    /// <summary>Value source and transform stages share builds, handles and retained content revisions.</summary>
    /// <returns>Completion of construction and ordered release.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task StructOutputsRetainTheirInputAcrossReferencesAndSnapshotsAsync()
    {
        await using MemoryManager memory = new();
        await using ResourceExecutionHost execution = new();
        var state = new TestState();
        await using ResourceManager manager = new(
            "values",
            new UnusedSource(),
            [new InputStage(state), new OutputStage(state)],
            memory,
            execution.Resources);
        var key = new ResourceKey<OutputValue>("asset");
        using ResourceReference<OutputValue> first = await manager.RetainAsync(key);
        using ResourceReference<OutputValue> again = await manager.RetainAsync(key);
        using ResourceLease<OutputValue> firstLease = first.Pin();
        using ResourceLease<OutputValue> secondLease = again.Pin();
        Assert.Same(firstLease.Value.Owner, secondLease.Value.Owner);
        Assert.Equal(1, state.InputBuilds);
        Assert.Equal(1, state.OutputBuilds);
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ResourceHandle<OutputValue>>());
        Assert.Equal(16, Unsafe.SizeOf<ResourceHandle<OutputValue>>());

        ResourceHandle<OutputValue> handle = first.Handle;
        Assert.True(manager.TryRetain(handle, out ResourceReference<OutputValue>? recovered));
        Assert.NotNull(recovered);
        using (recovered)
        using (ResourceLease<OutputValue> lease = recovered.Pin())
        {
            Assert.Same(firstLease.Value.Owner, lease.Value.Owner);
        }

        using ResourceSnapshot snapshot = manager.CaptureSnapshot();
        Assert.True(snapshot.TryPin(handle, out ResourceLease<OutputValue>? retained));
        Assert.NotNull(retained);
        using (retained)
        {
            snapshot.Dispose();
            firstLease.Dispose();
            secondLease.Dispose();
            first.Dispose();
            again.Dispose();
            Assert.False(manager.TryRetain(handle, out _));
            Assert.Equal(0, await manager.TrimAsync());
            Assert.Empty(state.Releases);
            Assert.Equal(42, retained.Value.Owner.Input.Number);
        }

        Assert.Equal(2, await manager.TrimAsync());
        Assert.Equal(["output", "input"], state.Releases);
    }

    /// <summary>Retrying wrapper release reaches the same owner and does not release its dependency early.</summary>
    /// <returns>Completion of failed and successful release attempts.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task StructReleaseFailureRetainsOwnerAndInputUntilRetryAsync()
    {
        await using MemoryManager memory = new();
        await using ResourceExecutionHost execution = new();
        var state = new TestState { FailOutputRelease = true };
        await using ResourceManager manager = new(
            "retry",
            new UnusedSource(),
            [new InputStage(state), new OutputStage(state)],
            memory,
            execution.Resources);
        using ResourceReference<OutputValue> reference = await manager.RetainAsync(new ResourceKey<OutputValue>("asset"));
        using ResourceLease<OutputValue> lease = reference.Pin();
        OutputOwner owner = lease.Value.Owner;
        lease.Dispose();
        reference.Dispose();

        AggregateException failure = await Assert.ThrowsAsync<AggregateException>(async () => await manager.TrimAsync());
        Assert.IsType<IOException>(Assert.Single(failure.Flatten().InnerExceptions));
        Assert.Equal(1, owner.ReleaseAttempts);
        Assert.Equal(["output failed"], state.Releases);

        Assert.Equal(2, await manager.TrimAsync());
        Assert.Equal(2, owner.ReleaseAttempts);
        Assert.Equal(["output failed", "output", "input"], state.Releases);
        Assert.Equal(0, await manager.TrimAsync());
        Assert.Equal(2, owner.ReleaseAttempts);
    }
}
