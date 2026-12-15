using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent adversarial checks for typed pixel numerical and batch contracts.</summary>
public sealed partial class TypedColorNumericalReviewTests
{
    private static void CheckManagedOverlap<T>()
        where T : INumber<T>
    {
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<SRgba<T>>());
        SRgba<T>[] pixels = [new(T.One, T.Zero, T.One, T.One), new(T.One, T.Zero, T.One, T.One), new(T.One, T.Zero, T.One, T.One)];
        var before = (SRgba<T>[])pixels.Clone();
        int size = Unsafe.SizeOf<SRgba<T>>();
        foreach (int offset in new[] { 0, size - 1 })
        {
            Assert.Throws<ArgumentException>(() => Color.DecodePixels<SRgba<T>>(AliasBytes(pixels, offset), pixels.AsSpan(0, 1), ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian));
            Assert.Throws<ArgumentException>(() => Color.WritePixels<SRgba<T>>(pixels.AsSpan(0, 1), AliasBytes(pixels, offset), ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian));
            Assert.Equal(before, pixels);
        }

        byte[] separate = new byte[12];
        Color.WritePixels<SRgba<T>>(pixels, separate, ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian);
        var decoded = new SRgba<T>[3];
        Color.DecodePixels<SRgba<T>>(separate, decoded, ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian);
        Assert.Equal(pixels, decoded);
        SRgba<T>[] failing = [pixels[0], new(T.One, T.Zero, T.One, T.CreateChecked(2)), pixels[2]];
        byte[] target = Enumerable.Repeat((byte)0xAB, 15).ToArray();
        Assert.Throws<ArgumentOutOfRangeException>(() => Color.WritePixels<SRgba<T>>(failing, target, ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian));
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, target[..4]);
        Assert.All(target[4..], value => Assert.Equal(0xAB, value));
        byte[] saved = (byte[])target.Clone();
        Assert.Throws<ArgumentException>(() => Color.WritePixels<SRgba<T>>(failing, target.AsSpan(0, 11), ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian));
        Assert.Throws<ArgumentOutOfRangeException>(() => Color.WritePixels<SRgba<T>>(pixels, target, ColorComponentEncoding.Unorm8, (ColorByteOrder)99));
        Assert.Equal(saved, target);
    }

    private static Span<byte> AliasBytes<T>(T[] pixels, int offset) => MemoryMarshal.CreateSpan(ref Unsafe.Add(ref Unsafe.As<T, byte>(ref pixels[0]), offset), 4);
}
