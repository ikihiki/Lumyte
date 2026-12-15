using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Verifies that runtime invalidation retains only owned graph provenance and retryable cleanup.</summary>
public sealed partial class ResourceInvalidationLifetimeTests
{
    /// <summary>Returning the last owner before or after loss lets trim remove monitoring and recovery work.</summary>
    /// <param name="returnBeforeLoss">Whether ownership is returned before the runtime becomes unavailable.</param>
    /// <returns>Completion of invalidation, reclamation and recovery without rebuilding unused values.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnownedInvalidationIsForgottenAfterTrimAsync(bool returnBeforeLoss)
    {
        await using Fixture fixture = new();
        IResourceWatchTargets targets = await fixture.Source.Events.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using ResourceReference<Value> reference = await fixture.Manager.RetainAsync(_key);
        ResourceHandle<Value> handle = reference.Handle;
        if (returnBeforeLoss)
        {
            reference.Dispose();
        }

        fixture.Dependency.Set(new(2, false, 1));
        reference.Dispose();
        Assert.Equal(1, await fixture.Manager.TrimAsync());
        Assert.Empty(targets.Resources);
        fixture.Dependency.Set(new(3, true, 1));
        ResourceReloadResult result = await fixture.Manager.RebuildRuntimeAsync([fixture.Dependency.Id]);
        Assert.Equal(ResourceReloadStatus.Unchanged, result.Status);
        Assert.Equal(1, fixture.Stage.Builds);
        Assert.False(fixture.Manager.TryRetain(handle, out ResourceReference<Value>? unavailable));
        Assert.Null(unavailable);
    }

    /// <summary>A live logical reference keeps its input provenance after the invalidated content is reclaimed.</summary>
    /// <returns>Completion of content reclamation and recovery through the original handle.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task LiveReferencePreservesRecoveryAfterContentTrimAsync()
    {
        await using Fixture fixture = new();
        IResourceWatchTargets targets = await fixture.Source.Events.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using ResourceReference<Value> reference = await fixture.Manager.RetainAsync(_key);
        ResourceHandle<Value> handle = reference.Handle;
        fixture.Dependency.Set(new(2, false, 1));
        Assert.Equal(1, await fixture.Manager.TrimAsync());
        Assert.False(reference.IsAvailable);
        Assert.Equal([_input], targets.Resources);
        fixture.Dependency.Set(new(3, true, 1));
        Assert.Equal(ResourceReloadStatus.Published, (await fixture.Manager.RebuildRuntimeAsync([fixture.Dependency.Id])).Status);
        Assert.Equal(handle, reference.Handle);
        using (ResourceLease<Value> current = reference.Pin())
        {
            Assert.Equal(3UL, current.Value.Version);
        }

        Assert.Equal(2, fixture.Stage.Builds);
        reference.Dispose();
        await fixture.Manager.TrimAsync();
        Assert.Empty(targets.Resources);
    }

    /// <summary>A retained parent preserves a child's provenance for both resident and reclaimed build dependencies.</summary>
    /// <param name="lifetime">How long the parent retains the child's content.</param>
    /// <returns>Completion of child reclamation and parent recovery.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(ResourceDependencyLifetime.Resident)]
    [InlineData(ResourceDependencyLifetime.Build)]
    public async Task ParentDependencyPreservesRecoveryMetadataAsync(ResourceDependencyLifetime lifetime)
    {
        await using Fixture fixture = new(lifetime);
        IResourceWatchTargets targets = await fixture.Source.Events.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using ResourceReference<Parent> parent = await fixture.Manager.RetainAsync(new ResourceKey<Parent>("parent"));
        await fixture.Manager.TrimAsync();
        fixture.Dependency.Set(new(2, false, 1));
        await fixture.Manager.TrimAsync();
        Assert.Equal(lifetime == ResourceDependencyLifetime.Build, parent.IsAvailable);
        Assert.Equal([_input], targets.Resources);
        fixture.Dependency.Set(new(3, true, 1));
        Assert.Equal(ResourceReloadStatus.Published, (await fixture.Manager.RebuildRuntimeAsync([fixture.Dependency.Id])).Status);
        using (ResourceLease<Parent> current = parent.Pin())
        {
            Assert.Equal(3UL, current.Value.InputVersion);
        }

        Assert.Equal(2, fixture.Stage.Builds);
        parent.Dispose();
        await fixture.Manager.TrimAsync();
        Assert.Empty(targets.Resources);
    }

    /// <summary>Failed cleanup keeps invalidated provenance until a later trim finishes its release.</summary>
    /// <returns>Completion of failed destruction, retry and recovery without resurrecting the released value.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task FailedCleanupRetainsWatchUntilRetryCompletesAsync()
    {
        await using Fixture fixture = new();
        IResourceWatchTargets targets = await fixture.Source.Events.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using ResourceReference<Value> reference = await fixture.Manager.RetainAsync(_key);
        fixture.Stage.FailNextRelease = true;
        reference.Dispose();
        fixture.Dependency.Set(new(2, false, 1));
        await Assert.ThrowsAsync<AggregateException>(async () => await fixture.Manager.TrimAsync());
        Assert.Equal([_input], targets.Resources);
        Assert.Equal(1, fixture.Stage.ReleaseAttempts);
        Assert.Equal(1, await fixture.Manager.TrimAsync());
        Assert.Empty(targets.Resources);
        Assert.Equal(2, fixture.Stage.ReleaseAttempts);
        fixture.Dependency.Set(new(3, true, 1));
        Assert.Equal(ResourceReloadStatus.Unchanged, (await fixture.Manager.RebuildRuntimeAsync([fixture.Dependency.Id])).Status);
        Assert.Equal(1, fixture.Stage.Builds);
    }
}
