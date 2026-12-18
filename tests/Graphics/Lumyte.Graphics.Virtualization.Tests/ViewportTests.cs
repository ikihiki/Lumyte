using System.Collections.Concurrent;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI;
using Lumyte.Virtualization;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Checks owner-only adoption, asynchronous admission and independent content placement.</summary>
public sealed class ViewportTests
{
    /// <summary>Owner advancement never waits for rasterization and panning does not repeat preparation.</summary>
    /// <returns>The asynchronous viewport check.</returns>
    [Fact]
    public async Task PanningReusesContentWithoutWaitingForRasterizationAsync()
    {
        using var device = new CpuGraphicsDevice();
        var source = new Source();
        var renderer = new Rasterizer(device);
        await using var viewport = new DrawingVirtualViewport2D<string, long>(source, renderer, new() { MaxImageBytes = 512 });
        viewport.Update(View(), [Request(1, 0)]);
        await PumpUntilAsync(viewport, () => renderer.Started.Task.IsCompleted);
        Assert.True(viewport.IsRendering);
        using (DrawingVirtualFrame2D missing = viewport.AcquireFrame())
        {
            Assert.Equal(1, missing.MissingCount);
        }

        renderer.Gate.SetResult();
        await PumpUntilAsync(viewport, () => viewport.GetState("a") == VirtualItemState.Ready);
        using DrawingVirtualFrame2D first = viewport.AcquireFrame();
        viewport.Update(View(), [Request(1, 20)]);
        viewport.Advance(TimeSpan.FromMilliseconds(10));
        using DrawingVirtualFrame2D second = viewport.AcquireFrame();
        Assert.Same(first.Images.Span[0].Image, second.Images.Span[0].Image);
        Assert.Equal(20, second.Images.Span[0].Destination.X);
        Assert.Equal(1, source.Builds);
        Assert.Equal(1, viewport.Renders);
        Assert.True(viewport.TryGetMetadata("a", 1, out long metadata));
        Assert.Equal(1, metadata);
    }

    /// <summary>Changing content cancels old work and never publishes its image under the new revision.</summary>
    /// <returns>The asynchronous revision check.</returns>
    [Fact]
    public async Task RevisionChangesRejectObsoleteWorkAsync()
    {
        using var device = new CpuGraphicsDevice();
        var source = new Source();
        var renderer = new Rasterizer(device);
        await using var viewport = new DrawingVirtualViewport2D<string, long>(source, renderer, new() { MaxImageBytes = 512 });
        viewport.Update(View(), [Request(1, 0)]);
        await PumpUntilAsync(viewport, () => renderer.Started.Task.IsCompleted);
        viewport.Update(View(), [Request(2, 20)]);
        renderer.Gate.SetResult();
        await PumpUntilAsync(viewport, () => viewport.GetState("a") == VirtualItemState.Ready);
        Assert.False(viewport.TryGetMetadata("a", 1, out _));
        Assert.True(viewport.TryGetMetadata("a", 2, out long metadata));
        Assert.Equal(2, metadata);
        Assert.Equal(256, viewport.ImageBytes);
        using DrawingVirtualFrame2D frame = viewport.AcquireFrame();
        Assert.Equal(20, frame.Images.Span[0].Destination.X);
    }

    /// <summary>Stopping producers keeps completed images available for a zoom fallback.</summary>
    /// <returns>The asynchronous fallback ownership check.</returns>
    [Fact]
    public async Task StoppedViewportKeepsItsCompletedFallbackAsync()
    {
        using var device = new CpuGraphicsDevice();
        var renderer = new Rasterizer(device);
        renderer.Gate.SetResult();
        await using var viewport = new DrawingVirtualViewport2D<string, long>(new Source(), renderer);
        viewport.Update(View(), [Request(1, 0)]);
        await PumpUntilAsync(viewport, () => viewport.GetState("a") == VirtualItemState.Ready);
        await viewport.StopAsync();
        using DrawingVirtualFrame2D fallback = viewport.AcquireFrame();
        Assert.Single(fallback.Images.ToArray());
        Assert.Equal(0, fallback.MissingCount);
        Assert.Throws<ObjectDisposedException>(() => viewport.Update(View(), [Request(2, 0)]));
    }

