using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Hosting;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Drawing.Tests;

internal sealed class ModelTestDevice : IGraphicDevice, IGraphicsDeviceOwner
{
    private readonly GraphicsDeviceLifetime _lifetime;
    private readonly UploadQueue _queue = new();

    internal ModelTestDevice()
    {
        _lifetime = new(this);
    }

    public event EventHandler<GraphicsDeviceLostEventArgs>? DeviceLost
    {
        add => _lifetime.DeviceLost += value;
        remove => _lifetime.DeviceLost -= value;
    }

    public GraphicsDeviceStatus Status => _lifetime.Status;

    public GraphicsDeviceLoss? Loss => _lifetime.Loss;

    public IGraphicDevice Device => this;

    public DeviceCaps Caps { get; } = new() { ShaderTarget = ShaderTarget.Wgsl };

    public IGraphicsQueue Queue => _queue;

    public BufferLayout<T> GetBufferLayout<T>()
        where T : unmanaged => new((ulong)Unsafe.SizeOf<T>(), (ulong)Unsafe.SizeOf<T>(), 1, 1);

    public IGraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> desc)
        where T : unmanaged => new Buffer<T>(desc, GetBufferLayout<T>());

    public IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc) => new Commands();

    public ValueTask WaitForRetirementAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync()
    {
        _lifetime.Dispose();
        return ValueTask.CompletedTask;
    }

    public IGraphicsTexture CreateTexture(TextureDesc desc) => throw new NotSupportedException();

    public IGraphicsSampler CreateSampler(SamplerDesc desc) => throw new NotSupportedException();

    public IArgumentTable CreateArgumentTable(ArgumentTableDesc desc) => throw new NotSupportedException();

    public IGraphicsShader CreateShader(ShaderArtifact artifact) => throw new NotSupportedException();

    public IGraphicsSemaphore CreateSemaphore() => throw new NotSupportedException();

    public TextureCopyLayout GetTextureCopyLayout(TextureFormat format) => throw new NotSupportedException();

    public IGraphicsPipeline CreateGraphicsPipeline(GraphicsPipelineDesc desc) => throw new NotSupportedException();

    public IMeshPipeline CreateMeshPipeline(MeshPipelineDesc desc) => throw new NotSupportedException();

    public IGraphicsComputePipeline CreateComputePipeline(ComputePipelineDesc desc) => throw new NotSupportedException();

    public IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments => throw new NotSupportedException();

    internal void Lose() => _lifetime.ReportLoss("TestLoss", "Managed fake device loss.");

    private sealed class Buffer<T>(BufferDesc<T> desc, BufferLayout<T> layout) : IGraphicsBuffer<T>
        where T : unmanaged
    {
        private readonly byte[] _data = new byte[checked((int)layout.GetSizeInBytes(desc.Count))];
        private bool _disposed;

        public ulong Count => desc.Count;

        public ulong SizeInBytes => (ulong)_data.Length;

        public BufferLayout<T> Layout => layout;

        public BufferUsage Usage => desc.Usage;

        public MemoryPreference Memory => desc.Memory;

        public bool IsMapped { get; private set; }

        public BufferSlice<T> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void ValidateByteRange(ulong offset, ulong length)
        {
            if (offset > SizeInBytes || length > SizeInBytes - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }
        }

        public ValueTask MapAsync(CancellationToken cancellationToken = default)
        {
            IsMapped = true;
            return ValueTask.CompletedTask;
        }

        public void Unmap() => IsMapped = false;

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ValidateByteRange(offset, length);
            source[..checked((int)length)].CopyTo(_data.AsSpan(checked((int)offset)));
        }

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ValidateByteRange(offset, length);
            _data.AsSpan(checked((int)offset), checked((int)length)).CopyTo(destination);
        }

        public void CopyFrom(ReadOnlySpan<T> source) => CopyBytesFrom(MemoryMarshal.AsBytes(source), 0, (ulong)MemoryMarshal.AsBytes(source).Length);

        public void CopyTo(Span<T> destination) => CopyBytesTo(MemoryMarshal.AsBytes(destination), 0, (ulong)MemoryMarshal.AsBytes(destination).Length);

        public void Dispose() => _disposed = true;
    }

    private sealed class Commands : IGraphicsCommandBuffer
    {
        public CommandBufferState State { get; private set; }

        internal List<Action> Copies { get; } = [];

        public void Barrier(MemoryBarrierDesc barrier)
        {
        }

        public void Barrier<T>(BufferBarrierDesc<T> barrier)
            where T : unmanaged
        {
        }

        public void Barrier(TextureBarrierDesc barrier) => throw new NotSupportedException();

        public void Barrier<T>(ShaderDataBufferBarrierDesc<T> barrier)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        public void CopyBuffer<TSource, TDestination>(BufferSlice<TSource> source, BufferSlice<TDestination> destination)
            where TSource : unmanaged
            where TDestination : unmanaged
        {
            Copies.Add(() =>
            {
                byte[] data = new byte[checked((int)source.SizeInBytes)];
                source.Buffer.CopyBytesTo(data, source.OffsetInBytes, source.SizeInBytes);
                destination.Buffer.CopyBytesFrom(data, destination.OffsetInBytes, source.SizeInBytes);
            });
        }

        public void CopyBuffer<T>(ShaderDataSlice<T> source, ShaderDataSlice<T> destination)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        public void CopyTexture(TextureCopyRegion source, TextureCopyRegion destination) => throw new NotSupportedException();

        public void CopyBufferToTexture(BufferTextureCopyLayout source, TextureCopyRegion destination) => throw new NotSupportedException();

        public void CopyTextureToBuffer(TextureCopyRegion source, BufferTextureCopyLayout destination) => throw new NotSupportedException();

        public IRenderEncoder BeginRenderPass(RenderPassDesc desc) => throw new NotSupportedException();

        public IComputeEncoder BeginComputePass(ComputePassDesc desc) => throw new NotSupportedException();

        public void Finish() => State = CommandBufferState.Executable;

        public void Dispose() => State = CommandBufferState.Disposed;

        internal void Complete()
        {
            if (State != CommandBufferState.Executable)
            {
                throw new InvalidOperationException("Only executable uploads can be submitted.");
            }

            foreach (Action copy in Copies)
            {
                copy();
            }

            State = CommandBufferState.Completed;
        }
    }

    private sealed class UploadQueue : IGraphicsQueue
    {
        public IGraphicsSubmission Submit(IReadOnlyList<IGraphicsCommandBuffer> commandBuffers)
        {
            foreach (IGraphicsCommandBuffer command in commandBuffers)
            {
                ((Commands)command).Complete();
            }

            return new Submission();
        }

        public IGraphicsSubmission Submit(QueueSubmitDesc desc) => throw new NotSupportedException();
    }

    private sealed class Submission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Completed;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose()
        {
        }
    }
}
