using System.Numerics;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Exercises ordered numeric point and segment storage without fractional truncation.</summary>
public sealed partial class NumericPointSegmentTests
{
    /// <summary>All built-in ordered numeric types support storage and representable metrics.</summary>
    [Fact]
    public void BuiltinNumericTypesSupportMetrics()
    {
        Check<byte>();
        Check<sbyte>();
        Check<short>();
        Check<ushort>();
        Check<int>();
        Check<uint>();
        Check<long>();
        Check<ulong>();
        Check<nint>();
        Check<nuint>();
        Check<Int128>();
        Check<UInt128>();
        Check<BigInteger>();
        Check<Half>();
        Check<float>();
        Check<double>();
        Check<decimal>();
    }

    /// <summary>Integer distances and projections never silently truncate.</summary>
    [Fact]
    public void FractionalIntegerResultsRequireExplicitPrecision()
    {
        var origin = new Point2D<int>(0, 0);
        var diagonal = new Point2D<int>(1, 1);
        Assert.Throws<ArithmeticException>(() => origin.DistanceTo(diagonal));
        Assert.Equal(Math.Sqrt(2), origin.DistanceTo<double>(diagonal), 14);
        Assert.Equal(2, origin.DistanceSquared(diagonal));
        var segment = new Segment2D<int>(origin, diagonal);
        var query = new Point2D<int>(1, 0);
        Assert.Throws<ArithmeticException>(() => segment.ClosestPoint(query));
        Assert.Throws<ArithmeticException>(() => segment.DistanceTo(query));
        Assert.Throws<ArithmeticException>(() => segment.DistanceSquared(query));
        Assert.Equal(new Point2D<decimal>(0.5m, 0.5m), segment.ClosestPoint<decimal>(query));
        Assert.Equal(0.5m, segment.DistanceSquared<decimal>(query));
        Assert.Equal(Math.Sqrt(0.5), segment.DistanceTo<double>(query), 14);
    }

    /// <summary>Unsigned subtraction and overflowing products do not corrupt predicates.</summary>
    [Fact]
    public void UnsignedAndDecimalIntersectionsAreExact()
    {
        var first = new Segment2D<ulong>(new(ulong.MaxValue, 0), new(0, ulong.MaxValue));
        var second = new Segment2D<ulong>(new(0, 0), new(ulong.MaxValue, ulong.MaxValue));
        Assert.True(first.Intersects(second));
        var decimalFirst = new Segment2D<decimal>(new(decimal.MinValue, 0), new(decimal.MaxValue, 0));
        Assert.True(decimalFirst.Intersects(new(new(0, -1), new(0, 1))));
        Assert.Equal(ulong.MaxValue, new Point2D<ulong>(ulong.MaxValue, 0).DistanceTo(default));
    }

    /// <summary>Huge integer coordinates retain low-order geometry far beyond double range.</summary>
    [Fact]
    public void BigIntegerGeometryDoesNotNarrowCoordinates()
    {
        var huge = BigInteger.Pow(10, 400);
        var start = new Point2D<BigInteger>(huge, huge);
        var end = new Point2D<BigInteger>(huge + 3, huge + 4);
        Assert.Equal(new BigInteger(5), start.DistanceTo(end));
        Assert.Equal(new BigInteger(25), start.DistanceSquared(end));
        var axis = new Segment2D<BigInteger>(start, new(huge + 10, huge));
        Assert.Equal(new Point2D<BigInteger>(huge + 3, huge), axis.ClosestPoint(end));
        Assert.Equal(new BigInteger(4), axis.DistanceTo(end));
        Assert.True(axis.Intersects(new(new(huge + 3, huge - 1), new(huge + 3, huge + 1))));
        Assert.Equal(huge * 5, new Point2D<BigInteger>(huge * 3, huge * 4).DistanceTo(default));
    }

    /// <summary>Decimal square roots stay decimal and avoid squared range overflow.</summary>
    [Fact]
    public void DecimalMetricsKeepDecimalPrecision()
    {
        decimal distance = new Point2D<decimal>(1, 1).DistanceTo(default);
        Assert.InRange(distance, 1.414213562373095048801688724m, 1.414213562373095048801688725m);
        Assert.Equal(decimal.MaxValue, new Point2D<decimal>(decimal.MaxValue, 0).DistanceTo(default));
        Assert.Equal(0.0000000000000000000000000001m, new Point2D<decimal>(0.0000000000000000000000000001m, 0).DistanceTo(default));
    }

