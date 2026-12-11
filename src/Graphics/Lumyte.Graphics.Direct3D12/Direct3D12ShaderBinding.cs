using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Direct3D12;

internal sealed unsafe class Direct3D12ShaderBinding : IDisposable
{
    private readonly Direct3D12ArgumentTable _table;
    private readonly Direct3D12Device _owner;
    private nint _native;
    private int _references = 1;
    private bool _ownerReleased;
    private IShaderReference[]? _validatedRegistrations;
    private long _validatedVersion = -1;

    internal Direct3D12ShaderBinding(Direct3D12Device owner, Direct3D12ArgumentTable table, IShaderReference[] registrations)
    {
        _table = table;
        _owner = owner;
        owner.Check(NativeMethods.BindingCreate(owner.Native, out _native));

        try
        {
            foreach (IShaderReference reference in registrations)
            {
                Write(reference);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal nint Native => _native;

    internal int ResourceValidationPasses { get; private set; }

    public void Dispose()
    {
        if (!_ownerReleased)
        {
            _ownerReleased = true;
            Release();
        }
    }

    internal void Write(IShaderReference reference)
    {
        switch (reference.Resource)
        {
            case Direct3D12TextureView view:
                if (reference.Slot >= 128 || view.Info.Dimension != TextureViewDimension.D2 || view.Info.BaseArrayLayer != 0 || view.Texture.ArrayLayers != 1)
                {
                    throw new NotSupportedException("The shader helper supports single-layer Texture2D views in slots 0..127.");
                }

                NativeMethods.BindingTexture(_owner.Native, _native, reference.Slot, view.Native, Direct3D12Texture.NativeFormat(view.Info.Format), 0, view.Info.BaseMipLevel, view.Info.MipLevelCount, 0, 1);
                break;
            case Direct3D12Sampler sampler:
                sampler.ValidateAlive();
                if (reference.Slot >= 16)
                {
                    throw new NotSupportedException("Sampler slot exceeds 15.");
                }

                SamplerDesc d = sampler.Desc;
                uint filter = d.MaxAnisotropy > 1 ? 0x55u : (d.MinFilter == FilterMode.Linear ? 0x10u : 0) | (d.MagFilter == FilterMode.Linear ? 4u : 0) | (d.MipmapFilter == FilterMode.Linear ? 1u : 0);
                if (d.Compare.HasValue)
                {
                    filter |= 0x80;
                }

                NativeMethods.BindingSampler(_owner.Native, _native, reference.Slot, filter, Address(d.AddressU), Address(d.AddressV), Address(d.AddressW), d.LodMinClamp, d.LodMaxClamp, d.MaxAnisotropy, d.Compare.HasValue ? (uint)d.Compare.Value + 1 : 8);
                break;
            default:
                if (reference.BufferAccess is not (ShaderBufferAccess.ReadOnly or ShaderBufferAccess.ReadWrite))
                {
                    throw new NotSupportedException("Unknown shader buffer access.");
                }

                if (reference.Slot >= 64)
                {
                    throw new NotSupportedException("Buffer slot exceeds 63.");
                }

                (nint handle, ulong size) = reference.Resource switch
                {
                    IShaderRawBuffer raw => ((nint)raw.ShaderHandle, raw.SizeInBytes),
                    IShaderDataSource data => ((nint)data.ShaderHandle, data.SizeInBytes),
                    _ => throw new ArgumentException("Unknown buffer reference."),
                };
                if (size % 4 != 0)
                {
                    throw new NotSupportedException("Raw shader storage size must be divisible by four.");
                }

                Clear(2, reference.Slot);
                if (reference.BufferAccess == ShaderBufferAccess.ReadOnly)
                {
                    NativeMethods.BindingBuffer(_owner.Native, _native, reference.Slot, handle, size, 0);
                }

                if (reference.BufferAccess == ShaderBufferAccess.ReadWrite)
                {
                    NativeMethods.BindingBuffer(_owner.Native, _native, reference.Slot, handle, size, 1);
                }

                break;
        }
    }

    internal void Clear(uint kind, uint slot) => NativeMethods.BindingClear(_owner.Native, _native, kind, slot);

    internal IDisposable Retain()
    {
        ObjectDisposedException.ThrowIf(_ownerReleased, this);
        Interlocked.Increment(ref _references);
        return new Lease(this);
    }

    internal void ValidateResources()
    {
        _owner.RequireReady();
        IShaderReference[] registrations = _table.SnapshotRegistrations();
        long version = _owner.ResourceValidationVersion;
        if (ReferenceEquals(registrations, _validatedRegistrations) && version == _validatedVersion)
        {
            return;
        }

        bool cacheable = true;
        ResourceValidationPasses++;
        foreach (IShaderReference reference in registrations)
        {
            switch (reference.Resource)
            {
                case Direct3D12TextureView view:
                    _ = view.Native;

                    // Acquired/presented surface leases can change independently
                    // of ordinary resource disposal or table writes.
                    cacheable &= ((Direct3D12Texture)view.Texture).SurfaceFrame is null;
                    break;
                case Direct3D12Sampler sampler:
                    sampler.ValidateAlive();
                    break;
                case IShaderRawBuffer raw:
                    _ = raw.ShaderHandle;
                    break;
                case IShaderDataSource data:
                    _ = data.ShaderHandle;
                    break;
            }
        }

        _validatedRegistrations = cacheable ? registrations : null;
        _validatedVersion = version;
    }

    private static uint Address(AddressMode mode) => mode switch { AddressMode.Repeat => 1, AddressMode.MirrorRepeat => 2, AddressMode.ClampToEdge => 3, _ => throw new ArgumentException("Unknown address mode.") };

    private void Release()
    {
        if (Interlocked.Decrement(ref _references) == 0)
        {
            NativeMethods.BindingDestroy(_native);
            _native = 0;
            GC.KeepAlive(_table);
        }
    }

    private sealed class Lease(Direct3D12ShaderBinding binding) : IDisposable
    {
        private Direct3D12ShaderBinding? _binding = binding;

        public void Dispose() => Interlocked.Exchange(ref _binding, null)?.Release();
    }
}
