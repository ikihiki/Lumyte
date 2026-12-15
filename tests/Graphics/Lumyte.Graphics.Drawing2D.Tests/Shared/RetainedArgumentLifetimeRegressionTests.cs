using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Exercises physical whole-table dependencies after independent retained asset eviction.</summary>
public sealed partial class RetainedArgumentLifetimeRegressionTests
{
    /// <summary>Exposes exact fake native allocation lifetime.</summary>
    private interface ITrackedBuffer
    {
        /// <summary>Gets a value indicating whether the allocation has been released.</summary>
        bool Disposed { get; }

        /// <summary>Gets the allocation memory class.</summary>
        MemoryPreference Memory { get; }

        /// <summary>Gets the native allocation size.</summary>
        ulong SizeInBytes { get; }
    }

    private sealed class ResourceAlias(ShaderResources resources) : ShaderResources(resources)
    {
    }

    private sealed class TrackedDevice : IGraphicDevice
    {
        private readonly ProfilingDevice _inner = new();

        public event EventHandler<GraphicsDeviceLostEventArgs>? DeviceLost
        {
            add
            {
            }

            remove
            {
            }
        }

        public GraphicsDeviceStatus Status => _inner.Status;

        public GraphicsDeviceLoss? Loss => _inner.Loss;

        public DeviceCaps Caps => _inner.Caps;

        public IGraphicsQueue Queue => _inner.Queue;

        internal List<ITrackedBuffer> Buffers { get; } = [];

        internal List<ITrackedBuffer> RawBuffers { get; } = [];

        public ValueTask WaitForRetirementAsync(CancellationToken cancellationToken = default) => _inner.WaitForRetirementAsync(cancellationToken);

        public BufferLayout<T> GetBufferLayout<T>()
            where T : unmanaged => _inner.GetBufferLayout<T>();

        public IGraphicsBuffer<T> CreateBuffer<T>(BufferDesc<T> desc)
            where T : unmanaged
        {
            var buffer = new TrackedRawBuffer<T>(_inner.CreateBuffer(desc));
            RawBuffers.Add(buffer);
            return buffer;
        }

        public IGraphicsTexture CreateTexture(TextureDesc desc) => _inner.CreateTexture(desc);

        public IGraphicsSampler CreateSampler(SamplerDesc desc) => _inner.CreateSampler(desc);

        public IArgumentTable CreateArgumentTable(ArgumentTableDesc desc) => new TrackedTable(desc);

        public IGraphicsShader CreateShader(ShaderArtifact artifact) => _inner.CreateShader(artifact);

        public IGraphicsSemaphore CreateSemaphore() => _inner.CreateSemaphore();

        public IGraphicsCommandBuffer CreateCommandBuffer(CommandBufferDesc desc) => _inner.CreateCommandBuffer(desc);

        public TextureCopyLayout GetTextureCopyLayout(TextureFormat format) => _inner.GetTextureCopyLayout(format);

        public IMeshPipeline CreateMeshPipeline(MeshPipelineDesc desc) => throw new NotSupportedException();

        public IGraphicsPipeline CreateGraphicsPipeline(GraphicsPipelineDesc desc) => _inner.CreateGraphicsPipeline(desc);

        public IGraphicsComputePipeline CreateComputePipeline(ComputePipelineDesc desc) => _inner.CreateComputePipeline(desc);

        public IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
            where T : struct, IShaderArguments
        {
            var buffer = new TrackedBuffer<T>(_inner.CreateShaderDataBuffer<T>(artifact, count, memory));
            Buffers.Add(buffer);
            return buffer;
        }
    }

    private sealed class TrackedRawBuffer<T>(IGraphicsBuffer<T> inner) : IGraphicsBuffer<T>, ITrackedBuffer
        where T : unmanaged
    {
        public bool Disposed { get; private set; }

        public ulong SizeInBytes => inner.SizeInBytes;

        public BufferLayout<T> Layout => inner.Layout;

        public ulong Count => inner.Count;

        public BufferUsage Usage => inner.Usage;

        public MemoryPreference Memory => inner.Memory;

        public bool IsMapped => inner.IsMapped;

        public void ValidateByteRange(ulong offset, ulong length) => inner.ValidateByteRange(offset, length);

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length) => inner.CopyBytesFrom(source, offset, length);

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => inner.CopyBytesTo(destination, offset, length);

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => inner.MapAsync(cancellationToken);

        public void Unmap() => inner.Unmap();

        public BufferSlice<T> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void CopyFrom(ReadOnlySpan<T> source) => inner.CopyFrom(source);

        public void CopyTo(Span<T> destination) => inner.CopyTo(destination);