    /// <summary>Three-dimensional projection supports integral and fractional result choices.</summary>
    [Fact]
    public void ThreeDimensionalMetricsSupportExplicitResults()
    {
        var segment = new Segment3D<int>(new(0, 0, 0), new(1, 1, 0));
        var query = new Point3D<int>(1, 0, 2);
        Assert.Throws<ArithmeticException>(() => segment.ClosestPoint(query));
        Assert.Equal(new Point3D<double>(0.5, 0.5, 0), segment.ClosestPoint<double>(query));
        Assert.Equal(4.5m, segment.DistanceSquared<decimal>(query));
        Assert.Equal(Math.Sqrt(4.5), segment.DistanceTo<double>(query), 14);
        Assert.Equal(new Point3D<decimal>(1, 0, 2), query.ConvertChecked<decimal>());
        Assert.Throws<OverflowException>(() => new Point2D<int>(256, 0).ConvertChecked<byte>());
    }

    /// <summary>Explicit floating results scale huge intermediates and tiny projection parameters.</summary>
    [Fact]
    public void ExplicitMetricsScaleBeforeConversion()
    {
        var huge = BigInteger.Pow(10, 400);
        var segment = new Segment2D<BigInteger>(default, new(huge, 0));
        Assert.Equal(new Point2D<double>(1, 0), segment.ClosestPoint<double>(new(1, huge)));
        var large = BigInteger.Pow(10, 200);
        double distance = new Point2D<BigInteger>(large, large).DistanceTo<double>(default);
        Assert.InRange(distance / 1e200, 1.414213562373094, 1.414213562373096);
        var oblique = new Segment2D<BigInteger>(default, new(huge, 1));
        double squared = oblique.DistanceSquared<double>(new(1, 1));
        Assert.InRange(squared, 0.99999999999999, 1.00000000000001);
    }

    /// <summary>Explicit metrics convert only the final exact result, never the input coordinates.</summary>
    [Fact]
    public void ExplicitIeeeMetricsDoNotTruncateCoordinates()
    {
        Assert.Throws<ArithmeticException>(() => new Point2D<double>(0.9, 0).DistanceSquared<int>(default));
        Assert.Throws<ArithmeticException>(() => new Point2D<double>(1.9, 0).DistanceTo<int>(default));
        Assert.Throws<ArithmeticException>(() => new Point3D<double>(0.9, 0, 0).DistanceSquared<int>(default));
        Assert.Throws<ArithmeticException>(() => new Point3D<double>(1.9, 0, 0).DistanceTo<int>(default));
        Assert.Equal(3u, default(Point2D<double>).DistanceTo<uint>(new(3, 0)));
        Assert.Equal(49u, default(Point3D<double>).DistanceSquared<uint>(new(2, 3, 6)));
        Assert.Equal(1f, new Point2D<double>(16777217, 0).DistanceTo<float>(new(16777216, 0)));
        Assert.Equal(1f, new Point3D<double>(16777217, 0, 0).DistanceSquared<float>(new(16777216, 0, 0)));
        Assert.Equal(1m, new Point2D<double>(double.Epsilon, 0).DistanceTo<decimal>(new(1, 0)));
        Assert.Equal(1, new Point2D<Half>((Half)1, (Half)0).DistanceTo<int>(default));
        Assert.Throws<ArithmeticException>(() => new Point2D<float>(0.5f, 0).DistanceTo<int>(default));
    }

    /// <summary>Projection and distances retain the original IEEE coordinates for explicit result types.</summary>
    [Fact]
    public void ExplicitIeeeSegmentsDoNotTruncateCoordinates()
    {
        var segment = new Segment2D<double>(new(0.9, 0), new(2.9, 0));
        Assert.Throws<ArithmeticException>(() => segment.ClosestPoint<int>(new(1.9, 0)));
        Assert.Throws<ArithmeticException>(() => segment.DistanceTo<int>(new(1.9, 0.9)));
        Assert.Throws<ArithmeticException>(() => segment.DistanceSquared<int>(new(1.9, 0.9)));
        var space = new Segment3D<double>(new(0.9, 0, 0), new(2.9, 0, 0));
        Assert.Throws<ArithmeticException>(() => space.ClosestPoint<int>(new(1.9, 0, 0)));
        Assert.Throws<ArithmeticException>(() => space.DistanceTo<int>(new(1.9, 0.9, 0)));
        Assert.Throws<ArithmeticException>(() => space.DistanceSquared<int>(new(1.9, 0.9, 0)));
        var narrow = new Segment2D<double>(new(16777216, 0), new(16777218, 0));
        Assert.Equal(1f, narrow.DistanceTo<float>(new(16777217, 1)));
        Assert.Equal(1u, segment.DistanceTo<uint>(new(1.9, 1)));
    }

