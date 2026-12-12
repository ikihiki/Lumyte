using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks opaque identities, shared analysis, recursive resource leases and retirement.</summary>
public sealed class DrawingPacketTests
{
    /// <summary>Identities are process-unique, store-scoped and reuse the same CPU analysis.</summary>
    [Fact]
    public void IdentitiesAndAnalysisAreStable()
    {
        using var first = new DrawingPacketStore2D();
        using var second = new DrawingPacketStore2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 10, 10), PaintGraph2D.Solid(new(1, 0, 0, 1)));
        DrawList2D source = canvas.End();
        DrawingPacketId2D a = first.Create(source), b = second.Create(source);
        Assert.NotEqual(0ul, a.Value);
        Assert.NotEqual(a, b);
        Assert.Same(first.Resolve(a), first.Resolve(a));
        canvas.Begin();
        canvas.Translate(new(5, 7));
        canvas.DrawPacket(first, a);
        DrawList2D placed = canvas.End();
        Assert.Equal(a, Assert.IsType<DrawingPacketId2D>(placed.Commands[0].State.PreparationGroup));
        Assert.Throws<ArgumentException>(() => first.Resolve(b));
        first.Release(a);
        Assert.Throws<ArgumentException>(() => first.Resolve(a));
    }

    /// <summary>A scene and read lease keep resources alive after both parent and child owners close.</summary>
    [Fact]
    public void SceneAndParentPinExternalRegions()
    {
        var resources = new Resource();
        var store = new DrawingPacketStore2D();
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), PaintGraph2D.Solid(new(0, 1, 0, 1)));
        DrawingPacketId2D child = store.Create(canvas.End(), resources);
        canvas.Begin();
        canvas.Translate(new(3, 2));
        canvas.DrawPacket(store, child);
        DrawingPacketId2D parent = store.Create(canvas.End());
        canvas.Begin();
        canvas.DrawPacket(store, parent);
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, canvas.End());
        store.Dispose();
        Assert.Equal(1, resources.Live);
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Equal(1, resources.Live);
        }

        scene.Remove(node);
        Assert.Equal(0, resources.Live);
        Assert.Throws<ObjectDisposedException>(() => store.Resolve(parent));
    }

    /// <summary>Deferred scene disposal and independent snapshots keep nested packets alive through the final reader.</summary>
    /// <param name="snapshot">Whether an independent frozen plan outlives both borrows.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisposedScenePinsPacketsUntilFinalReader(bool snapshot)
    {
        var resources = new Resource();
        using var store = new DrawingPacketStore2D();
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), PaintGraph2D.Solid(new(0, 1, 0, 1)));
        DrawingPacketId2D child = store.Create(canvas.End(), resources);
        canvas.Begin();
        canvas.DrawPacket(store, child);
        DrawingPacketId2D parent = store.Create(canvas.End());
        canvas.Begin();
        canvas.DrawPacket(store, parent);
        scene.Insert(scene.Root, 0, canvas.End());
        using DrawingSceneReadLease2D first = scene.Borrow();
        using DrawingSceneReadLease2D second = scene.Borrow();
        using DrawingSnapshot2D? frozen = snapshot ? scene.CaptureSnapshot() : null;
        store.Dispose();
        scene.Dispose();
        first.Dispose();
        Assert.Equal(1, resources.Live);
        Assert.Single(((IDrawingSceneSource2D)second).Entries);
        second.Dispose();
        Assert.Equal(snapshot ? 1 : 0, resources.Live);
        frozen?.Dispose();
        Assert.Equal(0, resources.Live);
    }

    /// <summary>A retired ID is not resurrected by an old unadmitted recording.</summary>
    [Fact]
    public void RetiredUnadmittedRecordingIsRejected()
    {
        using var store = new DrawingPacketStore2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        DrawingPacketId2D id = store.Create(canvas.End());
        canvas.Begin();
        canvas.DrawPacket(store, id);
        DrawList2D content = canvas.End();
        store.Release(id);
        using var scene = new DrawingScene2D();
        Assert.Throws<InvalidOperationException>(() => scene.Insert(scene.Root, 0, content));
    }

    private sealed class Resource : IDrawingResourceLeaseSource2D
    {
        internal int Live { get; private set; }

        public IDisposable Retain()
        {
            Live++;
            return new Lease(this);
        }

        private sealed class Lease(Resource owner) : IDisposable
        {
            private Resource? _owner = owner;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _owner, null) is { } current)
                {
                    current.Live--;
                }
            }
        }
    }
}
