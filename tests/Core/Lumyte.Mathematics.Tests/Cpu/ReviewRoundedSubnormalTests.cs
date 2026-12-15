using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Regressions for PR128comment4552694976 and the downward IEEE clamp policy.</summary>
public sealed partial class ReviewRoundedSubnormalTests
{
    /// <summary>Odd subnormal extents clamp down to a safe representable radius.</summary>
    [Fact]
    public void DoubleOddSubnormalClampRoundsDown() => CheckOddSubnormals<double>();

    /// <summary>Single precision follows the same downward-clamp and containment policy.</summary>
    [Fact]
    public void FloatOddSubnormalClampRoundsDown() => CheckOddSubnormals<float>();

    /// <summary>Half precision follows the same downward-clamp and containment policy.</summary>
    [Fact]
    public void HalfOddSubnormalClampRoundsDown() => CheckOddSubnormals<Half>();

    /// <summary>The reported case now constructs safely; constructor rejection is no longer accepted.</summary>
    [Fact]
    public void ReportedDoubleCaseConstructsWithSafeDownwardClamp()
    {
        var rounded = new RoundedRect2D<double>(new(0, 0, 3 * double.Epsilon, 3 * double.Epsilon), 2 * double.Epsilon);
        Assert.Equal(double.Epsilon, rounded.Radius);
        Assert.True(rounded.Contains(new(double.Epsilon, double.Epsilon)));
        _ = rounded.Contains(default);
    }

    /// <summary>Finite extremes clamp without overflowing twice the requested radius.</summary>
    [Fact]
    public void FiniteExtremeClampAndZeroExtentRemainValid()
    {
        CheckExtreme<double>(double.MaxValue);
        CheckExtreme<float>(float.MaxValue);
        CheckExtreme<Half>(Half.MaxValue);
    }

    /// <summary>Discrete scalars retain exact-half rejection.</summary>
    [Fact]
    public void IntegerScalarClampPolicyIsUnchanged()
    {
        var bounds = new Rect2D<int>(0, 0, 3, 3);
        Assert.Throws<ArgumentException>(() => new RoundedRect2D<int>(bounds, 2));
        Assert.False(RoundedRect2D<int>.TryCreate(bounds, 2, out _));
        Assert.Equal(1, new RoundedRect2D<int>(bounds, 1).Radius);
    }

    /// <summary>Decimal's smallest odd extents retain exact-half rejection, unlike IEEE rounding.</summary>
    [Fact]
    public void DecimalHalfRepresentabilityIsPreserved()
    {
        const decimal Unit = 0.0000000000000000000000000001m;
        var bounds = new Rect2D<decimal>(0, 0, 3 * Unit, 3 * Unit);
        Assert.Throws<ArgumentException>(() => new RoundedRect2D<decimal>(bounds, 2 * Unit));
        Assert.False(RoundedRect2D<decimal>.TryCreate(bounds, 2 * Unit, out RoundedRect2D<decimal> rejected));
        Assert.Equal(default, rejected);
        var small = new RoundedRect2D<decimal>(bounds, Unit);
        Assert.True(small.Contains(new(Unit, Unit)));
        Assert.False(small.Contains(default));
        var ordinary = new RoundedRect2D<decimal>(new(0, 0, 3, 3), 2);
        Assert.Equal(1.5m, ordinary.Radius);
        Assert.True(ordinary.Contains(new(1.5m, 0)));
    }
}
