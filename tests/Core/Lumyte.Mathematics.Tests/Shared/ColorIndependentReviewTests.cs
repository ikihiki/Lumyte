using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent adversarial checks of exact rounding and reference-containing alias safety.</summary>
public sealed partial class ColorIndependentReviewTests
{
    private static void WriteAliased(SRgba<BigInteger>[] pixels, int offset)
    {
        ref byte first = ref Unsafe.As<SRgba<BigInteger>, byte>(ref pixels[0]);
        Span<byte> bytes = MemoryMarshal.CreateSpan(ref Unsafe.Add(ref first, offset), 8);
        Color.WritePixels<SRgba<BigInteger>>(pixels, bytes, ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian);
    }

    private static void DecodeAliased(SRgba<BigInteger>[] pixels, int offset)
    {
        ref byte first = ref Unsafe.As<SRgba<BigInteger>, byte>(ref pixels[0]);
        ReadOnlySpan<byte> bytes = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref first, offset), 8);
        Color.DecodePixels<SRgba<BigInteger>>(bytes, pixels, ColorComponentEncoding.Unorm8, ColorByteOrder.LittleEndian);
    }
}
