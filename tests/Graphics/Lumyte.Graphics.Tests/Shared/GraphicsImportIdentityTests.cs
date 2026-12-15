using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks imported allocation identity and synchronization while resource lookup is indexed.</summary>
public sealed partial class GraphicsImportIdentityTests
{
    private static readonly BarrierScope _read = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);

    // Different interface views deliberately share one backend identity. Equality
    // must never participate in graph import lookup.
    private class Allocation : IGraphicsBuffer<Vector4>, IGraphicsShaderDataBuffer<DrawDirectoryEntry2D>, IGraphicsSampler
    {
        public ulong SizeInBytes => 64;

        public BufferLayout<Vector4> Layout => new(16, 16, 1, 1);

        public ulong Count => 4;

        public BufferUsage Usage => BufferUsage.ShaderRead | BufferUsage.CopySource | BufferUsage.CopyDestination;

        public MemoryPreference Memory => MemoryPreference.Automatic;

        public bool IsMapped => false;

        public ulong ShaderElementStrideInBytes => 16;

        public SamplerDesc Desc { get; } = new();

        public override bool Equals(object? obj) => obj is Allocation;

        public override int GetHashCode() => throw new InvalidOperationException("Native value hashing is forbidden.");

        public void Dispose()
        {
        }

        public void ValidateByteRange(ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public void Unmap() => throw new NotSupportedException();

        public BufferSlice<Vector4> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void CopyFrom(ReadOnlySpan<Vector4> source) => throw new NotSupportedException();

        public void CopyTo(Span<Vector4> destination) => throw new NotSupportedException();

        public void CopyFrom(ReadOnlySpan<DrawDirectoryEntry2D> source, ulong elementOffset = 0) => throw new NotSupportedException();

        ShaderDataSlice<DrawDirectoryEntry2D> IGraphicsShaderDataBuffer<DrawDirectoryEntry2D>.SliceElements(ulong offset, ulong count) => new(this, offset, count);
    }

    private sealed class DerivedAllocation : Allocation
    {
    }
}
