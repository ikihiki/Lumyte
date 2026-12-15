using System.Numerics;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Exercises ordered numeric point and segment storage without fractional truncation.</summary>
public sealed partial class NumericPointSegmentTests
{
    private static void CheckRationalRounding<T>(decimal lower)
        where T : IFloatingPointIeee754<T>
    {
        foreach (decimal sign in new[] { 1m, -1m })
        {
            var segment = new Segment2D<decimal>(new(sign * lower, 0), new(sign * (lower + 4), 0));
            Assert.Equal(T.CreateChecked(sign * lower), segment.ClosestPoint<T>(new(sign * (lower + 1), 0)).X);
            Assert.Equal(T.CreateChecked(sign * (lower + 4)), segment.ClosestPoint<T>(new(sign * (lower + 3), 0)).X);
            Assert.Equal(T.CreateChecked(sign * (lower + 2)), segment.ClosestPoint<T>(new(sign * (lower + 1.1m), 0)).X);
        }

        // A decimal perturbation smaller than double/float precision must not disappear
        // in a wider floating intermediate before rounding to float/Half.
        decimal midpoint = typeof(T) == typeof(Half) ? 1.00048828125m : 1.000000059604644775390625m;
        if (typeof(T) != typeof(double))
        {
            var segment = new Segment2D<decimal>(new(1, 0), new(2, 0));
            Assert.Equal(T.BitIncrement(T.One), segment.ClosestPoint<T>(new(midpoint + 0.0000000000000000000000000001m, 0)).X);
        }
    }

    private static void CheckBinaryBoundaries<T>(int fractionBits, int bias)
        where T : IFloatingPointIeee754<T>
    {
        // Projection onto (n, 1) produces y = k / (n*n + 1).
        int subnormalBits = bias + fractionBits - 1;
        BigInteger n = BigInteger.One << ((subnormalBits / 2) + 1);
        BigInteger unit = BigInteger.One << ((2 * ((subnormalBits / 2) + 1)) - subnormalBits);
        var segment = new Segment2D<BigInteger>(default, new(n, 1));
        T epsilon = T.BitIncrement(T.Zero);
        Assert.Equal(epsilon, segment.ClosestPoint<T>(new(0, unit)).Y);
        Assert.Equal(T.Zero, segment.ClosestPoint<T>(new(0, unit / 2)).Y);
        var negative = new Segment2D<BigInteger>(default, new(n, -1));
        Assert.Equal(-epsilon, negative.ClosestPoint<T>(new(0, -unit)).Y);
        Assert.True(T.IsNegative(negative.ClosestPoint<T>(new(0, -unit / 2)).Y));

        // An axis projection exposes exact binary halfway values, including the
        // transition from the largest subnormal to the smallest normal.
        double targetEpsilon = double.CreateChecked(epsilon);
        if (typeof(T) != typeof(double))
        {
            var binary = new Segment2D<double>(new(-1, 0), new(1, 0));
            foreach (int sign in new[] { 1, -1 })
            {
                T zero = binary.ClosestPoint<T>(new(sign * targetEpsilon / 2, 0)).X;
                Assert.Equal(T.Zero, zero);
                Assert.Equal(sign < 0, T.IsNegative(zero));
                Assert.Equal(epsilon + epsilon, binary.ClosestPoint<T>(new(sign * 1.5 * targetEpsilon, 0)).X * T.CreateChecked(sign));
                double minimumNormal = double.ScaleB(targetEpsilon, fractionBits);
                Assert.Equal(T.CreateChecked(sign * minimumNormal), binary.ClosestPoint<T>(new(sign * (minimumNormal - (targetEpsilon / 2)), 0)).X);
            }
        }

        // Exact integer midpoints at the finite/infinite boundary round to even.
        BigInteger max = ((BigInteger.One << (fractionBits + 1)) - 1) << (bias - fractionBits);
        BigInteger halfUlp = BigInteger.One << (bias - fractionBits - 1);
        foreach (int sign in new[] { 1, -1 })
        {
            var boundary = new Segment2D<BigInteger>(new(sign * (max - (2 * halfUlp)), 0), new(sign * (max + (2 * halfUlp)), 0));
            Assert.Equal(T.CreateChecked(sign * max), boundary.ClosestPoint<T>(new(sign * (max + halfUlp - 1), 0)).X);
            Assert.Throws<OverflowException>(() => boundary.ClosestPoint<T>(new(sign * (max + halfUlp), 0)));
            Assert.Throws<OverflowException>(() => boundary.ClosestPoint<T>(new(sign * (max + halfUlp + 1), 0)));
        }
    }

