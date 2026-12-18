using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks host validation follows required services independently of arbitrary declaration updates.</summary>
public sealed partial class HostValidationTests
{
    /// <summary>Checks registration, requirement changes and removal without a whole-tree change counter.</summary>
    [Fact]
    public void OnlyServiceRequirementChangesInvalidateTheHostIndex()
    {
        using var surface = new UiSurface(new ServiceWidget("first"));
        UiElement retained = Assert.Single(surface.HostValidationElements);
        ulong revision = surface.HostValidationRevision;
        surface.Rebuild(new ServiceWidget("first"));
        surface.UpdateTree();
        Assert.Same(retained, Assert.Single(surface.HostValidationElements));
        Assert.Equal(revision, surface.HostValidationRevision);
        surface.Rebuild(new ServiceWidget("second"));
        surface.UpdateTree();
        Assert.True(surface.HostValidationRevision > revision);
        revision = surface.HostValidationRevision;
        surface.Rebuild(Panel());
        surface.UpdateTree();
        Assert.Empty(surface.HostValidationElements);
        Assert.True(surface.HostValidationRevision > revision);
    }

    /// <summary>Checks a failing published-service hook cannot strand removed elements.</summary>
    /// <param name="requirements">Whether the registration or change hook fails.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedServiceHooksStillUnmountRemovedChildren(bool requirements)
    {
        var child = new TrackedWidget();
        var root = new ThrowingHostWidget(requirements, false);
        root.Children.Initialize(child);
        using var surface = new UiSurface(root);
        UiElement removed = Assert.Single(surface.RootElement.Children);
        surface.Rebuild(new ThrowingHostWidget(requirements, true));
        Assert.Throws<InvalidOperationException>(surface.UpdateTree);
        Assert.Empty(surface.RootElement.Children);
        Assert.False(removed.IsMounted);
        Assert.Null(removed.Parent);
        Assert.Equal(1, child.Unmounts);
        surface.Dispose();
        Assert.Equal(1, child.Unmounts);
    }
}
