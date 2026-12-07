using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks independent shape retention across placement and content changes.</summary>
public sealed class StrokeShapeCacheTests
{
    /// <summary>Borrowed data excludes placement while respecting width, scale and representation.</summary>
    [Fact]
    public void PreviousShapesRespectExactDependencies()
    {
        var cache = new StrokeShapeCache2D();
        Path2D path = Line(10);
        var style = new StrokeStyle2D { Width = 4, Cap = LineCap2D.Round };
        Vector4[] data = StrokeGeometry2D.Build(path, style, Matrix3x2.Identity, true);
        StrokeRegionIndex2D.Region[] regions = StrokeRegionIndex2D.Build(data, Matrix3x2.Identity, true);
        cache.Remember(path, style, Matrix3x2.Identity, true, true, data, regions);
        Assert.Same(data, cache.Get(path, style, Matrix3x2.CreateTranslation(3, 7), true, true, null).Data);
        Assert.NotSame(data, cache.Get(path, style with { Width = 5 }, Matrix3x2.Identity, true, true, null).Data);
        Assert.NotSame(data, cache.Get(path, style, Matrix3x2.CreateScale(2), true, true, null).Data);
        Assert.NotSame(data, cache.Get(path, style, Matrix3x2.Identity, false, true, null).Data);
        cache.Clear();
        Assert.Equal(0, cache.Bytes);
        Assert.False(cache.Contains(path, style, Matrix3x2.Identity, true, true));
    }

    /// <summary>The temporary index cannot borrow beyond its configured charge.</summary>
    [Fact]
    public void BorrowedGeometryRespectsBudget()
    {
        var cache = new StrokeShapeCache2D(1000);
        var style = new StrokeStyle2D { Width = 2 };
        Path2D old = Line(10), recent = Line(20);
        Vector4[] data = StrokeGeometry2D.Build(old, style, Matrix3x2.Identity, true);
        cache.Remember(old, style, Matrix3x2.Identity, true, false, data, []);
        cache.Remember(recent, style, Matrix3x2.Identity, true, false, data, []);
        Assert.True(cache.Contains(old, style, Matrix3x2.Identity, true, false));
        Assert.False(cache.Contains(recent, style, Matrix3x2.Identity, true, false));
        Assert.InRange(cache.Bytes, 1, 1000);
    }

    /// <summary>A view can donate existing geometry without recomputing it after an incompatible scale was retired.</summary>
    [Fact]
    public void PreviousViewGeometryIsAdoptedWithoutConstruction()
    {
        var cache = new StrokeShapeCache2D();
        Path2D path = Line(10);
        var style = new StrokeStyle2D { Width = 3.125f };
        Vector4[] data = StrokeGeometry2D.Build(path, style, Matrix3x2.Identity, true);
        StrokeRegionIndex2D.Region[] regions = StrokeRegionIndex2D.Build(data, Matrix3x2.Identity, true);
        cache.Remember(path, style, Matrix3x2.Identity, true, true, data, regions);
        StrokeShapeCache2D.Shape result = cache.Get(path, style, Matrix3x2.CreateTranslation(2, 3), true, true, null);
        Assert.Same(data, result.Data);
        Assert.Same(regions, result.Regions);
        Assert.Equal(0, cache.Builds);
        Assert.Equal(0, cache.RegionBuilds);
        Assert.Equal(1, cache.Hits);
    }

    private static Path2D Line(float x)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(x, 10));
        builder.LineTo(new(x + 20, 20));
        return builder.Build();
    }
}
