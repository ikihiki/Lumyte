using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Public-path reproductions for reviewed completion, upload and output-retention defects.</summary>
public sealed partial class GraphicsReviewResponseTests
{
    private sealed class ShaderOutputDevice : TestDevice
    {
        internal int ShaderDataCreates { get; private set; }

        public override IGraphicsShaderDataBuffer<T> CreateShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        {
            ShaderDataCreates++;
            return (IGraphicsShaderDataBuffer<T>)(object)new TestShaderDataBuffer();
        }
    }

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
        public ulong Count => 1;

        public ulong SizeInBytes => 4;

        public BufferLayout<uint> Layout => new(4, 4, 1, 1);

        public BufferUsage Usage => BufferUsage.CopySource;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public bool IsMapped { get; private set; }

        internal bool FailFirstUnmap { get; init; }

        internal int Unmaps { get; private set; }

        public BufferSlice<uint> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void ValidateByteRange(ulong offset, ulong length)
        {
        }

        public ValueTask MapAsync(CancellationToken cancellationToken = default)
        {
            IsMapped = true;
            return ValueTask.CompletedTask;
        }

        public void Unmap()
        {
            Unmaps++;
            if (FailFirstUnmap && Unmaps == 1)
            {
                throw new InvalidOperationException("retry unmap");
            }

            IsMapped = false;
        }

        public void CopyFrom(ReadOnlySpan<uint> source)
        {
        }

        public void CopyTo(Span<uint> destination) => throw new NotSupportedException();

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length)
        {
        }

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
