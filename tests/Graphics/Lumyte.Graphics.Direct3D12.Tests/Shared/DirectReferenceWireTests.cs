using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Direct3D12.Tests;

/// <summary>Exercises the actual backend writer with real managed metadata and no native resources.</summary>
[Trait("Execution", "Integration")]
public sealed partial class DirectReferenceWireTests
{
    private static Direct3D12ArgumentTable CreateTable(Direct3D12Device device) => new(device, new ArgumentTableDesc { BufferCapacity = 16 });

    private static GpuReference<T> CreateReference<T>(Direct3D12ArgumentTable table, uint slot, ulong offset, ulong count)
    {
        // The real backend constructors are managed metadata only; no native buffer or sampler is fabricated.
        var registration = new ArgumentRegistration(table, slot, new object(), 4, 64, count, ShaderBufferAccess.ReadOnly);
        return new GpuReference<T>(registration, count, 4, offset, 12);
    }

    private sealed class NonBackendReference : IGpuRef<uint>
    {
        public ulong Count => 3;

        public IGpuRef<uint> GetElement(ulong index) => this;
    }
}
