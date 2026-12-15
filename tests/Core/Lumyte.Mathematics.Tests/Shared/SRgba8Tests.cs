using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Checks semantic byte codes independently of the native conversion implementation.</summary>
public sealed partial class SRgba8Tests
{
    private static SRgba8 InComponent(int component, byte value) => new(
        component == 0 ? value : (byte)0,
        component == 1 ? value : (byte)0,
        component == 2 ? value : (byte)0,
        component == 3 ? value : (byte)0);

    private static SRgba<T> InNormalizedComponent<T>(int component, T value)
        where T : INumber<T> => new(
            component == 0 ? value : T.Zero,
            component == 1 ? value : T.Zero,
            component == 2 ? value : T.Zero,
            component == 3 ? value : T.Zero);

    private static void AssertBits(SRgba<float> expected, SRgba<float> actual)
    {
        Assert.Equal(BitConverter.SingleToInt32Bits(expected.R), BitConverter.SingleToInt32Bits(actual.R));
        Assert.Equal(BitConverter.SingleToInt32Bits(expected.G), BitConverter.SingleToInt32Bits(actual.G));
        Assert.Equal(BitConverter.SingleToInt32Bits(expected.B), BitConverter.SingleToInt32Bits(actual.B));
        Assert.Equal(BitConverter.SingleToInt32Bits(expected.A), BitConverter.SingleToInt32Bits(actual.A));
    }
}
