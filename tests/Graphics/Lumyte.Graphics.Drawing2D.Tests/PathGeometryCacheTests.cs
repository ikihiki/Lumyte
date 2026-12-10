using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks the dependencies and bounded lifetime of reusable local geometry.</summary>
public sealed class PathGeometryCacheTests
{
    /// <summary>Camera translation reuses geometry; width and approximation scale invalidate it.</summary>
    [Fact]
    public void TranslationReusesButStyleAndScaleInvalidate()
    {
        Path2D path = Path(PathOptimizationHints2D.ReuseGeometry);
        var cache = new PathGeometryCache2D();
        var style = new StrokeStyle2D { Width = 4, Cap = LineCap2D.Round, Join = LineJoin2D.Round };
        Vector4[] original = cache.Stroke(path, style, Matrix3x2.Identity, false);
        Assert.Same(original, cache.Stroke(path, style with { }, Matrix3x2.CreateTranslation(111, -55), false));
        Assert.NotSame(original, cache.Stroke(path, style with { Width = 6 }, Matrix3x2.Identity, false));
        Assert.NotSame(original, cache.Stroke(path, style, Matrix3x2.CreateScale(2), false));
        Assert.NotSame(original, cache.Stroke(path, style, Matrix3x2.Identity, true));
        cache.Clear();
        Assert.Equal(0, cache.Bytes);
        Assert.NotSame(original, cache.Stroke(path, style, Matrix3x2.Identity, false));
    }

    /// <summary>Repeated paths cannot retain geometry above the configured byte limit.</summary>
    [Fact]
    public void EvictionAndUnhintedPathsRespectBudget()
    {
        Path2D path = Path(PathOptimizationHints2D.ReuseGeometry);
        var cache = new PathGeometryCache2D(800);
        var style = new StrokeStyle2D { Width = 4 };
        Vector4[] first = cache.Stroke(path, style, Matrix3x2.Identity, true);
        cache.Stroke(path, style with { Width = 6 }, Matrix3x2.Identity, true);
        cache.Stroke(path, style with { Width = 8 }, Matrix3x2.Identity, true);
        Assert.InRange(cache.Bytes, 1, 800);
        Assert.NotSame(first, cache.Stroke(path, style, Matrix3x2.Identity, true));
        Path2D unhinted = Path(PathOptimizationHints2D.None);
        Assert.NotSame(cache.Stroke(unhinted, style, Matrix3x2.Identity, true), cache.Stroke(unhinted, style, Matrix3x2.Identity, true));
    }

    /// <summary>The dynamic representation is one capsule per segment instead of triangulated circles.</summary>
    [Fact]
    public void CapsuleRepresentationIsCompactAndHintsAreValidated()
    {
        Path2D path = Path(PathOptimizationHints2D.PreferLowPreparationCost);
        var style = new StrokeStyle2D { Width = 12, Cap = LineCap2D.Round, Join = LineJoin2D.Round };
        Vector4[] capsules = StrokeGeometry2D.Build(path, style, Matrix3x2.Identity, true);
        Vector4[] triangles = StrokeGeometry2D.Build(path, style, Matrix3x2.Identity, false);
        Assert.Equal(9, capsules.Length);
        Assert.True(triangles.Length > capsules.Length * 4);
        Assert.Equal(new Vector4(10, 20, 70, 20), capsules[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => Path((PathOptimizationHints2D)128));
    }

    /// <summary>Explicit local preparation enables reuse without path hints, while a finer analysis gets a distinct derived shape.</summary>
    [Fact]
    public void ExplicitPreparationSharesDerivedStrokesAndTracksAnalysisPrecision()
    {
        Path2D path = Path(PathOptimizationHints2D.None);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.StrokePath(path, new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 1), new() { Width = 4 });
        DrawList2D content = canvas.End();
        PrecomputedDrawingContent2D first = DrawingContentCompiler2D.Precompute(content, new() { ExpectedMaximumPhysicalScale = 2 });
        PrecomputedDrawingContent2D finer = DrawingContentCompiler2D.Precompute(content, new() { ExpectedMaximumPhysicalScale = 4 });
        var cache = new PathGeometryCache2D();
        var style = new StrokeStyle2D { Width = 4 };
        Vector4[] original = cache.Stroke(path, style, Matrix3x2.Identity, true, first);
        Assert.Same(original, cache.Stroke(path, style, Matrix3x2.CreateTranslation(9.125f, -2.375f), true, first));
        Assert.NotSame(original, cache.Stroke(path, style, Matrix3x2.Identity, true, finer));
        Assert.True(cache.Bytes > 0);
    }

    private static Path2D Path(PathOptimizationHints2D hints)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(10, 20));
        builder.LineTo(new(70, 20));
        return builder.Build(hints);
    }
}
