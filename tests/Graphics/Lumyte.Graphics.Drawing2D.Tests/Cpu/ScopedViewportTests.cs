using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Scoped camera placement and frozen scene regression checks.</summary>
public sealed partial class ScopedViewportTests
{
    /// <summary>World subtraction precedes float conversion, and ordinary siblings stay stationary.</summary>
    [Fact]
    public void LargeCoordinatesAndOrderedMixedContent()
    {
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        DrawList2D content = canvas.End();
        DrawingNodeId2D ordinary = scene.Insert(scene.Root, 0, content);
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 1, new(10, 20, 100, 100));
        DrawingNodeId2D leaf = viewport.Insert(0, content, new(0, 0, 4, 4));
        viewport.SetWorldOffset(leaf, new(1e12 + 3, 1e12 + 7));
        viewport.SetCamera(new(1e12, 1e12, 2));
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        IReadOnlyList<DrawingSceneEntry2D> before = ((IDrawingSceneSource2D)snapshot).Entries;
        Assert.Equal(ordinary, before[0].Node);
        Assert.Equal(leaf, before[1].Node);
        Assert.Equal(16, before[1].Transform.M31);
        Assert.Equal(34, before[1].Transform.M32);
        Assert.Single(before[1].Clips);
        viewport.SetCamera(new(0, 0, 1));
        using DrawingSceneReadLease2D read = scene.Borrow();
        IReadOnlyList<DrawingSceneEntry2D> after = ((IDrawingSceneSource2D)read).Entries;
        Assert.Equal(before[0].Transform, after[0].Transform);
        Assert.False(after[1].Visible);
        Assert.True(before[1].Visible);
        Assert.Equal(2, after.Count);
        Assert.Throws<InvalidOperationException>(() => viewport.SetCamera(new(0, 0, 2)));
    }

    /// <summary>Indexed queries prune distant nodes and resize preserves identities.</summary>
    [Fact]
    public void SpatialQueryAndResize()
    {
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        DrawList2D content = canvas.End();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 10, 10));
        for (int i = 0; i < 1024; i++)
        {
            DrawingNodeId2D leaf = viewport.Insert(i, content, new(0, 0, 4, 4));
            viewport.SetWorldOffset(leaf, new(i * 1000, 0));
        }

        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Single(((IDrawingSceneSource2D)read).Entries, entry => entry.Visible);
            Assert.True(scene.ViewportQueryVisits < 40);
        }

        viewport.SetBounds(new(0, 0, 0, 10));
        viewport.Insert(1024, content);
        using DrawingSceneReadLease2D empty = scene.Borrow();
        Assert.DoesNotContain(((IDrawingSceneSource2D)empty).Entries, entry => entry.Visible);
    }

    /// <summary>Unsupported descendants and overflow fail before changing the scene.</summary>
    [Fact]
    public void RejectsUnsafeMutationsAtomically()
    {
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        DrawList2D content = canvas.End();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 10, 10));
        DrawingNodeId2D leaf = viewport.Insert(0, content);
        Assert.Throws<NotSupportedException>(() => scene.Insert(leaf, 0, content));
        Assert.Throws<ArgumentOutOfRangeException>(() => viewport.SetCamera(new(0, 0, double.MaxValue)));
        Assert.Throws<ArgumentOutOfRangeException>(() => viewport.SetWorldOffset(leaf, new(double.MaxValue, 0)));
        using DrawingSceneReadLease2D read = scene.Borrow();
        Assert.True(((IDrawingSceneSource2D)read).Entries[0].Visible);
    }

    /// <summary>Throwing observers cannot leave half-removed topology or suppress other invalidations.</summary>
    [Fact]
    public void LifetimeNotificationsAreNonReentrantAndComplete()
    {
        using var scene = new DrawingScene2D();
        DrawingNodeId2D group = scene.AddGroup(scene.Root, 0);
        DrawingNodeId2D child = scene.AddGroup(group, 0);
        int notified = 0;
        Action<DrawingNodeId2D> failing = _ => throw new InvalidOperationException("Injected observer failure.");
        Action<DrawingNodeId2D> observing = _ =>
        {
            notified++;
            Assert.Throws<InvalidOperationException>(() => scene.AddGroup(scene.Root, 0));
            Assert.Throws<InvalidOperationException>(() => scene.Borrow());
        };
        scene.NodeInvalidated += failing;
        scene.NodeInvalidated += observing;
        try
        {
            AggregateException failure = Assert.Throws<AggregateException>(() => scene.Remove(group));
            Assert.Equal(2, failure.InnerExceptions.Count);
            Assert.Equal(2, notified);
            Assert.Throws<ArgumentException>(() => scene.Remove(child));
            using DrawingSceneReadLease2D read = scene.Borrow();
            Assert.Empty(((IDrawingSceneSource2D)read).Entries);
        }
        finally
        {
            scene.NodeInvalidated -= failing;
            scene.NodeInvalidated -= observing;
        }
    }

    /// <summary>Invalid cameras and nested scopes fail explicitly.</summary>
    [Fact]
    public void RejectsInvalidCameraAndNestedViewport()
    {
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 100, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => viewport.SetCamera(new(0, 0, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => viewport.SetCamera(new(double.NaN, 0, 1)));
        Assert.Throws<NotSupportedException>(() => scene.AddViewport(viewport.Node, 0, new(0, 0, 10, 10)));
        scene.Remove(viewport.Node);
        Assert.Throws<ArgumentException>(() => viewport.SetCamera(new(0, 0, 1)));
    }
}
