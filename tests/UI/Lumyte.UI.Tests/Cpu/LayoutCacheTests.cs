using System.Numerics;
using Xunit;
using static Lumyte.UI.CoreCompose;

namespace Lumyte.UI.Tests;

/// <summary>Checks successful layout reuse and invalidation without per-pass node objects.</summary>
public sealed partial class LayoutCacheTests
{
    /// <summary>Checks an unrelated dirty sibling does not execute a clean subtree's overrides.</summary>
    [Fact]
    public void DirtySiblingReusesTheWholeCleanSubtree()
    {
        var leaf = new Probe(new(10, 10));
        var branch = new Container(leaf);
        var changing = new Probe(new(10, 10));
        using var surface = new UiSurface(Panel()[branch, changing]);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        changing.Runtime.ChangeSize(new(20, 20));
        surface.UpdateLayout();
        Assert.Equal(1, branch.Runtime.Calls);
        Assert.Equal(1, leaf.Runtime.Calls);
        Assert.Equal(2, changing.Runtime.Calls);
        leaf.Runtime.ChangeSize(new(30, 30));
        surface.UpdateLayout();
        Assert.Equal(2, branch.Runtime.Calls);
        Assert.Equal(2, leaf.Runtime.Calls);
        Assert.Equal(new Vector2(30, 30), branch.Runtime.Size);
    }

    /// <summary>Checks effective rather than incoming constraints identify reusable geometry.</summary>
    [Fact]
    public void ChangedViewportReusesOnlyMatchingEffectiveConstraints()
    {
        var fixedSize = new Probe(new(10, 10)) { Width = 20, Height = 15 };
        var flexible = new Probe(new(300, 300));
        using var surface = new UiSurface(Panel()[fixedSize, flexible]);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        surface.SetViewport(new(200, 200));
        surface.UpdateLayout();
        Assert.Equal(1, fixedSize.Runtime.Calls);
        Assert.Equal(2, flexible.Runtime.Calls);
        Assert.Equal(new Vector2(20, 15), fixedSize.Runtime.Size);
        Assert.Equal(new Vector2(200, 200), flexible.Runtime.Size);
    }

    /// <summary>Checks parents still assign new positions to cached children.</summary>
    [Fact]
    public void StackRepositionsCachedChildrenAfterAnEarlierChildChangesSize()
    {
        var first = new Probe(new(10, 10));
        var second = new Probe(new(10, 10));
        using var surface = new UiSurface(Stack()[first, second]);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        first.Runtime.ChangeSize(new(10, 30));
        surface.UpdateLayout();
        Assert.Equal(1, second.Runtime.Calls);
        Assert.Equal(30, second.Runtime.Bounds.Y);
    }

    /// <summary>Checks zeroing hidden geometry does not leave reusable visible results behind.</summary>
    [Fact]
    public void HiddenDescendantsRecomputeWhenTheirAncestorReturns()
    {
        var leaf = new Probe(new(10, 10));
        using var surface = new UiSurface(Panel()[Panel()[leaf]]);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        ProbeElement instance = leaf.Runtime;
        surface.Rebuild(Panel()[Panel(isVisible: false)[leaf]]);
        surface.UpdateLayout();
        Assert.Same(instance, leaf.Runtime);
        Assert.Equal(Vector2.Zero, instance.Size);
        surface.Rebuild(Panel()[Panel()[leaf]]);
        surface.UpdateLayout();
        Assert.Equal(2, instance.Calls);
        Assert.Equal(new Vector2(10, 10), instance.Size);
    }

    /// <summary>Checks cached child sizes still obey the once-per-pass protocol and failures invalidate reuse.</summary>
    /// <param name="mode">The invalid custom layout operation.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void InvalidCachedChildUseFailsAndTheNextPassRecomputes(int mode)
    {
        var leaf = new Probe(new(10, 10));
        var root = new Container(leaf);
        using var surface = new UiSurface(root);
        surface.SetViewport(new(100, 100));
        surface.UpdateLayout();
        root.Runtime.ChangeMode(mode);
        Assert.Throws<InvalidOperationException>(surface.UpdateLayout);
        Assert.Equal(1, leaf.Runtime.Calls);
        root.Runtime.ChangeMode(0);
        surface.UpdateLayout();
        Assert.Equal(2, leaf.Runtime.Calls);
        Assert.Equal(new Vector2(10, 10), leaf.Runtime.Size);
    }

    /// <summary>Checks mounted instances of one declaration do not share cached geometry or pass bookkeeping.</summary>
    [Fact]
    public void SharedDeclarationsKeepIndependentLayoutCaches()
    {
        var leaf = new Probe(new(100, 100));
        using var first = new UiSurface(leaf);
        using var second = new UiSurface(leaf);
        first.SetViewport(new(10, 20));
        second.SetViewport(new(30, 40));
        first.UpdateLayout();
        second.UpdateLayout();
        first.SetViewport(new(50, 60));
        first.UpdateLayout();
        Assert.Equal(new Vector2(50, 60), first.RootElement.Size);
        Assert.Equal(new Vector2(30, 40), second.RootElement.Size);
        Assert.Equal(2, ((ProbeElement)first.RootElement).Calls);
        Assert.Equal(1, ((ProbeElement)second.RootElement).Calls);
    }
}
