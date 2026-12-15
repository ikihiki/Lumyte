using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises final root streaming through ordinary public graph callbacks.</summary>
public sealed partial class GraphFinalRootTests
{
    /// <summary>Supplies the immutable reference-slot count for a specialized test wire type.</summary>
    private interface IReferenceCount
    {
        /// <summary>Gets the exact number of wire slots.</summary>
        static abstract int Count { get; }
    }

    private static ShaderDependencyMetadata Metadata(IGpuRef<IGraphicsTextureView> reference)
        => new([Assert.IsAssignableFrom<IShaderReference>(reference)]);

    private static void AssertNoInputFields(TestRootOwner root)
    {
        foreach (FieldInfo field in root.Metadata.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
        {
            Assert.False(field.FieldType == typeof(ShaderValueSnapshot) || field.FieldType == typeof(byte[]) || field.FieldType == typeof(ReadOnlyMemory<byte>));
            Assert.False(typeof(IShaderArguments).IsAssignableFrom(field.FieldType));
        }
    }

    private static ShaderArtifact Artifact(bool element = false)
    {
        object[] fields = element
            ? [new { name = "Texture", type = new { kind = "struct", name = "GpuTextureRef" }, binding = new { kind = "uniform", offset = 0, size = 16 } }]
            : [new { name = "Data", type = new { kind = "struct", name = "GpuBufferRef" }, binding = new { kind = "uniform", offset = 0, size = 16 } },
               new { name = "Value", type = new { kind = "scalar", scalarType = "uint32" }, binding = new { kind = "uniform", offset = 16, size = 4 } }];
        string reflection = JsonSerializer.Serialize(new
        {
            parameters = new[] { new { name = "arguments", type = new { kind = "constantBuffer", elementType = new { kind = "struct", name = element ? "ConsumerLink" : "ConsumerLinkRoot", fields, sizes = new[] { new { kind = "uniform", value = element ? 16 : 32, alignment = 16 } } } } } },
            lumyteReferenceTargets = new Dictionary<string, string> { ["ConsumerLinkRoot.Data"] = "ConsumerLink" },
        });
        byte[] code = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(code, 0x07230203);
        return ShaderArtifact.PackTarget(ShaderTarget.SpirV, ShaderStage.Compute, "main", "metadata-only-test-fixture", code, reflection);
    }

    private readonly struct NoReferences : IReferenceCount
    {
        public static int Count => 0;
    }

    private readonly struct OneReference : IReferenceCount
    {
        public static int Count => 1;
    }

    private struct RootInput<TCount> : IShaderArguments
        where TCount : struct, IReferenceCount
    {
        private readonly System.Runtime.CompilerServices.StrongBox<int> _counter = new();

        public RootInput()
        {
        }

        public static string ShaderTypeName => "ConsumerLinkRoot";

        public static int TransferSize => 32;

        public static int ReferenceCount => TCount.Count;

        public static IReadOnlyList<ShaderTransferField> TransferFields => throw new InvalidOperationException("Unexpected diagnostic probe.");

        internal uint Value { get; set; }

        internal IGpuRef<ConsumerLink>? Data { get; set; }

        internal int Writes => _counter.Value;

        internal Exception? Failure { get; set; }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            if (typeof(TWriter).Name.Contains("Snapshot", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Graph used the compatibility snapshot path.");
            }

            _counter.Value++;
            if (Failure is { } failure)
            {
                throw failure;
            }

            Wire wire = new() { Value = Value };
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in wire, 1));
            if (Data is { } data)
            {
                writer.WriteReference(data);
                writer.WriteValue(bytes[16..]);
            }
            else
            {
                writer.WriteValue(bytes);
            }
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct Wire
    {
        [FieldOffset(16)]
        public uint Value;
    }

    private sealed class MemoryStorage(int size) : ITestShaderRootStorage
    {
        public int Size => Bytes.Length;

        internal byte[] Bytes { get; } = new byte[size];

        internal int Writes { get; private set; }

        internal bool Disposed { get; private set; }

        public void Write(ReadOnlySpan<byte> bytes, int offset)
        {
            bytes.CopyTo(Bytes.AsSpan(offset));
            Writes++;
        }

        public void Seal()
        {
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class RootEncoder : IComputeEncoder, IDisposable
    {
        private IArgumentTable? _table;
        private Func<IShaderReferenceMetadata, Action<IReadOnlyCollection<IShaderReference>>?>? _prepare;

        internal TestRootOwner? Selected { get; private set; }

        internal Func<IShaderReferenceMetadata, Action<IReadOnlyCollection<IShaderReference>>?>? Prepare => _prepare;

        internal List<MemoryStorage> Storages { get; } = [];

        internal List<ShaderBindingDependencies> Bindings { get; } = [];

        internal Func<IShaderDataSource, IShaderReferenceMetadata?>? ReadShaderData { get; set; }

        internal int FactoryCalls { get; private set; }

        public void SetArgumentValidation(Func<IShaderReferenceMetadata, Action<IReadOnlyCollection<IShaderReference>>?>? prepare) => _prepare = prepare;

        public void SetArgumentTable(IArgumentTable table) => _table = table;

        public void SetPipeline(IGraphicsComputePipeline pipeline)
        {
        }

        public void SetArguments<T>(in T arguments)
            where T : struct, IShaderArguments
            => Selected = TestShaderTransfer.Create(in arguments, Allocate, Encode, prepare: _prepare);

        public void SetArguments<T>(in T arguments, string rootParameter, string? shaderTypeName)
            where T : unmanaged
            => Selected = TestShaderTransfer.CreateUnmanaged(in arguments, rootParameter, shaderTypeName, Allocate, prepare: _prepare);

        public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
        {
            ShaderBindingDependencies? binding = Selected!.Metadata.References == null ? null : ShaderBindingDependencies.Collect(Selected.Metadata, _table, ReadShaderData);
            Selected!.Seal();
            if (binding != null)
            {
                Bindings.Add(binding);
            }
        }

        public void DispatchIndirect(BufferSlice<DispatchIndirectArguments> arguments) => Dispatch(1);

        public void End()
        {
        }

        public void Dispose() => Selected?.Dispose();

        private static byte[] Encode(ShaderValue value) => new byte[16];

        private ITestShaderRootStorage Allocate(int size)
        {
            FactoryCalls++;
            var storage = new MemoryStorage(size);
            Storages.Add(storage);
            return storage;
        }
    }

    // Compose the existing command fixture; only compute-pass creation is overridden.
    private sealed class RootCommands : IGraphicsCommandBuffer
    {
        private readonly PublicGraphConsumerCommands _inner = new();
        private readonly TestShaderDataOverlay _transfers = new();

        public CommandBufferState State => _inner.State;

        internal RootEncoder Encoder { get; } = new();

        public void Barrier(MemoryBarrierDesc barrier) => _inner.Barrier(barrier);

        public void Barrier<T>(BufferBarrierDesc<T> barrier)
            where T : unmanaged => _inner.Barrier(barrier);

        public void Barrier(TextureBarrierDesc barrier) => _inner.Barrier(barrier);

        public void Barrier<T>(ShaderDataBufferBarrierDesc<T> barrier)
            where T : struct, IShaderArguments => _inner.Barrier(barrier);

        public void CopyBuffer<TSource, TDestination>(BufferSlice<TSource> source, BufferSlice<TDestination> destination)
            where TSource : unmanaged
            where TDestination : unmanaged => _inner.CopyBuffer(source, destination);

        public void CopyBuffer<T>(ShaderDataSlice<T> source, ShaderDataSlice<T> destination)
            where T : struct, IShaderArguments => _transfers.Record((IShaderDataSource)source.Buffer, source.Offset, (IShaderDataSource)destination.Buffer, destination.Offset, source.Count, destination.Buffer.ShaderElementStrideInBytes, () => _inner.CopyBuffer(source, destination));

        public void CopyTexture(TextureCopyRegion source, TextureCopyRegion destination) => _inner.CopyTexture(source, destination);

        public void CopyBufferToTexture(BufferTextureCopyLayout source, TextureCopyRegion destination) => _inner.CopyBufferToTexture(source, destination);

        public void CopyTextureToBuffer(TextureCopyRegion source, BufferTextureCopyLayout destination) => _inner.CopyTextureToBuffer(source, destination);

        public IRenderEncoder BeginRenderPass(RenderPassDesc desc) => _inner.BeginRenderPass(desc);

        public IComputeEncoder BeginComputePass(ComputePassDesc desc)
        {
            Encoder.ReadShaderData = _transfers.ReadDependencies;
            return Encoder;
        }

        public void Finish() => _inner.Finish();

        public void Dispose()
        {
            Encoder.Dispose();
            _inner.Dispose();
        }
    }
}
