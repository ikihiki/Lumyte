using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent packed-word and typed-batch contract tests.</summary>
public sealed partial class TypedPackedPixelTests
{
    private static void CheckRaw<TPixel>(TPixel pixel, uint word, ColorByteOrder order)
        where TPixel : IPackedColorPixel<TPixel>
    {
        int size = TPixel.ByteSize;
        byte[] expected = Enumerable.Range(0, size).Select(i => (byte)(word >> (8 * (order == ColorByteOrder.LittleEndian ? i : size - 1 - i)))).ToArray();
        byte[] bytes = Enumerable.Repeat((byte)0xAB, size + 1).ToArray();
        Assert.Equal(size, pixel.Write(bytes, order));
        Assert.Equal(expected, bytes[..size]);
        Assert.Equal(0xAB, bytes[^1]);
        Assert.Equal(pixel, TPixel.Read(bytes, order));
        Assert.Throws<ArgumentException>(() => pixel.Write(bytes.AsSpan(0, size - 1), order));
        Assert.Throws<ArgumentException>(() => TPixel.Read(bytes.AsSpan(0, size - 1), order));
        Assert.Throws<ArgumentOutOfRangeException>(() => pixel.Write(bytes, (ColorByteOrder)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => TPixel.Read(bytes, (ColorByteOrder)99));
        Assert.Equal(expected, bytes[..size]);
        TPixel[] source = [pixel, pixel];
        byte[] batch = Enumerable.Repeat((byte)0xAB, (size * 2) + 1).ToArray();
        Color.WritePackedPixels<TPixel>(source, batch, order);
        Assert.Equal(expected.Concat(expected), batch[..^1]);
        Assert.Equal(0xAB, batch[^1]);
        var decoded = new TPixel[2];
        Color.ReadPackedPixels<TPixel>(batch, decoded, order);
        Assert.Equal(source, decoded);
    }

    private static Span<RawRgb565> OversizedPixels() => MemoryMarshal.CreateSpan(ref Unsafe.NullRef<RawRgb565>(), (int.MaxValue / 2) + 1);
}
