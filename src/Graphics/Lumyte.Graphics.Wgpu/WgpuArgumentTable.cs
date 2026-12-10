using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Wgpu;

internal sealed class WgpuArgumentTable(WgpuDevice owner, ArgumentTableDesc desc) : IArgumentTable
{
    private readonly Dictionary<uint, ArgumentRegistration> _textures = new();
    private readonly Dictionary<uint, ArgumentRegistration> _samplers = new();
    private readonly Dictionary<uint, ArgumentRegistration> _buffers = new();
    private IShaderReference[]? _registrations;
    private ShaderBindingData? _bindingData;
    private bool _disposed;

    public uint TextureCapacity { get; } = desc.TextureCapacity;

    public uint SamplerCapacity { get; } = desc.SamplerCapacity;

    public uint BufferCapacity { get; } = desc.BufferCapacity;

    public IGpuRef<IGraphicsTextureView> WriteTexture(uint slot, IGraphicsTextureView view)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(view);
        if (view is not WgpuTextureView resource || !ReferenceEquals(resource.Owner, owner) || (view.Texture.Usage & TextureUsage.Sampled) == 0)
        {
            throw new ArgumentException("A sampled view from the same device is required.", nameof(view));
        }

        return Write<IGraphicsTextureView>(_textures, TextureCapacity, slot, resource, 1, 0, 0, 0);
    }

    public IGpuRef<IGraphicsSampler> WriteSampler(uint slot, IGraphicsSampler sampler)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(sampler);
        if (sampler is not WgpuSampler resource || !ReferenceEquals(resource.Owner, owner))
        {
            throw new ArgumentException("A sampler from the same device is required.", nameof(sampler));
        }

        return Write<IGraphicsSampler>(_samplers, SamplerCapacity, slot, resource, 1, 0, 0, 0);
    }

    public IGpuRef<T> WriteBuffer<T>(uint slot, BufferSlice<T> range, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
        where T : unmanaged
    {
        ThrowIfDisposed();
        if (range.Buffer is not WgpuBuffer<T> resource || !ReferenceEquals(resource.Owner, owner) || (resource.Usage & (BufferUsage.ShaderRead | BufferUsage.ShaderWrite)) == 0)
        {
            throw new ArgumentException("A shader buffer range from the same device is required.", nameof(range));
        }

        if (access is not ShaderBufferAccess.ReadOnly and not ShaderBufferAccess.ReadWrite)
        {
            throw new ArgumentOutOfRangeException(nameof(access));
        }

        BufferUsage required = access == ShaderBufferAccess.ReadWrite ? BufferUsage.ShaderWrite : BufferUsage.ShaderRead;
        if ((resource.Usage & required) != required)
        {
            throw new ArgumentException("The buffer usage does not support the selected registration access.", nameof(access));
        }

        resource.ValidateByteRange(range.OffsetInBytes, range.SizeInBytes);
        return Write<T>(_buffers, BufferCapacity, slot, resource, range.Count, range.Buffer.Layout.ElementStrideInBytes, range.OffsetInBytes, range.SizeInBytes, access);
    }

    public IGpuRef<T> WriteBuffer<T>(uint slot, ShaderDataSlice<T> range)
        where T : struct, IShaderArguments
    {
        ThrowIfDisposed();
        if (range.Buffer is not WgpuShaderDataBuffer<T> resource || !ReferenceEquals(resource.Owner, owner) || resource.Memory != MemoryPreference.Automatic)
        {
            throw new ArgumentException("Shader data range belongs to another device.", nameof(range));
        }

        resource.ValidateAlive();
        ulong stride = resource.ShaderElementStrideInBytes;
        return Write<T>(_buffers, BufferCapacity, slot, resource, range.Count, stride, checked(range.Offset * stride), checked(range.Count * stride));
    }

    public void ReleaseTexture(uint slot) => Release(_textures, TextureCapacity, slot);

    public void ReleaseSampler(uint slot) => Release(_samplers, SamplerCapacity, slot);

    public void ReleaseBuffer(uint slot) => Release(_buffers, BufferCapacity, slot);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _registrations = null;
        _bindingData = null;
        _textures.Clear();
        _samplers.Clear();
        _buffers.Clear();
        _disposed = true;
    }

    internal IReadOnlyCollection<IShaderReference> SnapshotRegistrations()
    {
        ThrowIfDisposed();
        return _registrations ??= _textures.Values.Concat(_samplers.Values).Concat(_buffers.Values).Cast<IShaderReference>().ToArray();
    }

    internal ShaderBindingData GetBindingData(ShaderTargetData target)
    {
        ThrowIfDisposed();

        // The resource remap depends on registrations and device limits, not root argument values.
        return _bindingData ??= new(SnapshotRegistrations(), target, owner.Caps);
    }

    internal bool BelongsTo(WgpuDevice device) => ReferenceEquals(owner, device);

    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private IGpuRef<T> Write<T>(Dictionary<uint, ArgumentRegistration> slots, uint capacity, uint slot, object resource, ulong count, ulong stride, ulong offset, ulong size, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
    {
        ValidateSlot(capacity, slot);
        var entry = new ArgumentRegistration(this, slot, resource, offset, size, count, access);
        var reference = new GpuReference<T>(entry, count, stride, offset, size);
        slots[slot] = entry;
        _registrations = null;
        _bindingData = null;
        return reference;
    }

    private void Release(Dictionary<uint, ArgumentRegistration> slots, uint capacity, uint slot)
    {
        ThrowIfDisposed();
        ValidateSlot(capacity, slot);
        if (slots.Remove(slot))
        {
            _registrations = null;
            _bindingData = null;
        }
    }

    private void ValidateSlot(uint capacity, uint slot)
    {
        ThrowIfDisposed();
        if (slot >= capacity)
        {
            throw new ArgumentOutOfRangeException(nameof(slot));
        }
    }
}
