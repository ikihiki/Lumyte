using Lumyte.Memory;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies logical ownership between initial publication and acquisition completion.</summary>
public sealed partial class ResourceAcquisitionLifetimeTests
{
    /// <summary>Reload and reclamation cannot remove the current value while its first acquisition is completing.</summary>
    /// <returns>Completion of initial publication, replacement, reclamation and final release.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task PendingAcquisitionRetainsReplacementAcrossReloadAndTrimAsync()
    {
        await using MemoryManager memory = new();
        using BlockingProvider provider = new();
        Source source = new();
        Stage stage = new(provider);
        await using ResourceManager manager = new("pending-acquisition", source, [stage], memory, new Runtime(provider));
        Task<ResourceReference<Value>> acquisition = manager.RetainAsync(_key).AsTask();
        await stage.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        stage.Continue.TrySetResult();
        try
        {
            await provider.Blocked.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(acquisition.IsCompleted);
            source.Revision = "two";
            ResourceReloadResult reload = await manager.ReloadForTestAsync([_key.Address.Id]);
            Assert.Equal(ResourceReloadStatus.Published, reload.Status);
            await manager.TrimAsync();
        }
        finally
        {
            provider.Resume();
        }

        using ResourceReference<Value> reference = await acquisition.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(reference.IsAvailable);
        using (ResourceLease<Value> lease = reference.Pin())
        {
            Assert.Equal("two", lease.Value.Revision);
            Assert.False(lease.Value.Released);
        }

        reference.Dispose();
        await manager.TrimAsync();
        Assert.Equal(2, stage.Builds);
        Assert.All(stage.Outputs, value => Assert.True(value.Released));
        await manager.DisposeAsync();
    }

    /// <summary>Canceling one shared waiter releases only its logical ownership and preserves the remaining acquisition.</summary>
    /// <returns>Completion of cancellation, the shared build and resource reclamation.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task CanceledWaiterDoesNotLeakOwnershipOrCancelOtherWaitersAsync()
    {
        await using MemoryManager memory = new();
        Stage stage = new();
        await using ResourceManager manager = new("shared-acquisition", new Source(), [stage], memory, new Runtime());
        using CancellationTokenSource cancellation = new();
        Task<ResourceReference<Value>> canceled = manager.RetainAsync(_key, cancellation.Token).AsTask();
        await stage.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Task<ResourceReference<Value>> retained = manager.RetainAsync(_key).AsTask();
        try
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await canceled);
            Assert.False(retained.IsCompleted);
        }
        finally
        {
            stage.Continue.TrySetResult();
        }

        using ResourceReference<Value> reference = await retained.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(reference.IsAvailable);
        Assert.Equal(1, stage.Builds);
        Assert.Equal(0, await manager.TrimAsync());
        reference.Dispose();
        Assert.Equal(1, await manager.TrimAsync());
        Assert.True(Assert.Single(stage.Outputs).Released);
        await manager.DisposeAsync();
    }

    /// <summary>A failed shared build returns every waiting owner's reservation and permits a clean retry.</summary>
    /// <returns>Completion of shared failure, successful retry and manager shutdown.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task FailedBuildReturnsAllPendingOwnershipBeforeRetryAsync()
    {
        await using MemoryManager memory = new();
        Stage stage = new(failFirst: true);
        await using ResourceManager manager = new("failed-acquisition", new Source(), [stage], memory, new Runtime());
        Task<ResourceReference<Value>> first = manager.RetainAsync(_key).AsTask();
        await stage.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Task<ResourceReference<Value>> second = manager.RetainAsync(_key).AsTask();
        stage.Continue.TrySetResult();
        await Assert.ThrowsAsync<IOException>(async () => await first.WaitAsync(TimeSpan.FromSeconds(10)));
        await Assert.ThrowsAsync<IOException>(async () => await second.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, stage.Builds);
        Assert.Empty(stage.Outputs);
        await manager.TrimAsync();
        using ResourceReference<Value> reference = await manager.RetainAsync(_key);
        Assert.True(reference.IsAvailable);
        Assert.Equal(2, stage.Builds);
        reference.Dispose();
        Assert.Equal(1, await manager.TrimAsync());
        Assert.True(Assert.Single(stage.Outputs).Released);
        await manager.DisposeAsync();
    }
}
