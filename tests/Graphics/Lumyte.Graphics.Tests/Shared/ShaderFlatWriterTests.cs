using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Deterministic wire-order, compatibility and ownership regressions.</summary>
public sealed partial class ShaderFlatWriterTests
{
    private static byte[] Encode(ShaderValue value) => Enumerable.Repeat((byte)Assert.IsType<Reference>(value.Reference).Slot, 16).ToArray();

    private static string Copy(int offset, byte[] bytes) => $"W:{offset}:{bytes.Length}:{Convert.ToHexString(bytes)}";

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct CursorWire
    {
        [FieldOffset(0)]
        public uint Number;
    }

    private struct CursorValue(List<string> events) : IShaderArguments
    {
        private readonly System.Runtime.CompilerServices.StrongBox<int> _counter = new();

        public static string ShaderTypeName => throw new InvalidOperationException("No type diagnostics.");

        public static int TransferSize => 64;

        public static int ReferenceCount => 2;

        public static IReadOnlyList<ShaderTransferField> TransferFields => throw new InvalidOperationException("No field diagnostics.");

        public int Writes => _counter.Value;

        public int DiagnosticCalls { get; private set; }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            _counter.Value++;
            var wire = new CursorWire { Number = 17 };
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in wire, 1));
            writer.WriteValue(bytes[..8]);
            events.Add("G:8");
            writer.WriteReference<uint>(new Reference(1));
            writer.WriteValue(bytes[24..32]);
            events.Add("G:32");
            writer.WriteReference<uint>(new Reference(2));
            writer.WriteValue(bytes[48..]);
        }
    }

    // The declared ABI always has two slots; varying second deliberately supplies malformed producers.
    private struct CursorSlotValue(int first, int second) : IShaderArguments
    {
        private readonly System.Runtime.CompilerServices.StrongBox<int> _counter = new();

        public static string ShaderTypeName => throw new InvalidOperationException("No type diagnostics.");

        public static int TransferSize => 32;

        public static int ReferenceCount => 2;

        public static IReadOnlyList<ShaderTransferField> TransferFields => throw new InvalidOperationException("No field diagnostics.");

        public int Writes => _counter.Value;

        public int DiagnosticCalls { get; private set; }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            _counter.Value++;
            if (first > 0)
            {
                writer.WriteValue(new byte[first]);
            }

            for (int index = 0; index < second; index++)
            {
                writer.WriteReference<uint>(new Reference((uint)index + 1));
            }
        }
    }

    private sealed class IdentityMetadata(IEnumerable<IShaderReference> references) : IShaderReferenceMetadata
    {
        public IReadOnlyList<IShaderReference> References { get; } = Array.AsReadOnly(references.ToArray());
    }

    private sealed class Reference(uint slot) : IGpuRef<uint>, IShaderReference
    {
        public object Table { get; } = new();

        public object Resource { get; } = new();

        public ShaderBufferAccess BufferAccess => default;

        public uint Slot => slot;

        public ulong Count => 1;

        public ulong OffsetInBytes => 0;

        public ulong SizeInBytes => 4;

        public ulong RegistrationOffsetInBytes => 0;

        public ulong RegistrationSizeInBytes => 4;

        public IGpuRef<uint> GetElement(ulong index) => throw new NotSupportedException();
    }

    private sealed class RootStorage(int size) : ITestShaderRootStorage
    {
        public int Size => size;

        public byte[] Bytes { get; } = new byte[size];

        public bool Disposed { get; private set; }

        public int WriteCount { get; private set; }

        public void Write(ReadOnlySpan<byte> bytes, int offset)
        {
            bytes.CopyTo(Bytes.AsSpan(offset, bytes.Length));
            WriteCount++;
        }

        public void Seal()
        {
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class MappedBuffer(int size, List<string> events) : IGraphicsBuffer<byte>
    {
        public byte[] Bytes { get; } = Enumerable.Repeat((byte)0xCD, size).ToArray();

        public int WriteCount { get; private set; }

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
            Assert.Equal((ulong)source.Length, length);
            source.CopyTo(Bytes.AsSpan(checked((int)offset), checked((int)length)));
            WriteCount++;
            events.Add(Copy(checked((int)offset), source.ToArray()));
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
