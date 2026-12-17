using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks resource notifications begin after publication and cleanup survives callback failures.</summary>
public sealed partial class ElementLifetimeTests
{
    /// <summary>Checks a failed mount releases all published instances, including unnotified siblings.</summary>
    [Fact]
    public void FailedMountCleansTheCompletePublishedTree()
    {
        var instances = new List<LifetimeElement>();
        CoreCompose.Definitions.Panel root = Panel()[new LifetimeWidget(instances) { RejectMount = true }, new LifetimeWidget(instances)];
        Assert.Throws<InvalidOperationException>(() => new UiSurface(root));
        Assert.Equal(2, instances.Count);
        Assert.All(instances, element =>
        {
            Assert.False(element.IsMounted);
            Assert.Equal(1, element.Unmounts);
        });
        Assert.Equal(1, instances.Sum(element => element.Mounts));
    }

    /// <summary>Checks a throwing cleanup does not leave other instances mounted.</summary>
    [Fact]
    public void FailedUnmountStillReleasesOtherInstances()
    {
        var instances = new List<LifetimeElement>();
        using var surface = new UiSurface(Panel()[new LifetimeWidget(instances) { RejectUnmount = true }, new LifetimeWidget(instances)]);
        Assert.Throws<InvalidOperationException>(surface.Dispose);
        Assert.All(instances, element =>
        {
            Assert.False(element.IsMounted);
            Assert.Equal(1, element.Unmounts);
        });
    }

    /// <summary>Checks disposal from one mount cannot start resources on a subsequent sibling.</summary>
    [Fact]
    public void DisposalDuringMountSkipsRemainingStarts()
    {
        var instances = new List<LifetimeElement>();
        using var surface = new UiSurface(Panel()[new LifetimeWidget(instances) { DisposeAtMount = true }, new LifetimeWidget(instances)]);
        Assert.Equal(1, instances.Sum(element => element.Mounts));
        Assert.All(instances, element =>
        {
            Assert.False(element.IsMounted);
            Assert.Equal(1, element.Unmounts);
        });
    }
}
