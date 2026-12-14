using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks placement reuse, local spatial invalidation, and immutable clip sharing.</summary>
public sealed class ScenePreparationReuseTests
{
    /// <summary>Repeated bounds are a no-op after admission checks; real resizes preserve frozen clips.</summary>
    [Fact]
    public void EqualBoundsPreserveRevisionAndPlacement()
    {
        using var scene = new DrawingScene2D();
        var bounds = new Rect2D(0, 0, 32, 32);
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, bounds);
        viewport.Insert(0, Content(), new(0, 0, 4, 4));
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        DrawingSceneEntry2D frozen = Assert.Single(((IDrawingSceneSource2D)snapshot).Entries);
        viewport.SetBounds(bounds);
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(snapshot.Revision, read.Revision);
            Assert.Same(frozen.Clips, Assert.Single(((IDrawingSceneSource2D)read).Entries).Clips);
            Assert.Throws<InvalidOperationException>(() => viewport.SetBounds(bounds));
        }

        viewport.SetBounds(new(0, 0, 16, 16));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.NotEqual(snapshot.Revision, read.Revision);
            DrawingSceneEntry2D resized = Assert.Single(((IDrawingSceneSource2D)read).Entries);
            Assert.NotSame(frozen.Clips, resized.Clips);
            Assert.Equal(bounds, frozen.ViewportBounds);
            Assert.Equal(new Rect2D(0, 0, 16, 16), resized.ViewportBounds);
        }

        scene.Remove(viewport.Node);
        Assert.Throws<ArgumentException>(() => viewport.SetBounds(bounds));
        Assert.Throws<ArgumentOutOfRangeException>(() => viewport.SetBounds(new(float.NaN, 0, 1, 1)));
    }

    /// <summary>Camera and unrelated scope edits retain each viewport's world-space index.</summary>
    [Fact]
    public void SpatialInvalidationIsLocalToChangedViewport()
    {
        using var scene = new DrawingScene2D();
        DrawList2D content = Content();
        DrawingViewport2D first = scene.AddViewport(scene.Root, 0, new(0, 0, 16, 16));
        DrawingViewport2D second = scene.AddViewport(scene.Root, 1, new(0, 0, 16, 16));
        DrawingNodeId2D a = first.Insert(0, content, new(0, 0, 4, 4));
        DrawingNodeId2D b = second.Insert(0, content, new(0, 0, 4, 4));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(2, scene.ViewportIndexBuilds);
            Assert.All(((IDrawingSceneSource2D)read).Entries, entry => Assert.True(entry.Visible));
        }

        first.SetCamera(new(1, 0, 1));
        scene.SetTransform(second.Node, Matrix3x2.CreateTranslation(20, 0));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(2, scene.ViewportIndexBuilds);
        }

        first.ReplaceContent(a, content, new(100, 0, 4, 4));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(3, scene.ViewportIndexBuilds);
            Assert.False(((IDrawingSceneSource2D)read).Entries[0].Visible);
            Assert.True(((IDrawingSceneSource2D)read).Entries[1].Visible);
        }

        first.SetWorldOffset(a, new(-100, 0));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(4, scene.ViewportIndexBuilds);
            Assert.True(((IDrawingSceneSource2D)read).Entries[0].Visible);
        }

        scene.SetTransform(a, Matrix3x2.CreateTranslation(100, 0));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(5, scene.ViewportIndexBuilds);
            Assert.False(((IDrawingSceneSource2D)read).Entries[0].Visible);
        }

        first.Remove(a);
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(6, scene.ViewportIndexBuilds);
            Assert.Equal(b, Assert.Single(((IDrawingSceneSource2D)read).Entries).Node);
        }
    }

    /// <summary>Pan updates reuse placement storage and shared clips without altering historical snapshots.</summary>
    [Fact]
    public void PanReusesPlacementStorageAndViewportClips()
    {
        using var scene = new DrawingScene2D();
        DrawList2D content = Content();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 16, 16));
        viewport.Insert(0, content, new(0, 0, 4, 4));
        viewport.Insert(1, content, new(0, 0, 4, 4));
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        IReadOnlyList<DrawingSceneEntry2D> previous;
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            previous = ((IDrawingSceneSource2D)read).Entries;
            Assert.Same(previous[0].Clips, previous[1].Clips);
        }

        viewport.SetCamera(new(1, 0, 2));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            IReadOnlyList<DrawingSceneEntry2D> current = ((IDrawingSceneSource2D)read).Entries;
            Assert.Same(previous, current);
            Assert.Same(((IDrawingSceneSource2D)snapshot).Entries[0].Clips, current[0].Clips);
            Assert.Equal(0, ((IDrawingSceneSource2D)snapshot).Entries[0].Transform.M31);
            Assert.Equal(-2, current[0].Transform.M31);
        }

        DrawingNodeId2D group = scene.AddGroup(scene.Root, 1);
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(2, ((IDrawingSceneSource2D)read).Entries.Count);
        }

        scene.ReplaceContent(group, content);
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(3, ((IDrawingSceneSource2D)read).Entries.Count);
            Assert.Equal(group, ((IDrawingSceneSource2D)read).Entries[2].Node);
        }

        Assert.Equal(2, ((IDrawingSceneSource2D)snapshot).Entries.Count);
    }

    private static DrawList2D Content()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }
}