    private static void CheckNonfinite<T>()
        where T : IFloatingPointIeee754<T>
    {
        foreach (T invalid in new[] { T.NaN, T.PositiveInfinity, T.NegativeInfinity })
        {
            Assert.False(Point2D<T>.TryCreate(invalid, T.Zero, out Point2D<T> plane));
            Assert.Equal(default, plane);
            Assert.False(Point2D<T>.TryCreate(T.Zero, invalid, out plane));
            Assert.Equal(default, plane);
            Assert.False(Point3D<T>.TryCreate(invalid, T.Zero, T.Zero, out Point3D<T> space));
            Assert.Equal(default, space);
            Assert.False(Point3D<T>.TryCreate(T.Zero, invalid, T.Zero, out space));
            Assert.Equal(default, space);
            Assert.False(Point3D<T>.TryCreate(T.Zero, T.Zero, invalid, out space));
            Assert.Equal(default, space);
            Assert.Throws<ArgumentOutOfRangeException>(() => Point2D<T>.FromCoordinates(new[] { T.Zero, invalid }));
            Assert.Throws<ArgumentOutOfRangeException>(() => Point3D<T>.FromCoordinates(new[] { T.Zero, T.Zero, invalid }));
        }
    }

    private static void CheckCoordinates<T>()
        where T : INumber<T>
    {
        T[] coordinates = [T.One, T.CreateChecked(2), T.CreateChecked(3)];
        Assert.Equal(new Point2D<T>(T.Zero, T.Zero), Point2D<T>.Origin);
        Assert.Equal(new Point3D<T>(T.Zero, T.Zero, T.Zero), Point3D<T>.Origin);
        Assert.True(Point2D<T>.TryCreate(coordinates[0], coordinates[1], out Point2D<T> plane));
        Assert.Equal(plane, Point2D<T>.FromCoordinates(coordinates.AsSpan(0, 2)));
        Assert.True(Point3D<T>.TryCreate(coordinates[0], coordinates[1], coordinates[2], out Point3D<T> space));
        Assert.Equal(space, Point3D<T>.FromCoordinates(coordinates));
        (T x, T y) = plane;
        Assert.Equal(coordinates[0], x);
        Assert.Equal(coordinates[1], y);
        (T spaceX, T spaceY, T z) = space;
        Assert.Equal(x, spaceX);
        Assert.Equal(y, spaceY);
        Assert.Equal(coordinates[2], z);
        T[] destination = [T.Zero, T.Zero, T.Zero, T.CreateChecked(9)];
        plane.CopyTo(destination.AsSpan(0, 2));
        Assert.Equal(x, destination[0]);
        Assert.Equal(y, destination[1]);
        space.CopyTo(destination);
        Assert.Equal(coordinates[2], destination[2]);
        Assert.Equal(T.CreateChecked(9), destination[3]);
        for (int length = 0; length < 5; length++)
        {
            var input = new T[length];
            if (length != 2)
            {
                Assert.Equal("coordinates", Assert.Throws<ArgumentException>(() => Point2D<T>.FromCoordinates(input)).ParamName);
            }

            if (length != 3)
            {
                Assert.Equal("coordinates", Assert.Throws<ArgumentException>(() => Point3D<T>.FromCoordinates(input)).ParamName);
            }

            T[] rejected = [T.CreateChecked(9), T.CreateChecked(9)];
            if (length < 2)
            {
                Assert.Equal("destination", Assert.Throws<ArgumentException>(() => plane.CopyTo(rejected.AsSpan(0, length))).ParamName);
                Assert.Equal(T.CreateChecked(9), rejected[0]);
                Assert.Equal(T.CreateChecked(9), rejected[1]);
            }

            if (length < 3)
            {
                Assert.Equal("destination", Assert.Throws<ArgumentException>(() => space.CopyTo(rejected.AsSpan(0, length))).ParamName);
                Assert.Equal(T.CreateChecked(9), rejected[0]);
                Assert.Equal(T.CreateChecked(9), rejected[1]);
            }
        }
    }

    private static void Check<T>()
        where T : INumber<T>
    {
        CheckCoordinates<T>();
        var a = new Point2D<T>(T.CreateChecked(3), T.CreateChecked(4));
        Assert.Equal(T.CreateChecked(5), a.DistanceTo(default));
        Assert.Equal(T.CreateChecked(25), a.DistanceSquared(default));
        var b = new Point3D<T>(T.CreateChecked(2), T.CreateChecked(3), T.CreateChecked(6));
        Assert.Equal(T.CreateChecked(7), b.DistanceTo(default));
        var segment = new Segment2D<T>(default, new(T.CreateChecked(10), T.Zero));
        Assert.Equal(new Point2D<T>(T.CreateChecked(3), T.Zero), segment.ClosestPoint(a));
        Assert.Equal(T.CreateChecked(4), segment.DistanceTo(a));
    }
}
