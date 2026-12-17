using System.Reflection;
using System.Runtime.ExceptionServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Real GPU uploads with injected recoverable wait/cleanup failures.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Confirmed completion survives submission-dispose failure, while failed waits retain all destination ownership.</summary>
    /// <returns>Actual submission retry and live/disposed texture checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task UploadFailureRecoveryAsync()
    {
        using var device = VulkanDevice.Create();
        IGraphicDevice observed = UploadDeviceProbe.Wrap(device, out UploadDeviceProbe probe);
        var outlines = new MapLibreTextCatalog(new Dictionary<string, Lumyte.Graphics.Text.TextLayout2D> { ["AB"] = RectangleLayout("AB", 2) }, ["Own Font"]);
        var atlas = MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64));
        await Assert.ThrowsAsync<InvalidOperationException>(() => MapSpriteUpload.StartAsync(observed, atlas, 1));
        Assert.Null(probe.LastTexture);
        using (var stop = new CancellationTokenSource())
        {
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MapSpriteUpload.StartAsync(observed, atlas, 268435456, stop.Token));
            Assert.Null(probe.LastTexture);
        }

        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":0,"y":0,"width":2,"height":2}}""", 2, 2);
        byte[] pixels = Enumerable.Repeat((byte)255, 16).ToArray();
        long source = pixels.Length + manifest.EstimatedMetadataBytes;
        await using (MapSpriteUpload upload = await MapSpriteUpload.StartAsync(observed, manifest, pixels, source, 1048576))
        {
            probe.LastSubmission!.FailWait = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => upload.CompleteAsync());
            using (IGraphicsTextureView view = probe.LastTexture!.CreateView())
            {
                Assert.Same(probe.LastTexture, view.Texture);
            }

            probe.FailSampler = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => upload.CompleteAsync());
            await using MapSpriteAtlasOwner owner = await upload.CompleteAsync();
            await upload.DisposeAsync();
            using MapSpriteAtlasUse use = owner.BeginUse();
            Assert.Single(use.Sprites);
        }

        Assert.Throws<ObjectDisposedException>(() => probe.LastTexture!.CreateView());
        await using (MapSpriteUpload upload = await MapSpriteUpload.StartAsync(observed, atlas, 268435456))
        {
            probe.LastSubmission!.FailWait = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => upload.DisposeAsync().AsTask());
            using (IGraphicsTextureView view = probe.LastTexture!.CreateView())
            {
                Assert.Same(probe.LastTexture, view.Texture);
            }

            probe.LastSubmission.FailDisposeAfterEffect = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => upload.DisposeAsync().AsTask());
            Assert.Equal(SubmissionStatus.Disposed, probe.LastSubmission.Status);
            using (IGraphicsTextureView view = probe.LastTexture!.CreateView())
            {
                Assert.Same(probe.LastTexture, view.Texture);
            }

            await upload.DisposeAsync();
            await upload.DisposeAsync();
            Assert.Throws<ObjectDisposedException>(() => probe.LastTexture!.CreateView());
        }
    }

    /// <summary>Test-only forwarding device; production code stays backend-neutral and AOT-independent.</summary>
    public class UploadDeviceProbe : DispatchProxy
    {
        private IGraphicDevice _target = null!;
        private UploadQueue _queue = null!;

        internal IGraphicsTexture? LastTexture { get; private set; }

        internal UploadSubmission? LastSubmission => _queue.Last;

        internal bool FailSampler { get; set; }

        internal static IGraphicDevice Wrap(IGraphicDevice target, out UploadDeviceProbe probe)
        {
            IGraphicDevice device = Create<IGraphicDevice, UploadDeviceProbe>();
            probe = (UploadDeviceProbe)device;
            probe._target = target;
            probe._queue = new(target.Queue);
            return device;
        }

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == "get_Queue")
            {
                return _queue;
            }

            if (targetMethod.Name == nameof(IGraphicDevice.CreateSampler) && FailSampler)
            {
                FailSampler = false;
                throw new InvalidOperationException("Injected sampler allocation failure.");
            }

            try
            {
                object? result = targetMethod.Invoke(_target, args);
                if (result is IGraphicsTexture texture)
                {
                    LastTexture = texture;
                }

                return result;
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }
    }

    internal sealed class UploadQueue(IGraphicsQueue target) : IGraphicsQueue
    {
        internal UploadSubmission? Last { get; private set; }

        public IGraphicsSubmission Submit(IReadOnlyList<IGraphicsCommandBuffer> commandBuffers)
            => Last = new(target.Submit(commandBuffers));

        public IGraphicsSubmission Submit(QueueSubmitDesc desc) => Last = new(target.Submit(desc));
    }

    internal sealed class UploadSubmission(IGraphicsSubmission target) : IGraphicsSubmission
    {
        public SubmissionStatus Status => target.Status;

        internal bool FailWait { get; set; }

        internal bool FailDisposeAfterEffect { get; set; }

        public ValueTask WaitAsync(CancellationToken cancellationToken = default)
        {
            if (FailWait)
            {
                FailWait = false;
                throw new InvalidOperationException("Injected completion wait failure.");
            }

            return target.WaitAsync(cancellationToken);
        }

        public void Dispose()
        {
            target.Dispose();
            if (FailDisposeAfterEffect)
            {
                FailDisposeAfterEffect = false;
                throw new InvalidOperationException("Injected disposal failure after native release.");
            }
        }
    }
}
