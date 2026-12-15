using Xunit;

namespace Lumyte.Resources.Tests;

/// <summary>Checks immutable watch snapshots and incremental build ownership.</summary>
public sealed partial class ResourceWatchTargetsTests
{
    /// <summary>Shared build references preserve snapshots until the last owner of an identifier leaves.</summary>
    [Fact]
    public void SharedBuildReferencesPreserveImmutableSnapshots()
    {
        (IResourceWatchTargets targets, Action<ResourceId> track, Action<IEnumerable<ResourceId>> completeBuild) = CreateTargets();
        ResourceId first = new("first");
        ResourceId second = new("second");
        ResourceId third = new("third");
        IReadOnlySet<ResourceId> empty = targets.Resources;

        track(first);
        track(second);
        IReadOnlySet<ResourceId> initial = targets.Resources;
        Assert.Empty(empty);
        Assert.True(initial.SetEquals([first, second]));

        track(first);
        Assert.Same(initial, targets.Resources);
        completeBuild([first]);
        Assert.Same(initial, targets.Resources);

        track(third);
        IReadOnlySet<ResourceId> expanded = targets.Resources;
        Assert.True(expanded.SetEquals([first, second, third]));
        completeBuild([first, second]);
        IReadOnlySet<ResourceId> remaining = targets.Resources;
        Assert.True(remaining.SetEquals([third]));
        Assert.True(initial.SetEquals([first, second]));
        Assert.True(expanded.SetEquals([first, second, third]));

        completeBuild([third]);
        Assert.Empty(targets.Resources);
        Assert.True(remaining.SetEquals([third]));
    }

    /// <summary>A tracking burst publishes all identifiers while preserving the prior snapshot.</summary>
    [Fact]
    public void TrackingBurstPreservesPublishedSnapshots()
    {
        (IResourceWatchTargets targets, Action<ResourceId> track, Action<IEnumerable<ResourceId>> completeBuild) = CreateTargets();
        ResourceId[] ids = Enumerable.Range(0, 256).Select(index => new ResourceId($"input/{index}")).ToArray();
        IReadOnlySet<ResourceId> empty = targets.Resources;
        foreach (ResourceId id in ids)
        {
            track(id);
        }

        IReadOnlySet<ResourceId> published = targets.Resources;
        Assert.Empty(empty);
        Assert.True(published.SetEquals(ids));
        Assert.Same(published, targets.Resources);
        completeBuild(ids);
        Assert.Empty(targets.Resources);
        Assert.True(published.SetEquals(ids));
    }

    /// <summary>Balanced additional owners of existing identifiers preserve the published snapshot.</summary>
    [Fact]
    public void BalancedBuildReferencesDoNotRebuildFrozenSnapshots()
    {
        (IResourceWatchTargets targets, Action<ResourceId> track, Action<IEnumerable<ResourceId>> completeBuild) = CreateTargets();
        ResourceId[] ids = Enumerable.Range(0, 256).Select(index => new ResourceId($"input/{index}")).ToArray();
        foreach (ResourceId id in ids)
        {
            track(id);
        }

        IReadOnlySet<ResourceId> snapshot = targets.Resources;
        for (int index = 0; index < 3; index++)
        {
            foreach (ResourceId id in ids)
            {
                track(id);
            }

            Assert.Same(snapshot, targets.Resources);
            completeBuild(ids);
            Assert.Same(snapshot, targets.Resources);
        }

        completeBuild(ids);
        Assert.Empty(targets.Resources);
        Assert.True(snapshot.SetEquals(ids));
    }
}
