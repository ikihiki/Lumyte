using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Injects submission faults without claiming to simulate native execution.</summary>
public sealed class SubmissionFailureTests
{
    /// <summary>An unknown submission retains the reservation until explicit device retirement.</summary>
    /// <returns>The quarantine ownership check.</returns>
    [Fact]
    public async Task UnknownAcceptanceRetainsChargeAsync()
    {
        using var device = new FaultDevice { ThrowAfterSubmit = true };
        using var scene = new DrawingScene2D();
        var worker = new DirectDrawingTileRasterizer2D(device);
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D reservation = budget.TryReserve(256)!;
        await Assert.ThrowsAsync<AggregateException>(() => worker.RenderOwnedAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, reservation, _ => Task.CompletedTask));
        reservation.Dispose();
        Assert.Equal(256, budget.ChargedBytes);
        Assert.True(device.Inner.Counters.LiveResources > 0);
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.DisposeAsync().AsTask());
        Assert.Equal(256, budget.ChargedBytes);
        await device.WaitForRetirementAsync();
        worker.ReleaseAfterDeviceRetirement();
        await worker.DisposeAsync();
        Assert.Equal(0, budget.ChargedBytes);
        Assert.Equal(0, device.Inner.Counters.LiveResources);
    }

    /// <summary>A failed completion wait is retried without releasing any unconfirmed image charge.</summary>
    /// <returns>The retry ownership check.</returns>
    [Fact]
    public async Task FailedWaitRetainsChargeUntilConfirmedAsync()
    {
        using var device = new FaultDevice { FailWait = true };
        using var scene = new DrawingScene2D();
        var worker = new DirectDrawingTileRasterizer2D(device);
        var budget = new DrawingImageBudget2D(256);
        using DrawingImageReservation2D reservation = budget.TryReserve(256)!;
        await Assert.ThrowsAsync<AggregateException>(() => worker.RenderOwnedAsync(scene, 8, 8, TextureFormat.Rgba8Srgb, reservation, _ => Task.CompletedTask));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.DisposeAsync().AsTask());
        Assert.Equal(256, budget.ChargedBytes);
        device.FailWait = false;
        await worker.DisposeAsync();
        Assert.Equal(0, budget.ChargedBytes);
        Assert.Equal(0, device.Inner.Counters.LiveResources);
    }

    private sealed class FaultDevice : IGraphicDevice, IGraphicsQueue, IDisposable
    {
        private IGraphicsSubmission? _unknown;

        public event EventHandler<GraphicsDeviceLostEventArgs>? DeviceLost
        {
            add => Inner.DeviceLost += value;
            remove => Inner.DeviceLost -= value;
        }

        public CpuGraphicsDevice Inner { get; } = new();

        public bool ThrowAfterSubmit { get; init; }

        public bool FailWait { get; set; }

        public GraphicsDeviceStatus Status => Inner.Status;

        public GraphicsDeviceLoss? Loss => Inner.Loss;

        public DeviceCaps Caps => Inner.Caps;

        public IGraphicsQueue Queue => this;

        public async ValueTask WaitForRetirementAsync(CancellationToken cancellationToken = default)
        {
            await Inner.WaitForRetirementAsync(cancellationToken);
            _unknown?.Dispose();
            _unknown = null;
        }

        public BufferLayout<T> GetBufferLayout<T>()
            where T : unmanaged => Inner.GetBufferLayout<T>();

        public IGraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> desc)
            where T : unmanaged => Inner.CreateBuffer(desc);

        public IGraphicsTexture CreateTexture(TextureDesc desc) => Inner.CreateTexture(desc);

        public IGraphicsSampler CreateSampler(SamplerDesc desc) => Inner.CreateSampler(desc);

        public IArgumentTable CreateArgumentTable(ArgumentTableDesc desc) => Inner.CreateArgumentTable(desc);

        public IGraphicsShader CreateShader(ShaderArtifact artifact) => Inner.CreateShader(artifact);

        public IGraphicsSemaphore CreateSemaphore() => Inner.CreateSemaphore();

        public IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc) => Inner.CreateCommandBuffer(desc);

        public TextureCopyLayout GetTextureCopyLayout(TextureFormat format) => Inner.GetTextureCopyLayout(format);

        public IGraphicsPipeline CreateGraphicsPipeline(GraphicsPipelineDesc desc) => Inner.CreateGraphicsPipeline(desc);

        public IMeshPipeline CreateMeshPipeline(MeshPipelineDesc desc) => Inner.CreateMeshPipeline(desc);

        public IGraphicsComputePipeline CreateComputePipeline(ComputePipelineDesc desc) => Inner.CreateComputePipeline(desc);

        public IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
            where T : struct, IShaderArguments => Inner.CreateShaderDataBuffer<T>(artifact, count, memory);

        public IGraphicsSubmission Submit(IReadOnlyList<IGraphicsCommandBuffer> commandBuffers) => Submit(new QueueSubmitDesc { CommandBuffers = commandBuffers });

        public IGraphicsSubmission Submit(QueueSubmitDesc desc)
        {
            IGraphicsSubmission receipt = Inner.Queue.Submit(desc);
            if (ThrowAfterSubmit)
            {
                _unknown = receipt;
                throw new InvalidOperationException("Injected failure after acceptance.");
            }

            return new Receipt(this, receipt);
        }

        public void Dispose() => Inner.Dispose();

        private sealed class Receipt(FaultDevice owner, IGraphicsSubmission inner) : IGraphicsSubmission
        {
            public SubmissionStatus Status => owner.FailWait ? SubmissionStatus.Pending : inner.Status;

            public ValueTask WaitAsync(CancellationToken cancellationToken = default)
                => owner.FailWait ? ValueTask.FromException(new InvalidOperationException("Injected completion uncertainty.")) : inner.WaitAsync(cancellationToken);

            public void Dispose() => inner.Dispose();
        }
    }
}
