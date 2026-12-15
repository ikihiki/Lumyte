using Lumyte.Memory;
using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Checks the environment configuration captured by the manager.</summary>
public sealed partial class ResourceEnvironmentTests
{
    /// <summary>All declared services are observed once and remain tracked after registration inputs change.</summary>
    /// <param name="invalidateFirst">Whether the first or second independent service is invalidated.</param>
    /// <returns>Completion of the old and rebuilt generations and provider unsubscription.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompositeEnvironmentTracksEveryDeclaredProviderAsync(bool invalidateFirst)
    {
        await using MemoryManager memory = new();
        await using ResourceExecutionHost execution = new();
        var first = new Provider("first");
        var second = new Provider("second");
        var environment = new Environment(execution.Resources.Executor, first, second);
        var stage = new Stage();
        await using ResourceManager manager = new("composite", new UnusedSource(), [stage], memory, environment);
        Assert.Equal(1, first.Subscriptions);
        Assert.Equal(1, second.Subscriptions);
        environment.Declared.Clear();

        using ResourceReference<Value> reference = await manager.RetainAsync(new ResourceKey<Value>("asset"));
        using ResourceLease<Value> oldLease = reference.Pin();
        Value old = oldLease.Value;
        Provider changed = invalidateFirst ? first : second;
        changed.InvalidateAndAdvance();
        Assert.False(oldLease.IsUsable);
        Assert.False(reference.IsAvailable);
        Assert.Equal(ResourceReloadStatus.Published, (await manager.RebuildRuntimeAsync([changed.Id])).Status);
        using ResourceLease<Value> currentLease = reference.Pin();
        Value current = currentLease.Value;
        Assert.NotSame(old, current);
        Assert.Equal(invalidateFirst ? 2UL : 1UL, current.FirstVersion);
        Assert.Equal(invalidateFirst ? 1UL : 2UL, current.SecondVersion);
        Assert.False(oldLease.IsUsable);

        oldLease.Dispose();
        currentLease.Dispose();
        reference.Dispose();
        await manager.DisposeAsync();
        Assert.Equal(0, first.Subscriptions);
        Assert.Equal(0, second.Subscriptions);
        Assert.Equal(2, stage.Released.Count);
        Assert.Contains(old, stage.Released);
        Assert.Contains(current, stage.Released);
    }

    /// <summary>Changing the runtime's configuration later cannot redirect a registered environment's jobs.</summary>
    /// <returns>Completion of construction and release through the captured executor.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task ExecutorSelectionIsFrozenThroughReleaseAsync()
    {
        await using MemoryManager memory = new();
        await using ResourceExecutionHost execution = new();
        var environment = new Environment(execution.Resources.Executor, new Provider("first"), new Provider("second"));
        var stage = new Stage();
        await using ResourceManager manager = new("frozen-executor", new UnusedSource(), [stage], memory, environment);
        environment.Executor = new RejectedExecutor();

        using ResourceReference<Value> reference = await manager.RetainAsync(new ResourceKey<Value>("asset"));
        using ResourceLease<Value> lease = reference.Pin();
        Value value = lease.Value;
        lease.Dispose();
        reference.Dispose();
        Assert.Equal(1, await manager.TrimAsync());
        Assert.Same(value, Assert.Single(stage.Released));
    }
}
