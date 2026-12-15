using System.Numerics;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Regression coverage for outward-rounded rectangle enclosures.</summary>
public sealed partial class ReviewEnclosingBoundsTests
{
    private static void CheckDecimalWrapper<T>()
        where T : INumber<T> => Check(T.CreateChecked(-10000000000000000000000000000m), T.CreateChecked(0.1m));

    private static void Check<T>(T min, T max)
        where T : INumber<T>
    {
        var lower = new Point2D<T>(min, min);
        var upper = new Point2D<T>(max, max);
        var bounds = Rect2D<T>.FromMinMax(lower, upper);
        Assert.True(bounds.Contains(lower));
        Assert.True(bounds.Contains(upper));
        Assert.Equal(bounds, Rect2D<T>.FromPoints([upper, lower, upper]));
        Assert.True(Rect2D<T>.TryFromPoints([lower, upper], out Rect2D<T> attempted));
        Assert.Equal(bounds, attempted);
        var first = new Rect2D<T>(min, min, T.Zero, T.Zero);
        var second = new Rect2D<T>(max, max, T.Zero, T.Zero);
        Assert.Equal(bounds, first.Union(second));
        Assert.Equal(bounds, second.Union(first));
    }
}
