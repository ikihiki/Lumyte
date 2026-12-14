using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks atomic asynchronous publication and stale result ownership.</summary>
public sealed class AsyncViewportContentTests
{
    /// <summary>Pending work keeps ready content while the camera moves; replacement is atomic.</summary>
    [Fact]
    public void PendingContentPreservesPlacementAndRejectsOldResults()
    {
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 100, 100));
        DrawList2D first = Box(1), second = Box(2), stale = Box(3);
        DrawingNodeId2D node = viewport.Insert(0, first, new(0, 0, 10, 10));
        var old = new TaskCompletionSource<DrawList2D>();
        viewport.QueueContent(node, old.Task);
        Assert.Equal(0, viewport.PublishPreparedContent());
        viewport.SetCamera(new(0, 0, 2));
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            DrawingSceneEntry2D entry = Assert.Single(((IDrawingSceneSource2D)read).Entries);
            Assert.Same(first, entry.Content);
            Assert.Equal(Matrix3x2.CreateScale(2), entry.Transform);
            Assert.Throws<InvalidOperationException>(() => viewport.PublishPreparedContent());
        }

        viewport.QueueContent(node, Task.FromResult(second), new(0, 0, 20, 20));
        Assert.Equal(1, viewport.PublishPreparedContent());
        old.SetResult(stale);
        Assert.Equal(0, viewport.PublishPreparedContent());
        using DrawingSceneReadLease2D after = scene.Borrow();
        Assert.Same(second, Assert.Single(((IDrawingSceneSource2D)after).Entries).Content);
    }

    /// <summary>Failure and cancellation preserve ready content; late results cannot resurrect removed nodes.</summary>
    [Fact]
    public void FailureCancellationAndRemovalPreserveOwnership()
    {
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 100, 100));
        DrawList2D ready = Box(1);
        DrawingNodeId2D node = viewport.Insert(0, ready);
        viewport.QueueContent(node, Task.FromException<DrawList2D>(new InvalidOperationException("source")));
        Assert.Throws<InvalidOperationException>(() => viewport.PublishPreparedContent());
        Assert.Equal(0, viewport.PublishPreparedContent());
        viewport.QueueContent(node, Task.FromCanceled<DrawList2D>(new(true)));
        Assert.ThrowsAny<OperationCanceledException>(() => viewport.PublishPreparedContent());
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            Assert.Same(ready, Assert.Single(((IDrawingSceneSource2D)read).Entries).Content);
        }

        var pending = new TaskCompletionSource<DrawList2D>();
        viewport.QueueContent(node, pending.Task);
        viewport.Remove(node);
        pending.SetResult(Box(2));
        Assert.Equal(0, viewport.PublishPreparedContent());
        using DrawingSceneReadLease2D empty = scene.Borrow();
        Assert.Empty(((IDrawingSceneSource2D)empty).Entries);
    }

    /// <summary>Completed asynchronous results pin external packets until adoption or discard.</summary>
    /// <param name="action">Publish, replace or dispose the pending node.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void PendingPacketsRetainExternalResources(int action)
    {
        var resources = new Resource();
        using var store = new DrawingPacketStore2D();
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(0, 0, 100, 100));
        DrawingNodeId2D node = viewport.Insert(0, Box(1));
        DrawingPacketId2D packet = store.Create(Box(2), resources);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawPacket(store, packet);
        viewport.QueueContent(node, Task.FromResult(canvas.End()));
        store.Dispose();
        Assert.Equal(1, resources.Live);
        if (action == 0)
        {
            Assert.Equal(1, viewport.PublishPreparedContent());
            Assert.Equal(1, resources.Live);
            viewport.Remove(node);
        }
        else if (action == 1)
        {
            viewport.ReplaceContent(node, Box(3));
        }
        else
        {
            scene.Dispose();
        }

        Assert.Equal(0, resources.Live);
    }

    private static DrawList2D Box(float size)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, size, size), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }

    private sealed class Resource : IDrawingResourceLeaseSource2D
    {
        internal int Live { get; private set; }

        public IDisposable Retain()
        {
            Live++;
            return new Lease(this);
        }

        private sealed class Lease(Resource resource) : IDisposable
        {
            private Resource? _resource = resource;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _resource, null) is { } owner)
                {
                    owner.Live--;
                }
            }
        }
    }
}