    /// <summary>Decimal rational conversion rounds once to a 96-bit mantissa using nearest-even.</summary>
    [Fact]
    public void DecimalRationalMetricsRoundOnceToNearestEven()
    {
        var thirds = new Segment3D<int>(default, new(1, 1, 1));
        Assert.Equal(0.6666666666666666666666666667m, thirds.ClosestPoint<decimal>(new(2, 0, 0)).X);
        var large = new Segment3D<BigInteger>(new(new BigInteger(10000000000000000000000000000m), 0, 0), new(new BigInteger(10000000000000000000000000000m) + 1, 1, 1));
        Assert.Equal(10000000000000000000000000001m, large.ClosestPoint<decimal>(new(new BigInteger(10000000000000000000000000000m) + 2, 0, 0)).X);
        var offset = new BigInteger(10000000000000000000000000000m);
        var halfway = new Segment2D<BigInteger>(new(offset, 0), new(offset + 1, 1));
        Assert.Equal(10000000000000000000000000000m, halfway.ClosestPoint<decimal>(new(offset + 1, 0)).X);
        var halfwayOdd = new Segment2D<BigInteger>(new(offset + 1, 0), new(offset + 2, 1));
        Assert.Equal(10000000000000000000000000002m, halfwayOdd.ClosestPoint<decimal>(new(offset + 2, 0)).X);
        const decimal Tiny = 0.0000000000000000000000000001m;
        Assert.Equal(Tiny, new Point2D<decimal>(Tiny, Tiny).DistanceTo(default));
        Assert.Equal(2 * Tiny, new Point3D<decimal>(Tiny, Tiny, Tiny).DistanceTo(default));
    }

    /// <summary>IEEE results round the full rational once, including signed halfway cases.</summary>
    [Fact]
    public void IeeeRationalMetricsRoundOnceToTargetPrecision()
    {
        Assert.Equal(16777218f, new Point2D<decimal>(16777217.1m, 0).DistanceTo<float>(default));
        Assert.Equal(9007199254740994d, new Point2D<decimal>(9007199254740993.1m, 0).DistanceTo<double>(default));
        Assert.Equal((Half)2050, new Point2D<decimal>(2049.1m, 0).DistanceTo<Half>(default));
        var segment = new Segment2D<decimal>(new(16777216, 0), new(16777218, 0));
        Assert.Equal(16777218f, segment.ClosestPoint<float>(new(16777217.1m, 0)).X);
        CheckRationalRounding<float>(16777216m);
        CheckRationalRounding<double>(9007199254740992m);
        CheckRationalRounding<Half>(2048m);
        CheckBinaryBoundaries<Half>(10, 15);
        CheckBinaryBoundaries<float>(23, 127);
        CheckBinaryBoundaries<double>(52, 1023);
    }

    /// <summary>Factories reject nonfinite values and reset failed outputs.</summary>
    [Fact]
    public void CoordinateFactoriesRejectNonfiniteValues()
    {
        CheckNonfinite<Half>();
        CheckNonfinite<float>();
        CheckNonfinite<double>();
    }

    /// <summary>Span copies retain reference-containing arbitrary-precision coordinates without aliasing.</summary>
    [Fact]
    public void BigIntegerCoordinateSpansPreserveFullPrecision()
    {
        var huge = BigInteger.Pow(10, 400);
        BigInteger[] coordinates = [huge, huge + 1, huge + 2];
        var plane = Point2D<BigInteger>.FromCoordinates(coordinates.AsSpan(0, 2));
        var space = Point3D<BigInteger>.FromCoordinates(coordinates);
        coordinates[0] = 0;
        var destination = new BigInteger[3];
        space.CopyTo(destination);
        Assert.Equal(huge, destination[0]);
        Assert.Equal(huge + 1, destination[1]);
        Assert.Equal(huge + 2, destination[2]);
        plane.CopyTo(destination);
        Assert.Equal(huge, destination[0]);
        Assert.Equal(huge + 2, destination[2]);
    }
}
