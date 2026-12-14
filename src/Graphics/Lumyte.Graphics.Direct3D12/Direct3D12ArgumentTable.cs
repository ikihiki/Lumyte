using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Direct3D12;

internal sealed class Direct3D12ArgumentTable : IArgumentTable
{
    private readonly Direct3D12Device _owner;
    private readonly Dictionary<uint, ArgumentRegistration> _textures = new();
    private readonly Dictionary<uint, ArgumentRegistration> _samplers = new();
    private readonly Dictionary<uint, ArgumentRegistration> _buffers = new();
    private IShaderReference[]? _registrations;
    private Direct3D12ShaderBinding? _binding;
    private bool _disposed;

    internal Direct3D12ArgumentTable(Direct3D12Device owner, ArgumentTableDesc desc)
    {
        _owner = owner;
        TextureCapacity = desc.TextureCapacity;
        SamplerCapacity = desc.SamplerCapacity;
        BufferCapacity = desc.BufferCapacity;
        _owner.CountArgumentTableCreated();
    }

    public uint TextureCapacity { get; }

    public uint SamplerCapacity { get; }

    public uint BufferCapacity { get; }

    public IGpuRef<IGraphicsTextureView> WriteTexture(uint slot, IGraphicsTextureView view)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(view);
        if (view is not Direct3D12TextureView resource || !ReferenceEquals(resource.Owner, _owner) || (view.Texture.Usage & TextureUsage.Sampled) == 0)
        {
            throw new ArgumentException("A sampled view from the same device is required.", nameof(view));
        }

        return Write<IGraphicsTextureView>(_textures, TextureCapacity, slot, resource, 1, 0, 0, 0);
    }

    public IGpuRef<IGraphicsSampler> WriteSampler(uint slot, IGraphicsSampler sampler)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(sampler);
        if (sampler is not Direct3D12Sampler resource || !ReferenceEquals(resource.Owner, _owner))
        {
            throw new ArgumentException("A sampler from the same device is required.", nameof(sampler));
        }

        return Write<IGraphicsSampler>(_samplers, SamplerCapacity, slot, resource, 1, 0, 0, 0);
    }

    public IGpuRef<T> WriteBuffer<T>(uint slot, BufferSlice<T> range, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
        where T : unmanaged
    {
        ThrowIfDisposed();
        if (range.Buffer is not Direct3D12Buffer<T> resource || !ReferenceEquals(resource.Owner, _owner) || (resource.Usage & (BufferUsage.ShaderRead | BufferUsage.ShaderWrite)) == 0)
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
        if (range.Buffer is not Direct3D12ShaderDataBuffer<T> resource || !ReferenceEquals(resource.Owner, _owner) || resource.Memory != MemoryPreference.Automatic)
        {
            throw new ArgumentException("Shader data range belongs to another device.", nameof(range));
        }

        resource.ValidateAlive();
        ulong stride = resource.ShaderElementStrideInBytes;
        return Write<T>(_buffers, BufferCapacity, slot, resource, range.Count, stride, checked(range.Offset * stride), checked(range.Count * stride));
    }

    public void ReleaseTexture(uint slot) => Release(_textures, TextureCapacity, slot, 0);

    public void ReleaseSampler(uint slot) => Release(_samplers, SamplerCapacity, slot, 1);

    public void ReleaseBuffer(uint slot) => Release(_buffers, BufferCapacity, slot, 2);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _binding?.Dispose();
        _binding = null;
        _registrations = null;
        _owner.CountArgumentTableDisposed();
        _textures.Clear();
        _samplers.Clear();
        _buffers.Clear();
        _disposed = true;
    }

    internal IShaderReference[] SnapshotRegistrations()
    {
        ThrowIfDisposed();
        if (_registrations is null)
        {
            _registrations = _textures.Values.Concat(_samplers.Values).Concat(_buffers.Values).Cast<IShaderReference>().ToArray();
            _owner.CountArgumentSnapshotBuilt();
        }

        return _registrations;
    }

    internal Direct3D12ShaderBinding GetBinding(IShaderReference[] registrations)
    {
        ThrowIfDisposed();
        if (!ReferenceEquals(registrations, SnapshotRegistrations()))
        {
            throw new InvalidOperationException("Argument table changed while recording a draw.");
        }

        if (_binding is null)
        {
            _binding = new(_owner, this, registrations);
            _owner.CountArgumentBindingBuilt();
        }

        return _binding;
    }

    internal bool BelongsTo(Direct3D12Device device) => ReferenceEquals(_owner, device);

    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private IGpuRef<T> Write<T>(Dictionary<uint, ArgumentRegistration> slots, uint capacity, uint slot, object resource, ulong count, ulong stride, ulong offset, ulong size, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
    {
        ValidateSlot(capacity, slot);
        _owner.CountArgumentRegistrationWritten();
        if (slots.TryGetValue(slot, out ArgumentRegistration? existing) && ReferenceEquals(existing.Resource, resource)
            && existing.OffsetInBytes == offset && existing.SizeInBytes == size && existing.Count == count && existing.BufferAccess == access)
        {
            return new GpuReference<T>(existing, count, stride, offset, size);
        }

        var entry = new ArgumentRegistration(this, slot, resource, offset, size, count, access);
        var reference = new GpuReference<T>(entry, count, stride, offset, size);
        _binding?.Write(entry);
        slots[slot] = entry;
        _registrations = null;
        return reference;
    }

    private void Release(Dictionary<uint, ArgumentRegistration> slots, uint capacity, uint slot, uint kind)
    {
        ThrowIfDisposed();
        ValidateSlot(capacity, slot);
        if (slots.Remove(slot))
        {
            _binding?.Clear(kind, slot);
            _registrations = null;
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
