using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks one handwritten codec at both synchronous transfer boundaries.</summary>
public sealed partial class UnifiedManualTransferTests
{
    private static int UnifiedTransferSize() => Size<UnifiedTransferValue>();

    private static int Size<T>()
        where T : struct, IShaderArguments => T.TransferSize;

    private struct ManualValue : IShaderArguments
    {
        private uint _value;

        public static string ShaderTypeName => "ManualValue";

        public static int TransferSize => 4;

        public static int ReferenceCount => 0;

        public uint Value
        {
            get => _value;
            set => _value = value;
        }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in _value, 1)));
    }

    private sealed class MappedBuffer(int size) : IGraphicsBuffer<byte>
    {
        public byte[] Bytes { get; } = new byte[size];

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
            if (length > (ulong)source.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            source[..checked((int)length)].CopyTo(Bytes.AsSpan(checked((int)offset), checked((int)length)));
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