        public void Dispose()
        {
            inner.Dispose();
            Disposed = true;
        }
    }

    private sealed class TrackedBuffer<T>(IGraphicsShaderDataBuffer<T> inner) : IGraphicsShaderDataBuffer<T>, ITrackedBuffer
        where T : struct, IShaderArguments
    {
        public bool Disposed { get; private set; }

        public ulong Count => inner.Count;

        public ulong SizeInBytes => inner.SizeInBytes;

        public ulong ShaderElementStrideInBytes => inner.ShaderElementStrideInBytes;

        public MemoryPreference Memory => inner.Memory;

        public bool IsMapped => inner.IsMapped;

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => inner.MapAsync(cancellationToken);

        public void Unmap() => inner.Unmap();

        public void CopyFrom(ReadOnlySpan<T> source, ulong elementOffset = 0) => inner.CopyFrom(source, elementOffset);

        public ShaderDataSlice<T> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void Dispose()
        {
            inner.Dispose();
            Disposed = true;
        }
    }

    private sealed class TrackedTable(ArgumentTableDesc desc) : IArgumentTable
    {
        private readonly Dictionary<uint, object> _buffers = [];
        private readonly Dictionary<uint, object> _textures = [];
        private readonly Dictionary<uint, object> _samplers = [];
        private int _releaseAttempts;
        private bool _disposed;

        public uint TextureCapacity => desc.TextureCapacity;

        public uint SamplerCapacity => desc.SamplerCapacity;

        public uint BufferCapacity => desc.BufferCapacity;

        internal int LiveBuffers => _buffers.Count;

        internal int LiveTextures => _textures.Count;

        internal int LiveSamplers => _samplers.Count;

        internal int BufferReleases { get; private set; }

        internal int FailBufferRelease { get; set; }

        public IGpuRef<IGraphicsTextureView> WriteTexture(uint slot, IGraphicsTextureView view)
        {
            _textures[slot] = view;
            return new Reference<IGraphicsTextureView>(this, view, slot, 1, 0, 0);
        }

        public IGpuRef<IGraphicsSampler> WriteSampler(uint slot, IGraphicsSampler sampler)
        {
            _samplers[slot] = sampler;
            return new Reference<IGraphicsSampler>(this, sampler, slot, 1, 0, 0);
        }

        public IGpuRef<T> WriteBuffer<T>(uint slot, BufferSlice<T> range, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
            where T : unmanaged
        {
            _buffers[slot] = range.Buffer;
            return new Reference<T>(this, range.Buffer, slot, range.Count, range.OffsetInBytes, range.SizeInBytes);
        }

        public IGpuRef<T> WriteBuffer<T>(uint slot, ShaderDataSlice<T> range)
            where T : struct, IShaderArguments
        {
            _buffers[slot] = range.Buffer;
            return new Reference<T>(this, range.Buffer, slot, range.Count, range.Offset * range.Buffer.ShaderElementStrideInBytes, range.Count * range.Buffer.ShaderElementStrideInBytes);
        }

        public void ReleaseTexture(uint slot) => _textures.Remove(slot);

        public void ReleaseSampler(uint slot) => _samplers.Remove(slot);

        public void ReleaseBuffer(uint slot)
        {
            if (++_releaseAttempts == FailBufferRelease)
            {
                throw new ArithmeticException("Injected native release failure.");
            }

            Assert.True(_buffers.Remove(slot));
            BufferReleases++;
        }

        public void Dispose()
        {
            _disposed = true;
            _buffers.Clear();
            _textures.Clear();
            _samplers.Clear();
        }

        internal void ValidateBindings()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            foreach (ITrackedBuffer buffer in _buffers.Values.OfType<ITrackedBuffer>())
            {
                ObjectDisposedException.ThrowIf(buffer.Disposed, buffer);
            }
        }
    }

    private sealed class Reference<T>(object table, object resource, uint slot, ulong count, ulong offset, ulong size) : IGpuRef<T>, IShaderReference
    {
        public object Table => table;

        public object Resource => resource;

        public uint Slot => slot;

        public ulong Count => count;

        public ulong OffsetInBytes => offset;

        public ulong SizeInBytes => size;

        public ulong RegistrationOffsetInBytes => offset;

        public ulong RegistrationSizeInBytes => size;

        public ShaderBufferAccess BufferAccess => ShaderBufferAccess.ReadOnly;

        public IGpuRef<T> GetElement(ulong index) => new Reference<T>(table, resource, slot, 1, offset + (index * size / count), size / count);
    }

    private sealed class CompletedSubmission : IGraphicsSubmission
    {
        public SubmissionStatus Status => SubmissionStatus.Completed;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Dispose()
        {
        }
    }
}