    /// <summary>The UI layer only borrows the producer and distinguishes submission from completion.</summary>
    /// <returns>The asynchronous UI cooperation check.</returns>
    [Fact]
    public async Task UiLayerBorrowsTheViewportWithoutBlockingDisposalAsync()
    {
        using var device = new CpuGraphicsDevice();
        var renderer = new Rasterizer(device);
        renderer.Gate.SetResult();
        await using var viewport = new DrawingVirtualViewport2D<string, long>(new Source(), renderer);
        int submitted = 0;
        using var layer = new UiVirtualImageLayer<string, long>(viewport, TimeSpan.FromMilliseconds(10), () => submitted++);
        layer.Update(View(), [Request(1, 0)]);
        await PumpUntilAsync(viewport, () => viewport.GetState("a") == VirtualItemState.Ready);
        using UiImageLayerFrame frame = layer.Acquire(Matrix3x2.CreateTranslation(5, 7));
        Assert.Equal(5, frame.Images.Span[0].Destination.X);
        layer.OnSubmitted();
        Assert.Equal(1, submitted);
        layer.Dispose();
        Assert.Equal(VirtualItemState.Ready, viewport.GetState("a"));
        frame.Complete(default);
    }

    /// <summary>Asynchronous completion wakes an idle UI owner without a polling render loop.</summary>
    /// <returns>The dispatcher-only progress verification.</returns>
    [Fact]
    public async Task WorkerCompletionRequestsAnOwnerFrameAsync()
    {
        using var device = new CpuGraphicsDevice();
        var renderer = new Rasterizer(device);
        await using var viewport = new DrawingVirtualViewport2D<string, long>(new Source(), renderer);
        var dispatcher = new Dispatcher();
        bool wrongThread = false;
        UiVirtualImageLayer<string, long>? layer = null;
        layer = new(viewport, TimeSpan.FromMilliseconds(10), dispatcher, () =>
        {
            wrongThread |= !dispatcher.CheckAccess();
            using UiImageLayerFrame frame = layer!.Acquire(Matrix3x2.Identity);
        });
        using (layer)
        {
            layer.Update(View(), [Request(1, 0)]);
            await PumpOwnerAsync(() => renderer.Started.Task.IsCompleted);
            renderer.Gate.SetResult();
            await PumpOwnerAsync(() => viewport.GetState("a") == VirtualItemState.Ready);
            Assert.False(wrongThread);
        }

        async Task PumpOwnerAsync(Func<bool> done)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!done())
            {
                dispatcher.Drain();
                await Task.Delay(1, timeout.Token);
            }
        }
    }

    /// <summary>A rasterizer protocol error becomes a per-item failure and returns the rejected image.</summary>
    /// <returns>The owner adoption validation check.</returns>
    [Fact]
    public async Task ForeignImageReservationIsRejectedWithoutBlockingTheOwnerAsync()
    {
        using var device = new CpuGraphicsDevice();
        var renderer = new ForeignRasterizer(device);
        await using var viewport = new DrawingVirtualViewport2D<string, long>(new Source(), renderer);
        viewport.Update(View(), [Request(1, 0)]);
        await PumpUntilAsync(viewport, () => viewport.GetState("a") == VirtualItemState.Failed);
        Assert.IsType<ArgumentException>(viewport.GetError("a"));
        Assert.False(viewport.IsRendering);
        Assert.Equal(0, viewport.ImageBytes);
        Assert.Equal(0, renderer.Budget.ChargedBytes);
    }

    /// <summary>Stopping retries failed destruction of an unadopted late result without losing its owner.</summary>
    /// <returns>The asynchronous retry check.</returns>
    [Fact]
    public async Task StopRetriesUnpublishedImageDestructionAsync()
    {
        using var device = new CpuGraphicsDevice();
        var renderer = new LateRasterizer(device);
        await using var viewport = new DrawingVirtualViewport2D<string, long>(new Source(), renderer);
        viewport.Update(View(), [Request(1, 0)]);
        await PumpUntilAsync(viewport, () => renderer.Started.Task.IsCompleted);
        renderer.Gate.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => viewport.StopAsync());
        Assert.Equal(256, viewport.ImageBytes);
        await viewport.StopAsync();
        Assert.Equal(0, viewport.ImageBytes);
        Assert.False(viewport.IsRendering);
    }

    private static VirtualView View() => new(new(0, 0, 1, 1), new(0, 0, 1, 1), new(0, 0, 1, 1));

    private static DrawingVirtualRequest2D<string> Request(long revision, float x)
        => new("a", revision, new(x, 0, 8, 8), new(0, 0, 100, 100)) { ContentBounds = new(0, 0, 1, 1) };

    private static async Task PumpUntilAsync(DrawingVirtualViewport2D<string, long> viewport, Func<bool> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done())
        {
            viewport.Advance(TimeSpan.FromMilliseconds(10));
            await Task.Delay(1, timeout.Token);
        }
    }

    private sealed class Dispatcher : IUiDispatcher
    {
        private readonly ConcurrentQueue<Action> _pending = new();
        private int _owner;
        private bool _draining;

        public bool CheckAccess() => _draining && _owner == Environment.CurrentManagedThreadId;

        public ValueTask InvokeAsync(Action action, CancellationToken cancellationToken = default)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Enqueue(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                    return;
                }

                try
                {
                    action();
                    completion.TrySetResult();
                }
                catch (Exception error)
                {
                    completion.TrySetException(error);
                }
            });
            return new(completion.Task);
        }

        public async ValueTask<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
        {
            T result = default!;
            await InvokeAsync(() => { result = action(); }, cancellationToken);
            return result;
        }

        internal void Drain()
        {
            _owner = Environment.CurrentManagedThreadId;
            _draining = true;
            try
            {
                while (_pending.TryDequeue(out Action? action))
                {
                    action();
                }
            }
            finally
            {
                _draining = false;
            }
        }
    }

    private sealed class Source : IVirtualContentSource<string, DrawingVirtualContent2D<long>>
    {
        internal int Builds { get; private set; }

        public long EstimateCpuBytes(VirtualItem<string> item) => 64;

        public ValueTask<VirtualContent<DrawingVirtualContent2D<long>>> PrepareAsync(VirtualItem<string> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            Builds++;
            var scene = new DrawingScene2D();
            return ValueTask.FromResult(new VirtualContent<DrawingVirtualContent2D<long>>(new(scene, 8, 8, TextureFormat.Rgba8Srgb, item.Revision), 64, scene));
        }
    }

    private sealed class LateRasterizer(CpuGraphicsDevice device) : IDrawingImageRasterizer2D
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<(DrawingVirtualImage2D Image, int Regions)> RenderOwnedAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, DrawingImageReservation2D reservation, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        {
            using DrawingImageReservation2D owned = reservation.Move();
            Started.SetResult();

            // Deliberately finish despite cancellation to exercise an unpublished late result.
            await Gate.Task;
            var image = new ThrowOnceTexture(device.CreateTexture(new() { Width = width, Height = height, Format = format, Usage = TextureUsage.Sampled }));
            return (owned.Publish(image), 1);
        }
    }

    private sealed class ForeignRasterizer(CpuGraphicsDevice device) : IDrawingImageRasterizer2D
    {
        internal DrawingImageBudget2D Budget { get; } = new(256);

        public Task<(DrawingVirtualImage2D Image, int Regions)> RenderOwnedAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, DrawingImageReservation2D reservation, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        {
            // Deliberately violate the budget identity contract, but return ownership
            // correctly so the coordinator can diagnose and dispose this result.
            reservation.Dispose();
            using DrawingImageReservation2D foreign = Budget.TryReserve(256)!;
            IGraphicsTexture texture = device.CreateTexture(new() { Width = width, Height = height, Format = format, Usage = TextureUsage.Sampled });
            return Task.FromResult((foreign.Publish(texture), 1));
        }
    }

    private sealed class Rasterizer(CpuGraphicsDevice device) : IDrawingImageRasterizer2D
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<(DrawingVirtualImage2D Image, int Regions)> RenderOwnedAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, DrawingImageReservation2D reservation, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
        {
            using (DrawingImageReservation2D owned = reservation.Move())
            {
                Started.TrySetResult();
                await Gate.Task.WaitAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                IGraphicsTexture texture = device.CreateTexture(new() { Width = width, Height = height, Format = format, Usage = TextureUsage.Sampled });
                return (owned.Publish(texture), 1);
            }
        }
    }
}
