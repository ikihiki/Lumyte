using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Protects same-precision IEEE alpha arithmetic and rounding.</summary>
public sealed partial class ColorIeeeFastPathTests
{
    private static void Check<T>()
        where T : IFloatingPointIeee754<T>
    {
        T negativeZero = -T.Zero;
        T alpha = T.CreateChecked(0.5);
        var input = new LRgba<T>(negativeZero, T.Epsilon, T.CreateChecked(0.3), alpha);
        LRgba<T> associated = input.PremultiplyLinear<T>();
        Assert.True(T.IsNegative(associated.R));
        Assert.Equal(input.G * alpha, associated.G);
        Assert.Equal(input.B * alpha, associated.B);
        LRgba<T> straight = input.UnpremultiplyLinear<T>();
        Assert.True(T.IsNegative(straight.R));
        Assert.Equal(input.G / alpha, straight.G);
        Assert.Equal(input.B / alpha, straight.B);
    }
}
