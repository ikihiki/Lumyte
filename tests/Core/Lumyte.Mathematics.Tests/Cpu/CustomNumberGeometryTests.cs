using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Mathematics.Colors;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Exercises genuine managed custom numeric storage and native generic arithmetic.</summary>
public sealed partial class CustomNumberGeometryTests
{
    /// <summary>The numeric fixture is not unmanaged, and its default is a valid zero.</summary>
    [Fact]
    public void CustomNumberHasManagedStorageAndDecimalSemantics()
    {
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<ManagedDecimal>());
        Assert.Equal(ManagedDecimal.Zero, default);
        Assert.Equal(N(1.25m), ManagedDecimal.Parse("1.25", CultureInfo.InvariantCulture));
        Assert.Equal(N(3.75m), checked(N(1.25m) + N(2.5m)));
        Assert.Equal(1.25m, decimal.CreateChecked(N(1.25m)));
        Assert.Equal(N(1.25m), ManagedDecimal.CreateChecked(1.25m));
        Assert.Equal(N(255), ManagedDecimal.CreateSaturating(255));
        Assert.Equal((byte)255, byte.CreateSaturating(N(256)));
        Assert.Equal(byte.CreateTruncating(256m), byte.CreateTruncating(N(256)));
        Assert.Throws<OverflowException>(() => byte.CreateChecked(N(256)));
        Assert.Throws<OverflowException>(() => checked(N(decimal.MaxValue) + N(1)));
    }

    /// <summary>Points and segments retain native squared metrics and support explicit roots.</summary>
    [Fact]
    public void PointsAndSegmentsUseCustomArithmeticAndExplicitMetrics()
    {
        var point = new Point2D<ManagedDecimal>(N(3), N(4));
        Assert.Equal(N(25), point.DistanceSquared(default));
        Assert.Equal(25m, point.DistanceSquared<decimal>(default));
        Assert.Equal(5m, point.DistanceTo<decimal>(default));
        Assert.Equal(5d, point.DistanceTo<double>(default));
        Assert.Throws<NotSupportedException>(() => point.DistanceTo(default));
        Assert.Equal(new Point2D<decimal>(3, 4), point.ConvertChecked<decimal>());
        var point3 = new Point3D<ManagedDecimal>(N(2), N(3), N(6));
        Assert.Equal(N(49), point3.DistanceSquared(default));
        Assert.Equal(7m, point3.DistanceTo<decimal>(default));
        Assert.Equal(7d, point3.DistanceTo<double>(default));
        Assert.Throws<NotSupportedException>(() => point3.DistanceTo(default));
        var segment = new Segment2D<ManagedDecimal>(default, new(N(1), N(1)));
        var query = new Point2D<ManagedDecimal>(N(1), N(0));
        Assert.Equal(new Point2D<ManagedDecimal>(N(0.5m), N(0.5m)), segment.ClosestPoint(query));
        Assert.Equal(N(0.5m), segment.DistanceSquared(query));
        Assert.Equal(0.5m, segment.DistanceSquared<decimal>(query));
        Assert.Equal(Math.Sqrt(0.5), segment.DistanceTo<double>(query), 14);
        Assert.InRange(segment.DistanceTo<decimal>(query), 0.707106781186547524400844362m, 0.707106781186547524400844363m);
        Assert.True(segment.Intersects(new(new(N(0), N(1)), new(N(1), N(0)))));
        Assert.False(segment.Intersects(new(new(N(2), N(0)), new(N(2), N(1)))));
        Assert.Throws<NotSupportedException>(() => segment.DistanceTo(query));
        var segment3 = new Segment3D<ManagedDecimal>(default, new(N(1), N(1), N(0)));
        var query3 = new Point3D<ManagedDecimal>(N(1), N(0), N(2));
        Assert.Equal(new Point3D<ManagedDecimal>(N(0.5m), N(0.5m), N(0)), segment3.ClosestPoint(query3));
        Assert.Equal(N(4.5m), segment3.DistanceSquared(query3));
        Assert.Equal(4.5m, segment3.DistanceSquared<decimal>(query3));
        Assert.Equal(Math.Sqrt(4.5), segment3.DistanceTo<double>(query3), 14);
        Assert.InRange(segment3.DistanceTo<decimal>(query3), 2.121320343559642573202533086m, 2.121320343559642573202533087m);
        Assert.Throws<NotSupportedException>(() => segment3.DistanceTo(query3));
    }

    /// <summary>All shape families accept reference-containing custom scalars and perform predicates.</summary>
    [Fact]
    public void ShapesUseCustomStoragePredicatesAndFactories()
    {
        var rect = new Rect2D<ManagedDecimal>(N(0), N(0), N(4), N(4));
        Assert.True(rect.Contains(new(N(4), N(4))));
        Assert.False(rect.ContainsHalfOpen(new(N(4), N(4))));
        Assert.Equal(rect, Rect2D<ManagedDecimal>.FromCenterSize(new(N(2), N(2)), N(4), N(4)));
        Assert.Equal(rect, rect.Offset(N(1), N(2)).OffsetInverse(N(1), N(2)));
        Assert.Equal(new Rect2D<decimal>(0, 0, 4, 4), rect.ConvertChecked<decimal>());
        var bounds = new Bounds2D<ManagedDecimal>(N(0), N(0), N(4), N(4));
        Assert.True(bounds.Contains(N(2), N(3)));
        Assert.False(bounds.Contains(N(5), N(3)));
        Assert.True(Bounds2D<ManagedDecimal>.Empty.IsEmpty);
        Assert.False(Bounds2D<ManagedDecimal>.TryGetUnbounded(out _));
        var box = AxisAlignedBox3D<ManagedDecimal>.FromCenterSize(new(N(2), N(2), N(2)), N(4), N(4), N(4));
        Assert.True(box.Contains(new(N(4), N(4), N(4))));
        Assert.False(box.Contains(new(N(5), N(4), N(4))));
        Assert.Equal(box, box.Union(default));
        Assert.True(new Circle2D<ManagedDecimal>(default, N(5)).Contains(new(N(3), N(4))));
        Assert.False(new Circle2D<ManagedDecimal>(default, N(4)).Contains(new(N(3), N(4))));
        Assert.True(new Sphere3D<ManagedDecimal>(default, N(7)).Contains(new(N(2), N(3), N(6))));
        Assert.False(new Sphere3D<ManagedDecimal>(default, N(6)).Contains(new(N(2), N(3), N(6))));
        Assert.True(new Ellipse2D<ManagedDecimal>(default, N(5), N(4)).Contains(new(N(0), N(4))));
        Assert.False(new Ellipse2D<ManagedDecimal>(default, N(5), N(4)).Contains(new(N(5), N(4))));
        var rounded = new RoundedRect2D<ManagedDecimal>(rect, N(2));
        Assert.True(rounded.Contains(new(N(0), N(2))));
        Assert.False(rounded.Contains(default));
        Assert.True(default(Circle2D<ManagedDecimal>).Contains(default));
        Assert.True(default(Sphere3D<ManagedDecimal>).Contains(default));
        Assert.True(default(Ellipse2D<ManagedDecimal>).Contains(default));
        Assert.True(default(RoundedRect2D<ManagedDecimal>).Contains(default));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Circle2D<ManagedDecimal>(default, N(-1)));
    }

    /// <summary>Polygon winding, Bezier interpolation, flattening and affine transforms are generic.</summary>
    [Fact]
    public void PolygonsCurvesAndAffineTransformsSupportCustomNumbers()
    {
        Point2D<ManagedDecimal>[] polygon = [default, new(N(4), N(0)), new(N(4), N(4)), new(N(0), N(4))];
        Assert.True(Geometry2D.ContainsPolygonClosed<ManagedDecimal>(polygon, new(N(2), N(2))));
        Assert.True(Geometry2D.ContainsPolygonEvenOddClosed<ManagedDecimal>(polygon, new(N(0), N(2))));
        Assert.False(Geometry2D.ContainsPolygonClosed<ManagedDecimal>(polygon, new(N(5), N(2))));
        Point2D<ManagedDecimal> start = default;
        var control = new Point2D<ManagedDecimal>(N(2), N(4));
        var end = new Point2D<ManagedDecimal>(N(4), N(0));
        Assert.Equal(new Point2D<ManagedDecimal>(N(2), N(2)), Geometry2D.EvaluateQuadraticBezier(start, control, end, N(0.5m)));
        Assert.Equal(new Point2D<ManagedDecimal>(N(2), N(3)), Geometry2D.EvaluateCubicBezier(start, new(N(0), N(4)), new(N(4), N(4)), end, N(0.5m)));
        Assert.Equal(new Point2D<decimal>(2, 2), Geometry2D.EvaluateQuadraticBezier<ManagedDecimal, decimal>(start, control, end, 0.5m));
        var polyline = new List<Point2D<double>>();
        Assert.True(Geometry2D.TryFlattenQuadraticBezier<ManagedDecimal, double>(start, control, end, 0.1, polyline, 12, 1024));
        Assert.Equal(new Point2D<double>(0, 0), polyline[0]);
        Assert.Equal(new Point2D<double>(4, 0), polyline[^1]);
        Assert.True(polyline.Count > 2);
        var cubic = new List<Point2D<decimal>>();
        Assert.True(Geometry2D.TryFlattenCubicBezier<ManagedDecimal, decimal>(start, new(N(0), N(4)), new(N(4), N(4)), end, 0.1m, cubic, 12, 1024));
        Assert.True(cubic.Count > 2);
        var point = new Point2D<ManagedDecimal>(N(2), N(3));
        Assert.Equal(new Point2D<ManagedDecimal>(N(8), N(8)), Geometry2D.TransformAffineChecked(point, N(2), N(0), N(0), N(2), N(4), N(2)));
        var matrix = new Matrix3x2(0.5f, 0, 0, 2, 1, -1);
        Assert.Equal(new Point2D<ManagedDecimal>(N(2), N(5)), Geometry2D.TransformAffineFused(point, matrix));
        Assert.Equal(new Point2D<decimal>(2, 5), Geometry2D.TransformAffineFused<ManagedDecimal, decimal>(point, matrix));
    }

    /// <summary>Cross-type metrics preserve custom fractions rather than truncating coordinates.</summary>
    [Fact]
    public void CustomCrossTypeMetricsRejectFractionalIntegralResults()
    {
        var point = new Point2D<ManagedDecimal>(N(0.9m), N(0));
        var point3 = new Point3D<ManagedDecimal>(N(0.9m), N(0), N(0));
        Assert.Throws<ArithmeticException>(() => point.DistanceSquared<int>(default));
        Assert.Throws<ArithmeticException>(() => point.DistanceTo<int>(default));
        Assert.Throws<ArithmeticException>(() => point3.DistanceSquared<int>(default));
        Assert.Throws<ArithmeticException>(() => point3.DistanceTo<int>(default));
        Assert.Equal(0.81m, point.DistanceSquared<decimal>(default));
        Assert.Equal(0.81m, point3.DistanceSquared<decimal>(default));
        var segment = new Segment2D<ManagedDecimal>(default, new(N(1), N(1)));
        var query = new Point2D<ManagedDecimal>(N(1), N(0));
        var segment3 = new Segment3D<ManagedDecimal>(default, new(N(1), N(1), N(0)));
        var query3 = new Point3D<ManagedDecimal>(N(1), N(0), N(0));
        Assert.Throws<ArithmeticException>(() => segment.ClosestPoint<int>(query));
        Assert.Throws<ArithmeticException>(() => segment.DistanceSquared<int>(query));
        Assert.Throws<ArithmeticException>(() => segment.DistanceTo<int>(query));
        Assert.Throws<ArithmeticException>(() => segment3.ClosestPoint<int>(query3));
        Assert.Throws<ArithmeticException>(() => segment3.DistanceSquared<int>(query3));
        Assert.Throws<ArithmeticException>(() => segment3.DistanceTo<int>(query3));
        Assert.Equal(0.5m, segment.DistanceSquared<decimal>(query));
        Assert.Equal(0.5m, segment3.DistanceSquared<decimal>(query3));
    }

    /// <summary>Cross-type arithmetic subtracts before narrowing and permits unsigned distances.</summary>
    [Fact]
    public void CustomCrossTypeMetricsPreserveOffsetsAndUnsignedDifferences()
    {
        const decimal Offset = 100000000000000000000m;
        var start = new Point2D<ManagedDecimal>(N(Offset), N(Offset));
        var end = new Point2D<ManagedDecimal>(N(Offset + 3), N(Offset + 4));
        var start3 = new Point3D<ManagedDecimal>(N(Offset), N(Offset), N(Offset));
        var end3 = new Point3D<ManagedDecimal>(N(Offset + 2), N(Offset + 3), N(Offset + 6));
        Assert.Equal(25f, start.DistanceSquared<float>(end));
        Assert.Equal(5f, start.DistanceTo<float>(end));
        Assert.Equal(49f, start3.DistanceSquared<float>(end3));
        Assert.Equal(7f, start3.DistanceTo<float>(end3));
        Assert.Equal(25u, start.DistanceSquared<uint>(end));
        Assert.Equal(5u, start.DistanceTo<uint>(end));
        Assert.Equal(49u, start3.DistanceSquared<uint>(end3));
        Assert.Equal(7u, start3.DistanceTo<uint>(end3));
        var segment = new Segment2D<ManagedDecimal>(start, new(N(Offset + 4), N(Offset)));
        var query = new Point2D<ManagedDecimal>(N(Offset + 2), N(Offset + 3));
        var segment3 = new Segment3D<ManagedDecimal>(start3, new(N(Offset + 4), N(Offset), N(Offset)));
        var query3 = new Point3D<ManagedDecimal>(N(Offset + 2), N(Offset + 3), N(Offset + 4));
        Assert.Equal(9f, segment.DistanceSquared<float>(query));
        Assert.Equal(3f, segment.DistanceTo<float>(query));
        Assert.Equal(25f, segment3.DistanceSquared<float>(query3));
        Assert.Equal(5f, segment3.DistanceTo<float>(query3));
        Assert.Equal(9u, segment.DistanceSquared<uint>(query));
        Assert.Equal(3u, segment.DistanceTo<uint>(query));
        Assert.Equal(25u, segment3.DistanceSquared<uint>(query3));
        Assert.Equal(5u, segment3.DistanceTo<uint>(query3));
    }

    /// <summary>Color storage and exact normalization support reference-containing custom numbers.</summary>
    [Fact]
    public void ColorsSupportManagedCustomNumbers()
    {
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<SRgba<ManagedDecimal>>());
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<SGray<ManagedDecimal>>());
        var gray = new SGray<ManagedDecimal>(N(128));
        Assert.Equal(new SRgba<decimal>(128m / 255, 128m / 255, 128m / 255, 1), gray.NormalizeUnorm<decimal>(N(255)));
        Assert.Equal(N(255), gray.ToRgba(N(255)).A);
        var rgba = new SRgba<ManagedDecimal>(N(0), N(1), N(0), N(1));
        var bgra = SBgra<ManagedDecimal>.FromRgba(rgba);
        byte[] encoded = new byte[4];
        Lumyte.Mathematics.Colors.Color.WritePixels<SBgra<ManagedDecimal>>(new[] { bgra }, encoded, ColorComponentEncoding.Unorm8, ColorByteOrder.BigEndian);
        var decoded = new SBgra<ManagedDecimal>[1];
        Lumyte.Mathematics.Colors.Color.DecodePixels<SBgra<ManagedDecimal>>(encoded, decoded, ColorComponentEncoding.Unorm8, ColorByteOrder.BigEndian);
        Assert.Equal(bgra, decoded[0]);
        var codes = SRgba<ManagedDecimal>.FromRgba8Codes(1, 2, 3, 4);
        Assert.Equal(new SRgba<decimal>(0.25m, 0.5m, 0.75m, 1), codes.NormalizeUnorm<decimal>(N(4)));
        Assert.Equal(new SRgba<int>(1, 2, 3, 4), codes.NormalizeUnorm<ManagedDecimal>(N(4)).QuantizeUnorm(4));
        Assert.Equal(0x04010203u, codes.ToArgb32Codes());
        Assert.Equal(N(99), codes.WithAlpha(N(99)).A);
        Assert.Equal(new SRgba<decimal>(1, 2, 3, 4), codes.ConvertChecked<decimal>());
    }

    /// <summary>Color storage and exact normalization support reference-containing custom numbers.</summary>
    [Fact]
    public void LinearColorsSupportManagedCustomNumbers()
    {
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<LRgba<ManagedDecimal>>());
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<LGray<ManagedDecimal>>());
        var gray = new LGray<ManagedDecimal>(N(128));
        Assert.Equal(new LRgba<decimal>(128m / 255, 128m / 255, 128m / 255, 1), gray.NormalizeUnorm<decimal>(N(255)));
        Assert.Equal(N(255), gray.ToRgba(N(255)).A);
        var rgba = new LRgba<ManagedDecimal>(N(0), N(1), N(0), N(1));
        var bgra = LBgra<ManagedDecimal>.FromRgba(rgba);
        byte[] encoded = new byte[4];
        Lumyte.Mathematics.Colors.Color.WritePixels<LBgra<ManagedDecimal>>(new[] { bgra }, encoded, ColorComponentEncoding.Unorm8, ColorByteOrder.BigEndian);
        var decoded = new LBgra<ManagedDecimal>[1];
        Lumyte.Mathematics.Colors.Color.DecodePixels<LBgra<ManagedDecimal>>(encoded, decoded, ColorComponentEncoding.Unorm8, ColorByteOrder.BigEndian);
        Assert.Equal(bgra, decoded[0]);
        var codes = LRgba<ManagedDecimal>.FromRgba8Codes(1, 2, 3, 4);
        Assert.Equal(new LRgba<decimal>(0.25m, 0.5m, 0.75m, 1), codes.NormalizeUnorm<decimal>(N(4)));
        Assert.Equal(new LRgba<int>(1, 2, 3, 4), codes.NormalizeUnorm<ManagedDecimal>(N(4)).QuantizeUnorm(4));
        Assert.Equal(0x04010203u, codes.ToArgb32Codes());
        Assert.Equal(N(99), codes.WithAlpha(N(99)).A);
        Assert.Equal(new LRgba<decimal>(1, 2, 3, 4), codes.ConvertChecked<decimal>());
    }
}
