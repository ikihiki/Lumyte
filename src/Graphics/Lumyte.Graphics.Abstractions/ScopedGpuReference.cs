using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Lumyte.Graphics.Vulkan")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.Validation")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.Wgpu")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.Browser")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.Direct3D12")]
[assembly: InternalsVisibleTo("Lumyte.Graphics.BenchmarkDevice")]

namespace Lumyte.Graphics.Abstractions;

internal sealed class ScopedGpuReference<T>(IGpuRef<T> reference, Action validate) : IGpuRef<T>, IShaderReference
{
    public ulong Count
    {
        get
        {
            validate();
            return reference.Count;
        }
    }

    public object Table => Metadata.Table;

    public object Resource => Metadata.Resource;

    public ShaderBufferAccess BufferAccess => Metadata.BufferAccess;

    public uint Slot => Metadata.Slot;

    public ulong OffsetInBytes => Metadata.OffsetInBytes;

    public ulong SizeInBytes => Metadata.SizeInBytes;

    public ulong RegistrationOffsetInBytes => Metadata.RegistrationOffsetInBytes;

    public ulong RegistrationSizeInBytes => Metadata.RegistrationSizeInBytes;

    private IShaderReference Metadata
    {
        get
        {
            validate();
            return (IShaderReference)reference;
        }
    }

    public IGpuRef<T> GetElement(ulong index)
    {
        validate();
        return new ScopedGpuReference<T>(reference.GetElement(index), validate);
    }

    internal static IGpuRef<T>? Unwrap(IGpuRef<T>? reference)
    {
        while (reference is ScopedGpuReference<T> scoped)
        {
            reference = scoped.GetReference();
        }

        return reference;
    }

    internal IGpuRef<T> GetReference()
    {
        validate();
        return reference;
    }
}
