using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit units, cancellation cleanup and opt-in draw initialization without a GPU.</summary>
public sealed partial class GraphicsApiConvenienceTests
{
    private readonly record struct SampleData(uint Value) : IShaderArguments
    {
        public static string ShaderTypeName => nameof(SampleData);

        public static int TransferSize => sizeof(uint);

        public static int ReferenceCount => 0;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in this, 1)));
    }

    private sealed class ShaderBuffer : IGraphicsShaderDataBuffer<SampleData>
    {
        private readonly TaskCompletionSource _mapping = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ulong Count => 4;

        public ulong SizeInBytes => 64;

        public ulong ShaderElementStrideInBytes => 16;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public bool IsMapped { get; private set; }

        public int MapCalls { get; private set; }

        public int UnmapCalls { get; private set; }

        public async ValueTask MapAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MapCalls++;
            await _mapping.Task;
            IsMapped = true;
            if (cancellationToken.IsCancellationRequested)
            {
                Unmap();
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        public void CompleteMapping() => _mapping.SetResult();

        public void FailMapping() => _mapping.SetException(new InvalidOperationException("Native mapping failed."));

        public void Unmap()
        {
            UnmapCalls++;
            IsMapped = false;
        }

        public ShaderDataSlice<SampleData> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void CopyFrom(ReadOnlySpan<SampleData> source, ulong elementOffset = 0) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }

    private sealed class RawBuffer : IGraphicsBuffer<uint>
    {
        public byte[] Bytes { get; } = new byte[16];

        public ulong Count => 4;

        public ulong SizeInBytes => 16;

        public BufferLayout<uint> Layout => new(4, 4, 1, 1);

        public BufferUsage Usage => BufferUsage.CopySource;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public bool IsMapped => true;

        public void ValidateByteRange(ulong offset, ulong length)
        {
            if (length == 0 || offset > SizeInBytes || length > SizeInBytes - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }
        }

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length)
        {
            ValidateByteRange(offset, length);
            source.CopyTo(Bytes.AsSpan(checked((int)offset), checked((int)length)));
        }

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length)
        {
            ValidateByteRange(offset, length);
            Bytes.AsSpan(checked((int)offset), checked((int)length)).CopyTo(destination);
        }

        public BufferSlice<uint> SliceElements(ulong offset, ulong count) => new(this, offset, count);

        public void CopyFrom(ReadOnlySpan<uint> source) => MemoryMarshal.AsBytes(source).CopyTo(Bytes);

        public void CopyTo(Span<uint> destination) => Bytes.CopyTo(MemoryMarshal.AsBytes(destination));

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Unmap()
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class RecordingEncoder : IRenderEncoder
    {
        public Viewport Viewport { get; private set; }

        public ScissorRect Scissor { get; private set; }

        public BlendConstant Blend { get; private set; }

        public uint Stencil { get; private set; }

        public int SetterCalls { get; private set; }

        public void SetViewport(Viewport viewport)
        {
            Viewport = viewport;
            SetterCalls++;
        }

        public void SetScissor(ScissorRect scissor)
        {
            Scissor = scissor;
            SetterCalls++;
        }

        public void SetBlendConstant(BlendConstant value)
        {
            Blend = value;
            SetterCalls++;
        }

        public void SetStencilReference(uint reference)
        {
            Stencil = reference;
            SetterCalls++;
        }

        public void SetArgumentValidation(Func<IShaderReferenceMetadata, Action<IReadOnlyCollection<IShaderReference>>?>? prepare)
        {
        }

        public void SetArgumentTable(IArgumentTable table) => throw new NotSupportedException();

        public void SetArguments<T>(in T arguments)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        public void SetArguments<T>(in T arguments, string rootParameter = "arguments", string? shaderTypeName = null)
            where T : unmanaged => throw new NotSupportedException();

        public void SetPipeline(IMeshPipeline pipeline) => throw new NotSupportedException();

        public void DrawMeshTasks(uint x, uint y = 1, uint z = 1) => throw new NotSupportedException();

        public void SetPipeline(IGraphicsPipeline pipeline) => throw new NotSupportedException();

        public void SetRenderState(GraphicsRenderStateDesc state) => throw new NotSupportedException();

        public void SetIndexBuffer(BufferSlice<ushort> indices) => throw new NotSupportedException();

        public void SetIndexBuffer(BufferSlice<uint> indices) => throw new NotSupportedException();

        public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0, uint firstInstance = 0) => throw new NotSupportedException();

        public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0, int baseVertex = 0, uint firstInstance = 0) => throw new NotSupportedException();

        public void DrawIndirect(BufferSlice<DrawIndirectArguments> arguments) => throw new NotSupportedException();

        public void DrawIndexedIndirect(BufferSlice<DrawIndexedIndirectArguments> arguments) => throw new NotSupportedException();

        public void End() => throw new NotSupportedException();
    }
}
