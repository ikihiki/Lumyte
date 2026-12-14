using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks standalone author isolation and typed shader-data final state parity.</summary>
public sealed partial class StandaloneRenderGraphTests
{
    private sealed class ExactShaderDataBuffer : IGraphicsShaderDataBuffer<TestShaderData>
    {
        public ulong Count => 4;

        public ulong SizeInBytes => Count * ShaderElementStrideInBytes;

        public ulong ShaderElementStrideInBytes => (ulong)TestShaderData.TransferSize;

        public MemoryPreference Memory => MemoryPreference.Automatic;

        public bool IsMapped => false;

        public void CopyFrom(ReadOnlySpan<TestShaderData> source, ulong elementOffset = 0) => throw new NotSupportedException();

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public void Unmap() => throw new NotSupportedException();

        public ShaderDataSlice<TestShaderData> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void Dispose()
        {
        }
    }
}
