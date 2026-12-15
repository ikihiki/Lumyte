using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks common metadata and isolated host-writer sinks without native devices or allocation budgets.</summary>
public sealed partial class ShaderRootArgumentsTests
{
    /// <summary>Supplies the immutable reference-slot count for a specialized test wire type.</summary>
    private interface IReferenceCount
    {
        /// <summary>Gets the exact number of wire slots.</summary>
        static abstract int Count { get; }
    }

    private static byte[] Encode(ShaderValue value) => Enumerable.Repeat((byte)0x5a, 16).ToArray();

    private static uint Read(Storage storage) => MemoryMarshal.Read<uint>(storage.Bytes);

    private static void AssertNoRetainedInput(TestRootOwner root, object input)
    {
        // Ownership identity checks, not GC timing, byte budgets or readonly type-shape checks.
        foreach (FieldInfo field in typeof(ShaderRootArguments).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            object? retained = field.GetValue(root.Metadata);
            Assert.NotSame(input, retained);
            Assert.False(retained is ShaderValueSnapshot);
        }
    }

    private static ShaderDataLayout DiagnosticLayout()
    {
        const string Reflection = """
            {"parameters":[{"name":"arguments","type":{"kind":"constantBuffer","elementType":{
              "kind":"struct","name":"Wire","sizes":[{"kind":"uniform","value":4}],
              "fields":[{"name":"Value","type":{"kind":"scalar","scalarType":"uint32"},"binding":{"offset":0,"size":4}}]
            }}}]}
            """;
        var target = new ShaderTargetData(ShaderTarget.Wgsl, ShaderStage.Compute, "main", "test", "row-major", [], Reflection);
        return ShaderDataLayout.Root(target, "arguments");
    }

    [StructLayout(LayoutKind.Sequential, Size = 32)]
    private struct Wire
    {
        public uint Value;
    }

    private readonly struct NoReferences : IReferenceCount
    {
        public static int Count => 0;
    }

    private readonly struct OneReference : IReferenceCount
    {
        public static int Count => 1;
    }

