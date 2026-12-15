using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks consecutive raw capture and independent historical wire bytes.</summary>
public sealed partial class ShaderNumericCaptureTests
{
    private static void WriteNumber<TWriter>(ref TWriter writer, int value)
        where TWriter : IShaderValueWriter, allows ref struct
        => writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));

    private readonly record struct NumericArguments(int Count, int Bits) : IShaderArguments
    {
        public static string ShaderTypeName => "NumericArguments";

        public static int TransferSize => 400;

        public static int ReferenceCount => 0;

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            for (int i = 0; i < Count; i++)
            {
                float value = BitConverter.Int32BitsToSingle(unchecked(Bits + i));
                writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
            }

            writer.WriteValue(new byte[TransferSize - (Count * 4)]);
        }
    }

    private readonly record struct AliasedArguments(List<string> Calls, TestReference Reference) : IShaderArguments
    {
        public static string ShaderTypeName => "AliasedArguments";

        public static int TransferSize => 36;

        public static int ReferenceCount => 1;

        public static IReadOnlyList<ShaderTransferField> TransferFields =>
            [new("First", 0, 4, typeof(int)), new("Second", 4, 4, typeof(int)), new("Texture", 8, 16, typeof(ShaderReferenceSlot), true), new("Third", 24, 4, typeof(int)), new("Fourth", 28, 4, typeof(int)), new("Fifth", 32, 4, typeof(int))];

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            Calls.Add("write");
            WriteNumber(ref writer, 11);
            WriteNumber(ref writer, 22);
            Append(ref writer, Reference);
            WriteNumber(ref writer, 44);
            WriteNumber(ref writer, 55);
        }

        private static void Append<TWriter>(ref TWriter alias, TestReference reference)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            alias.WriteReference<IGraphicsTextureView>(reference);
            WriteNumber(ref alias, 33);
        }
    }

    private readonly struct UnsupportedArguments : IShaderArguments
    {
        public static string ShaderTypeName => "UnsupportedArguments";

        public static int TransferSize => 8;

        public static int ReferenceCount => 0;

        public static IReadOnlyList<ShaderTransferField> TransferFields => [new("Unsupported", 0, 8, typeof(long))];

        public void Write<TWriter>(ref TWriter writer)
            where TWriter : IShaderValueWriter, allows ref struct
        {
            long value = 1;
            writer.WriteValue(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1)));
        }
    }

    private sealed class TestReference : IGpuRef<IGraphicsTextureView>
    {
        public ulong Count => 1;

        public IGpuRef<IGraphicsTextureView> GetElement(ulong index) => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    }
}
