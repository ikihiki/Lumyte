using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Shared;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks the selected argument table across all reachable shader references without a GPU.</summary>
public sealed partial class ArgumentTableBindingTests
{
    /// <summary>Supplies the immutable reference-slot count for a specialized test wire type.</summary>
    private interface IReferenceCount
    {
        /// <summary>Gets the exact number of wire slots.</summary>
        static abstract int Count { get; }
    }

    private static ShaderRootArguments Root(IShaderReference reference) =>
        ShaderRootArguments.Create("arguments", "Pools", 64, new ShaderDependencyMetadata([reference]));

    private static byte[] Encode(ShaderValue value)
    {
        byte[] bytes = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, ((IShaderReference)value.Reference!).Slot);
        return bytes;
    }

    private readonly struct FourReferences : IReferenceCount
    {
        public static int Count => 4;
    }

    private struct PoolArguments<TCount>(IGpuRef<uint>[] references) : IShaderArguments
        where TCount : struct, IReferenceCount
    {
        public static string ShaderTypeName => "Pools";

        public static int TransferSize => 64;

        public static int ReferenceCount => TCount.Count;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            Wire wire = default;
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in wire, 1));
            if (references.Length != TCount.Count)
            {
                throw new ArgumentException("Reference array must match the specialized wire type.");
            }

            foreach (IGpuRef<uint> reference in references)
            {
                writer.WriteReference(reference);
            }

            if (references.Length < 4)
            {
                writer.WriteValue(bytes[(references.Length * 16)..]);
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Size = 64)]
        private struct Wire
        {
            public uint Padding;
        }
    }

    private sealed class Reference(IArgumentTable table, object resource, ulong count = 1, uint slot = 0, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly) : IShaderReference, IGpuRef<uint>
    {
        public object Table => table;

        public ShaderBufferAccess BufferAccess => access;

        public object Resource => resource;

        public uint Slot => slot;

        public ulong OffsetInBytes => 0;

        public ulong SizeInBytes => count * 16;

        public ulong RegistrationOffsetInBytes => 0;

        public ulong RegistrationSizeInBytes => SizeInBytes;

        public ulong Count => count;

        public IGpuRef<uint> GetElement(ulong index) => throw new NotSupportedException();
    }

    private sealed class RawSource : IShaderRawBuffer
    {
        public Type ElementType => typeof(uint);

        public string ShaderTypeName => "uint";

        public BufferUsage Usage => BufferUsage.ShaderRead | BufferUsage.ShaderWrite;

        public ulong SizeInBytes => 16;

        public object ShaderHandle => this;
    }

    private sealed class DataSource : IShaderDataSource
    {
        public IShaderDataLayout Layout { get; } = new ElementLayout();

        public ulong SizeInBytes => 32;

        public MemoryPreference Memory => MemoryPreference.Automatic;

        public object ShaderHandle => this;

        internal Dictionary<ulong, IShaderReferenceMetadata> Values { get; } = [];

        internal int Reads { get; private set; }

        internal bool Tracking { get; init; } = true;

        public bool TryGetDependencies([NotNullWhen(true)] out IShaderReferenceMetadata? dependencies)
        {
            Reads++;
            if (!Tracking)
            {
                dependencies = null;
                return false;
            }

            dependencies = new ShaderDependencyMetadata(Values.Values.SelectMany(value => value.References));
            return true;
        }

        public void ValidateAlive()
        {
        }
    }

    private sealed class ElementLayout : IShaderDataLayout
    {
        public string Name => "Values";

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