    private struct Arguments<TCount> : IShaderArguments
        where TCount : struct, IReferenceCount
    {
        private readonly System.Runtime.CompilerServices.StrongBox<int> _counter = new();

        public Arguments()
        {
        }

        public static string ShaderTypeName => "Wire";

        public static int TransferSize => 32;

        public static int ReferenceCount => TCount.Count;

        public static IReadOnlyList<ShaderTransferField> TransferFields => throw new InvalidOperationException("Diagnostics disabled.");

        internal uint Value { get; set; }

        internal IGpuRef<object>? Reference { get; set; }

        internal string? Mode { get; set; }

        internal Exception? Failure { get; set; }

        internal int Writes => _counter.Value;

        internal int Probes { get; private set; }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            if (typeof(TWriter).Name.Contains("Snapshot", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Root selection must not capture a numeric snapshot first.");
            }

            _counter.Value++;
            if (Failure is { } failure)
            {
                throw failure;
            }

            if (Mode == "missing")
            {
                return;
            }

            if (Mode == "wrong-size")
            {
                uint small = Value;
                writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in small, 1)));
                return;
            }

            var wire = new Wire { Value = Value };
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in wire, 1));
            writer.WriteValue(bytes[..16]);
            if (Mode == "overflow-prefix")
            {
                writer.WriteValue(bytes[..1]);
            }

            if (Reference != null)
            {
                writer.WriteReference(Reference);
            }
            else
            {
                writer.WriteValue(bytes[16..]);
            }

            if (Mode is "extra-reference" or "twice")
            {
                writer.WriteReference(Reference);
            }
        }
    }

    private readonly struct FailingDiagnosticArguments : IShaderArguments
    {
        internal static Exception Failure = new InvalidOperationException();

        public static string ShaderTypeName => "Wire";

        public static int TransferSize => 4;

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields => throw Failure;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            uint value = 0;
            writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
        }
    }

    private struct NumericArguments : IShaderArguments
    {
        public static string ShaderTypeName => "Wire";

        public static int TransferSize => 4;

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields => [new("Value", 0, 4, typeof(uint))];

        internal uint Value { get; set; }

        internal int Probes { get; private set; }

        internal Exception? Failure { get; init; }

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            uint value = Value;
            writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
        }
    }

    // Isolated test sink; this is not common production storage or a native GPU allocation.
    private sealed class Storage(int size) : ITestShaderRootStorage
    {
        private bool _sealed;

        public int Size => Bytes.Length;

        internal byte[] Bytes { get; } = new byte[size];

        internal int Writes { get; private set; }

        internal int Seals { get; private set; }

        internal int Disposes { get; private set; }

        internal bool ThrowOnDispose { get; init; }

        public void Write(ReadOnlySpan<byte> bytes, int offset)
        {
            if (_sealed)
            {
                throw new InvalidOperationException("Final storage is immutable after seal.");
            }

            bytes.CopyTo(Bytes.AsSpan(offset, bytes.Length));
            Writes++;
        }

        public void Seal()
        {
            Seals++;
            _sealed = true;
        }

        public void Dispose()
        {
            Disposes++;
            if (ThrowOnDispose)
            {
                throw new InvalidOperationException("Cleanup failed.");
            }
        }
    }

    private sealed class StorageFactory
    {
        internal List<Storage> Items { get; } = [];

        internal int Calls { get; private set; }

        internal bool ThrowOnDispose { get; set; }

        internal ITestShaderRootStorage Create(int size)
        {
            Calls++;
            var storage = new Storage(size) { ThrowOnDispose = ThrowOnDispose };
            Items.Add(storage);
            return storage;
        }
    }

    private sealed class Reference(IArgumentTable table, object resource) : IGpuRef<object>, IShaderReference
    {
        public object Table => table;

        public object Resource => resource;

        public ShaderBufferAccess BufferAccess => ShaderBufferAccess.ReadOnly;

        public ulong RegistrationOffsetInBytes => 0;

        public ulong RegistrationSizeInBytes => SizeInBytes;

        public uint Slot => 0;

        public ulong OffsetInBytes => 0;

        public ulong SizeInBytes => 16;

        public ulong Count => 1;

        public IGpuRef<object> GetElement(ulong index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    }

    private sealed class DataSource : IShaderDataSource
    {
        public IShaderDataLayout Layout { get; } = new ElementLayout();

        public ulong SizeInBytes => 16;

        public MemoryPreference Memory => MemoryPreference.Automatic;

        public object ShaderHandle => this;

        internal int Reads { get; private set; }

        public bool TryGetDependencies([NotNullWhen(true)] out IShaderReferenceMetadata? dependencies)
        {
            Reads++;
            throw new InvalidOperationException("Expected command-local metadata reader.");
        }

        public void ValidateAlive()
        {
        }
    }

    private sealed class ElementLayout : IShaderDataLayout
    {
        public string Name => "Wire";

        public int Size => 16;

        public bool Matches(IShaderDataLayout layout) => ReferenceEquals(this, layout);
    }

    private sealed class Table : IArgumentTable
    {
        public uint TextureCapacity => 1;

        public uint SamplerCapacity => 1;

        public uint BufferCapacity => 1;

        public IGpuRef<IGraphicsTextureView> WriteTexture(uint slot, IGraphicsTextureView view) => throw new NotSupportedException();

        public IGpuRef<IGraphicsSampler> WriteSampler(uint slot, IGraphicsSampler sampler) => throw new NotSupportedException();

        public IGpuRef<T> WriteBuffer<T>(uint slot, BufferSlice<T> range, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
            where T : unmanaged => throw new NotSupportedException();

        public IGpuRef<T> WriteBuffer<T>(uint slot, ShaderDataSlice<T> range)
            where T : struct, IShaderArguments => throw new NotSupportedException();

        public void ReleaseTexture(uint slot) => throw new NotSupportedException();

        public void ReleaseSampler(uint slot) => throw new NotSupportedException();

        public void ReleaseBuffer(uint slot) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
