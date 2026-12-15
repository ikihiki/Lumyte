using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks returned ownership survives pending upload failure and cancellation.</summary>
public sealed partial class GraphicsReturnedOwnerTests
{
    private sealed record Input(GraphicsResourceValue<IGraphicsBuffer<uint>> Buffer);

    private sealed class RetryOwner : IDisposable
    {
        internal int Calls { get; private set; }

        public void Dispose()
        {
            if (++Calls == 1)
            {
                throw new InvalidOperationException("retry owner cleanup");
            }
        }
    }

    private sealed class UploadBuffer : IGraphicsBuffer<uint>
    {
        public ulong SizeInBytes => 4;

        public BufferLayout<uint> Layout => new(4, 4, 1, 1);

        public ulong Count => 1;

        public BufferUsage Usage => BufferUsage.CopySource;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public bool IsMapped => false;

        internal TaskCompletionSource Mapping { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public BufferSlice<uint> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void ValidateByteRange(ulong offset, ulong length)
        {
            if (length == 0 || offset > 4 || length > 4 - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }
        }

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => new(Mapping.Task);

        public void Unmap() => throw new NotSupportedException();

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public void CopyFrom(ReadOnlySpan<uint> source) => throw new NotSupportedException();

        public void CopyTo(Span<uint> destination) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
