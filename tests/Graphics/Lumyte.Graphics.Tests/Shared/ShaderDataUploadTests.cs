using System.Reflection;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises the direct streaming upload helper without a native graphics device.</summary>
public sealed partial class ShaderDataUploadTests
{
    private static IShaderReferenceMetadata?[] SeedMetadata()
        => Enumerable.Range(0, 4).Select(_ => (IShaderReferenceMetadata?)new ShaderDependencyMetadata([])).ToArray();

    private static byte[] EncodeReference(ShaderValue value)
        => Enumerable.Repeat((byte)Assert.IsType<TestReference>(value.Reference).Count, 16).ToArray();

    private static void AssertElement(MappedBuffer storage, int index, UploadValue value)
    {
        int offset = index * UploadValue.TransferSize;
        Assert.Equal(value.Number, MemoryMarshal.Read<uint>(storage.Bytes.AsSpan(offset, sizeof(uint))));
        Assert.All(storage.Bytes.AsSpan(offset + 4, 16).ToArray(), item => Assert.Equal((byte)value.Reference.Count, item));
    }

    private static void AssertReferenceMetadata(IShaderReferenceMetadata? dependencies, IGpuRef<uint> reference)
    {
        ShaderDependencyMetadata metadata = Assert.IsType<ShaderDependencyMetadata>(dependencies);
        IShaderReference dependency = Assert.Single(metadata.References);
        TestReference expected = Assert.IsType<TestReference>(reference);
        Assert.Same(expected, dependency);
        Assert.IsAssignableFrom<IGpuRef<uint>>(dependency);
        Assert.Same(expected.Table, dependency.Table);
        Assert.Same(expected.Resource, dependency.Resource);
        Assert.Equal(ShaderBufferAccess.ReadWrite, dependency.BufferAccess);
        Assert.Equal(3U, dependency.Slot);
        Assert.Equal(8UL, dependency.OffsetInBytes);
        Assert.Equal(reference.Count * sizeof(uint), dependency.SizeInBytes);
        Assert.Equal(8UL, dependency.RegistrationOffsetInBytes);
        Assert.Equal(reference.Count * sizeof(uint), dependency.RegistrationSizeInBytes);
        Assert.Equal(reference.Count, dependency.Count);
        IList<IShaderReference> references = Assert.IsAssignableFrom<IList<IShaderReference>>(metadata.References);
        Assert.True(references.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => references[0] = new TestReference(99));
        PropertyInfo property = Assert.Single(typeof(ShaderDependencyMetadata).GetProperties());
        Assert.Equal(nameof(ShaderDependencyMetadata.References), property.Name);
        Assert.Equal(typeof(IReadOnlyList<IShaderReference>), property.PropertyType);
        FieldInfo field = Assert.Single(typeof(ShaderDependencyMetadata).GetFields(BindingFlags.NonPublic | BindingFlags.Instance));
        Assert.Equal(typeof(IReadOnlyList<IShaderReference>), field.FieldType);
        Assert.Same(metadata.References, field.GetValue(metadata));
    }

    private static void AssertOuterBytes(MappedBuffer storage)
    {
        Assert.All(storage.Bytes[..UploadValue.TransferSize], item => Assert.Equal((byte)0xCD, item));
        Assert.All(storage.Bytes[(3 * UploadValue.TransferSize)..], item => Assert.Equal((byte)0xCD, item));
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct WireValue
    {
        public uint Number;
        public ShaderReferenceSlot Reference;
    }

    private struct UploadValue : IShaderArguments
    {
        private readonly System.Runtime.CompilerServices.StrongBox<int> _counter = new();

        public UploadValue()
        {
        }

        public static string ShaderTypeName => throw new InvalidOperationException("Type diagnostics must remain disabled.");

        public static int TransferSize => 20;

        public static int ReferenceCount => 1;

        public static IReadOnlyList<ShaderTransferField> TransferFields => throw new InvalidOperationException("Static diagnostics must remain disabled.");

        public uint Number { get; set; }

        public IGpuRef<uint> Reference { get; set; } = new TestReference(1);

        public Exception? Failure { get; set; }

        public bool? ExtraReference { get; set; }

        public int Writes { get => _counter.Value; set => _counter.Value = value; }

        public int Probes { get; private set; }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            _counter.Value++;
            if (Failure != null)
            {
                throw Failure;
            }

            var wire = new WireValue { Number = Number, Reference = default };
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in wire, 1));
            writer.WriteValue(bytes[..4]);
            writer.WriteReference(Reference);
            if (ExtraReference is true)
            {
                writer.WriteReference(Reference);
            }
            else if (ExtraReference is false)
            {
                writer.WriteValue(bytes[..1]);
            }
        }
    }

    private struct HugeValue : IShaderArguments
    {
        public static string ShaderTypeName => throw new InvalidOperationException("No diagnostics expected.");

        public static int TransferSize => int.MaxValue;

        public static int ReferenceCount => 0;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => throw new InvalidOperationException("Overflow must precede codec execution.");
    }

    private sealed class TestReference(ulong count) : IGpuRef<uint>, IShaderReference
    {
        public object Table { get; } = new();

        public object Resource { get; } = new();

        public ShaderBufferAccess BufferAccess => ShaderBufferAccess.ReadWrite;

        public uint Slot => 3;

        public ulong OffsetInBytes => 8;

        public ulong SizeInBytes => checked(Count * sizeof(uint));

        public ulong RegistrationOffsetInBytes => OffsetInBytes;

        public ulong RegistrationSizeInBytes => SizeInBytes;

        public ulong Count => count;

        public IGpuRef<uint> GetElement(ulong index) => throw new NotSupportedException();
    }

    private sealed class MappedBuffer(int size) : IGraphicsBuffer<byte>
    {
        public byte[] Bytes { get; } = Enumerable.Repeat((byte)0xCD, size).ToArray();

        public List<(ulong Offset, ulong Length)> CopyWriteCalls { get; } = [];

        public Exception? Failure { get; set; }

        public int OutOfBoundsWrites { get; private set; }

        public int PartialCopies { get; private set; }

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
            CopyWriteCalls.Add((offset, length));
            if (offset > SizeInBytes || length > SizeInBytes - offset || length > (ulong)source.Length)
            {
                OutOfBoundsWrites++;
                throw new ArgumentOutOfRangeException(nameof(offset));
            }

            int copied = Failure == null ? checked((int)length) : Math.Min(3, checked((int)length));
            source[..copied].CopyTo(Bytes.AsSpan(checked((int)offset), copied));
            if (Failure != null)
            {
                PartialCopies++;
                throw Failure;
            }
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
