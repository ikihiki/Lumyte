using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Tests.Graphics;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks direct image frame pins against explicit queue outcomes, not fake pixel execution.</summary>
public sealed class ImageLayerSubmissionTests
{
    /// <summary>An accepted but pending receipt keeps image reads alive even if the caller disposes its preview.</summary>
    /// <returns>The lifetime verification.</returns>
    [Fact]
    public async Task PendingReceiptKeepsPinsUntilCompletionAsync()
    {
        ControlledQueue? queue = null;
        using var device = new Fake3D(false, inner => queue = new(inner));
        Assert.NotNull(queue);
        using IGraphicsTexture texture = Image(device);
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsTexture sourceImage = Image(device);
        var source = new Source(sourceImage);
        using var renderer = new UiImageLayerRenderer(device);
        using var scene = new DrawingScene2D();
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        using UiImageLayerRenderer.Frame preview = renderer.Capture([new(source, 0, Matrix3x2.Identity, new(0, 0, 16, 16))]);
        UiPreviewSubmit submit = (await preview.PrepareAsync(snapshot, new() { View = view }, Transition(texture)))!;
        using var host = new UiHostPresenter.Frame(Guid.NewGuid());
        await host.SubmitPreviewAsync(submit);
        Assert.Equal(UiSubmissionState.Accepted, host.PreviewState);
        preview.Dispose();
        Assert.Equal(0, source.ReadsEnded);
        Task drained = host.DrainAsync().AsTask();
        Assert.False(drained.IsCompleted);
        queue.Complete();
        await drained;
        Assert.Equal(1, source.ReadsEnded);
        Assert.False(source.Disposed);
        await renderer.DrainAsync();
        renderer.Dispose();
        Assert.True(source.Disposed);
    }

    /// <summary>A throwing submit is uncertain; only confirmed device retirement permits releasing captured image reads.</summary>
    /// <returns>The lifetime verification.</returns>
    [Fact]
    public async Task UnknownSubmissionRetainsPinsUntilDeviceRetirementAsync()
    {
        using var device = new Fake3D(false, inner => new ControlledQueue(inner) { Fail = true });
        using IGraphicsTexture texture = Image(device);
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsTexture sourceImage = Image(device);
        var source = new Source(sourceImage);
        using var renderer = new UiImageLayerRenderer(device);
        using var scene = new DrawingScene2D();
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        using UiImageLayerRenderer.Frame preview = renderer.Capture([new(source, 0, Matrix3x2.Identity, new(0, 0, 16, 16))]);
        UiPreviewSubmit submit = (await preview.PrepareAsync(snapshot, new() { View = view }, Transition(texture)))!;
        using var host = new UiHostPresenter.Frame(Guid.NewGuid());
        await Assert.ThrowsAsync<ArithmeticException>(() => host.SubmitPreviewAsync(submit).AsTask());
        Assert.Equal(UiSubmissionState.Unknown, host.PreviewState);
        preview.Dispose();
        Assert.Equal(0, source.ReadsEnded);
        await Assert.ThrowsAsync<ArithmeticException>(() => renderer.DrainAsync().AsTask());

        // This recorder has no native execution. Assert the owner retirement
        // boundary explicitly; production must first join real device retirement.
        host.ConfirmDeviceRetirement();
        renderer.Dispose();
        Assert.Equal(1, source.ReadsEnded);
    }

    /// <summary>Rejected preparation releases image reads on abandonment without entering the queue.</summary>
    /// <returns>The lifetime verification.</returns>
    [Fact]
    public async Task PreparationFailureReleasesUnsubmittedPinsAsync()
    {
        using var device = new Fake3D();
        using IGraphicsTexture texture = Image(device);
        using IGraphicsTextureView view = texture.CreateView();
        using IGraphicsTexture sourceImage = Image(device);
        var source = new Source(sourceImage) { Destination = new(float.NaN, 0, 16, 16) };
        using var renderer = new UiImageLayerRenderer(device);
        using var scene = new DrawingScene2D();
        using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
        using UiImageLayerRenderer.Frame preview = renderer.Capture([new(source, 0, Matrix3x2.Identity, new(0, 0, 16, 16))]);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => preview.PrepareAsync(snapshot, new() { View = view }, Transition(texture)).AsTask());
        Assert.Equal(0, source.ReadsEnded);
        preview.Dispose();
        Assert.Equal(1, source.ReadsEnded);
        Assert.Equal(0, device.Counters.Submissions);
    }

    private static IGraphicsTexture Image(IGraphicDevice device) => device.CreateTexture(new() { Width = 16, Height = 16, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment });

    private static TextureBarrierDesc Transition(IGraphicsTexture texture) => new() { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment, Before = default, After = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite) };

    private sealed class ControlledQueue(IGraphicsQueue inner) : IGraphicsQueue
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool Fail { get; init; }

        public IGraphicsSubmission Submit(IReadOnlyList<IGraphicsCommandBuffer> commands) => Submit(new QueueSubmitDesc { CommandBuffers = commands });

        public IGraphicsSubmission Submit(QueueSubmitDesc description)
        {
            if (Fail)
            {
                throw new ArithmeticException("native submit outcome unknown");
            }

            return new Receipt(inner.Submit(description), _gate.Task);
        }

        internal void Complete() => _gate.TrySetResult();
    }

    private sealed class Receipt(IGraphicsSubmission inner, Task gate) : IGraphicsSubmission
    {
        public SubmissionStatus Status => gate.IsCompletedSuccessfully ? inner.Status : SubmissionStatus.Pending;

        public void Dispose() => inner.Dispose();

        public async ValueTask WaitAsync(CancellationToken cancellationToken = default)
        {
            await gate.WaitAsync(cancellationToken);
            await inner.WaitAsync(cancellationToken);
        }
    }

    private sealed class Source(IGraphicsTexture image) : IUiImageLayerSource, IUiImageLayer
    {
        public object ImageLayerKey => this;

        internal Rect2D Destination { get; init; } = new(0, 0, 16, 16);

        internal int ReadsEnded { get; private set; }

        internal bool Disposed { get; private set; }

        public IUiImageLayer CreateImageLayer(IGraphicDevice device) => this;

        public UiImageLayerFrame Acquire(Matrix3x2 placement) => new Read(this, image, Destination);

        public void Dispose() => Disposed = true;

        private sealed class Read(Source owner, IGraphicsTexture texture, Rect2D destination) : UiImageLayerFrame
        {
            private bool _disposed;

            public override ReadOnlyMemory<DrawingImagePlacement2D> Images { get; } = new DrawingImagePlacement2D[] { new(texture, destination, new(0, 0, 16, 16)) };

            public override void Dispose()
            {
                if (!_disposed)
                {
                    _disposed = true;
                    owner.ReadsEnded++;
                }
            }
        }
    }
}
