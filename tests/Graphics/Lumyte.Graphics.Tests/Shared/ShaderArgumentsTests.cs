using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks direct bulk argument serialization without a codec registry.</summary>
public sealed partial class ShaderArgumentsTests
{
    private static void WriteStack<T>(in T value, ref StackWriter writer)
        where T : struct, IShaderArguments => value.Write(ref writer);

    private static void Write<T>(in T value, ref CountingWriter writer)
        where T : struct, IShaderArguments => value.Write(ref writer);

    private readonly record struct ManualArguments(uint Value) : IShaderArguments
    {
        public static string ShaderTypeName => "ManualArguments";

        public static int TransferSize => sizeof(uint);

        public static int ReferenceCount => 0;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in this, 1)));
    }

    private readonly record struct CustomRootArguments(uint Value) : IShaderArguments
    {
        public static string RootParameter => "scene";

        public static string ShaderTypeName => "SceneArguments";

        public static int TransferSize => sizeof(uint);

        public static int ReferenceCount => 0;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct => writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in this, 1)));
    }

    private struct CountingWriter(int capacity) : IShaderValueWriter
    {
        public int Count { get; private set; }

        public int Bytes { get; private set; }

        public int ReferenceCount { get; private set; }

        public void WriteValue(ReadOnlySpan<byte> value)
        {
            if (value.Length > capacity - Bytes)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            Count++;
            Bytes += value.Length;
        }

        public void WriteReference<T>(IGpuRef<T>? value)
        {
            if (capacity - Bytes < 16)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            ReferenceCount++;
            Bytes += 16;
        }
    }

    private ref struct StackWriter(Span<byte> destination) : IShaderValueWriter
    {
        private Span<byte> _destination = destination;

        public void WriteValue(ReadOnlySpan<byte> value) => value.CopyTo(_destination);

        public void WriteReference<T>(IGpuRef<T>? value) => throw new InvalidOperationException("Numeric-only test writer.");
    }

    private sealed class TestReference : IGpuRef<uint>
    {
        public ulong Count => 1;

        public IGpuRef<uint> GetElement(ulong index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    }
}
