using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Tests;

/// <summary>Preserves explicit direct-upload diagnostics for handwritten argument providers.</summary>
public sealed partial class ShaderUploadDiagnosticTests
{
    private static IReadOnlyList<ShaderTransferField> StaticFields<T>()
        where T : struct, IShaderArguments => T.TransferFields;

    private static byte[] UnexpectedReference(ShaderValue value)
        => throw new InvalidOperationException("Numeric-only uploads must not encode references.");

    private static ShaderDataLayout CreateLayout()
    {
        const string Reflection = """
            {
              "lumyteAbi": 1,
              "parameters": [{
                "name": "__lumyte_schema_UploadNumber",
                "type": { "resultType": { "kind": "pointer", "valueType": {
                  "kind": "struct", "name": "UploadNumber",
                  "sizes": [{ "kind": "uniform", "value": 4 }],
                  "fields": [{
                    "name": "Number",
                    "type": { "kind": "scalar", "scalarType": "uint32" },
                    "binding": { "offset": 0, "size": 4 }
                  }]
                } } }
              }]
            }
            """;
        var target = new ShaderTargetData(ShaderTarget.SpirV, ShaderStage.Compute, "main", "test", "row-major", [], Reflection);
        return ShaderDataLayout.Data(target, "UploadNumber");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TypeData : IShaderArguments
    {
        public uint Number;

        public static string ShaderTypeName => "UploadNumber";

        public static int TransferSize => sizeof(uint);

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields => [new("Number", 0, sizeof(uint), typeof(uint))];

        public readonly void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in Number, 1)));
    }

    private struct InstanceData : IShaderArguments
    {
        public static int Probes;

        public static string ShaderTypeName => "UploadNumber";

        public static int TransferSize => sizeof(uint);

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields
        {
            get
            {
                Interlocked.Increment(ref Probes);
                return [new("Number", 0, sizeof(uint), typeof(uint))];
            }
        }

        public uint Number { get; init; }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            uint number = Number;
            writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in number, 1)));
        }
    }

    private sealed class MappedBuffer : IGraphicsBuffer<byte>
    {
        public byte[] Bytes { get; } = new byte[sizeof(uint)];

        public ulong SizeInBytes => (ulong)Bytes.Length;

        public BufferLayout<byte> Layout => new(1, 1, 1, 1);

        public ulong Count => SizeInBytes;

        public BufferUsage Usage => BufferUsage.CopySource;

        public MemoryPreference Memory => MemoryPreference.Upload;

        public bool IsMapped => true;

        public void ValidateByteRange(ulong offset, ulong length)
        {
            if (length == 0 || offset > SizeInBytes || length > SizeInBytes - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(offset));
            }
        }

        public void CopyBytesFrom(ReadOnlySpan<byte> source, ulong offset, ulong length)
        {
            ValidateByteRange(offset, length);
            source[..checked((int)length)].CopyTo(Bytes.AsSpan(checked((int)offset)));
        }

        public void CopyBytesTo(Span<byte> destination, ulong offset, ulong length) => throw new NotSupportedException();

        public ValueTask MapAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public void Unmap() => throw new NotSupportedException();

        public BufferSlice<byte> SliceElements(ulong offset, ulong count) => throw new NotSupportedException();

        public void CopyFrom(ReadOnlySpan<byte> source) => throw new NotSupportedException();

        public void CopyTo(Span<byte> destination) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
