using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks geometric coverage and numerical contracts independently of the GPU shaders.</summary>
public sealed partial class RenderingGeometryTests
{
    /// <summary>Collinear control points may overshoot both endpoints and must not collapse into one chord.</summary>
    [Fact]
    public void CollinearBezierOvershootRetainsItsExtrema()
    {
        var quadratic = new PathBuilder2D();
        quadratic.MoveTo(Vector2.Zero);
        quadratic.QuadraticTo(new Vector2(100, 0), Vector2.UnitX);
        PathFlattening2D.Contour quadraticContour = Assert.Single(PathFlattening2D.Flatten(quadratic.Build(), Matrix3x2.Identity));
        Assert.InRange(quadraticContour.Points.Max(point => point.X), (10000f / 199) - 0.125f, (10000f / 199) + 0.125f);

        var cubic = new PathBuilder2D();
        cubic.MoveTo(Vector2.Zero);
        cubic.CubicTo(new Vector2(100, 0), new Vector2(-100, 0), Vector2.UnitX);
        PathFlattening2D.Contour cubicContour = Assert.Single(PathFlattening2D.Flatten(cubic.Build(), Matrix3x2.Identity));
        Assert.True(cubicContour.Points.Max(point => point.X) > 28);
        Assert.True(cubicContour.Points.Min(point => point.X) < -28);
        Assert.Equal(Vector2.UnitX, cubicContour.Points[^1]);
    }

    /// <summary>A segment after Close begins at the closed contour's start and remains an open subpath.</summary>
    [Fact]
    public void CloseThenCurveStartsAtTheClosedContourOrigin()
    {
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new Vector2(20, 0));
        path.LineTo(new Vector2(20, 20));
        path.Close();
        path.QuadraticTo(new Vector2(0, 20), new Vector2(20, 20));
        List<PathFlattening2D.Contour> contours = PathFlattening2D.Flatten(path.Build(), Matrix3x2.Identity);
        Assert.Equal(2, contours.Count);
        Assert.True(contours[0].Closed);
        Assert.False(contours[1].Closed);
        Assert.Equal(Vector2.Zero, contours[1].Points[0]);
        Assert.Equal(new Vector2(20, 20), contours[1].Points[^1]);
        Assert.Contains(contours[1].Points, point => point.X > 0 && point.X < 10 && point.Y > point.X);
    }

    /// <summary>Subdividing a curve uses output-pixel precision after rotation, shear, and nonuniform scale.</summary>
    [Fact]
    public void TransformedCubicStaysWithinItsPixelErrorBudget()
    {
        Vector2 start = new(0, 0);
        Vector2 control1 = new(0, 20);
        Vector2 control2 = new(30, -10);
        Vector2 end = new(40, 0);
        var transform = new Matrix3x2(40, 12, 17, 3, 5, -7);
        var path = new PathBuilder2D();
        path.MoveTo(start);
        path.CubicTo(control1, control2, end);
        PathFlattening2D.Contour contour = Assert.Single(PathFlattening2D.Flatten(path.Build(), transform));
        Vector2[] polyline = contour.Points.Select(point => Vector2.Transform(point, transform)).ToArray();
        for (int i = 0; i <= 1000; i++)
        {
            float t = i / 1000f;
            float u = 1 - t;
            Vector2 analytic = (start * u * u * u) + (control1 * 3 * u * u * t) + (control2 * 3 * u * t * t) + (end * t * t * t);
            Assert.InRange(DistanceToPolyline(Vector2.Transform(analytic, transform), polyline), 0, 0.126f);
        }
    }

    /// <summary>Cap geometry distinguishes flat, square, and round endpoint coverage.</summary>
    [Fact]
    public void StrokeCapsCoverTheirSpecifiedEndpointRegions()
    {
        List<PathFlattening2D.Contour> contours = Line(new Vector2(20, 20), new Vector2(40, 20));
        List<Vector4> butt = PathFlattening2D.Stroke(contours, new StrokeStyle2D { Width = 10, Cap = LineCap2D.Butt }, Matrix3x2.Identity);
        List<Vector4> square = PathFlattening2D.Stroke(contours, new StrokeStyle2D { Width = 10, Cap = LineCap2D.Square }, Matrix3x2.Identity);
        List<Vector4> round = PathFlattening2D.Stroke(contours, new StrokeStyle2D { Width = 10, Cap = LineCap2D.Round }, Matrix3x2.Identity);
        Assert.False(Contains(butt, new Vector2(18, 20)));
        Assert.True(Contains(square, new Vector2(18, 20)));
        Assert.True(Contains(round, new Vector2(18, 20)));
        Assert.True(Contains(square, new Vector2(16, 24)));
        Assert.False(Contains(round, new Vector2(16, 24)));
        Assert.True(Contains(butt, new Vector2(30, 24)));
        Assert.False(Contains(square, new Vector2(14, 20)));
    }

    /// <summary>A zero-length line preserves the selected cap's finite shape without inventing a tangent.</summary>
    [Fact]
    public void ZeroLengthLineUsesSquareOrRoundCapCoverage()
    {
        List<PathFlattening2D.Contour> contours = Line(Vector2.Zero, Vector2.Zero);
        List<Vector4> square = PathFlattening2D.Stroke(contours, new StrokeStyle2D { Width = 20, Cap = LineCap2D.Square }, Matrix3x2.Identity);
        List<Vector4> round = PathFlattening2D.Stroke(contours, new StrokeStyle2D { Width = 20, Cap = LineCap2D.Round }, Matrix3x2.Identity);
        List<Vector4> butt = PathFlattening2D.Stroke(contours, new StrokeStyle2D { Width = 20, Cap = LineCap2D.Butt }, Matrix3x2.Identity);
        Assert.Empty(butt);
        Assert.True(Contains(square, new Vector2(9, 9)));
        Assert.False(Contains(round, new Vector2(9, 9)));
        Assert.True(Contains(round, new Vector2(0, 9)));
        Assert.False(Contains(square, new Vector2(11, 0)));
        Assert.Equal(-10, square.Min(vertex => vertex.X));
        Assert.Equal(10, square.Max(vertex => vertex.X));
        Assert.Equal(-10, square.Min(vertex => vertex.Y));
        Assert.Equal(10, square.Max(vertex => vertex.Y));
    }

    /// <summary>Miter joins retain sharp outer corners until the miter limit selects a bevel.</summary>
    [Fact]
    public void StrokeJoinGeometryAndMiterLimitHaveDistinctCoverage()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new Vector2(20, 20));
        path.LineTo(new Vector2(30, 20));
        path.LineTo(new Vector2(30, 30));
        List<PathFlattening2D.Contour> contours = PathFlattening2D.Flatten(path.Build(), Matrix3x2.Identity);
        var style = new StrokeStyle2D { Width = 10, Join = LineJoin2D.Miter, MiterLimit = 2 };
        List<Vector4> miter = PathFlattening2D.Stroke(contours, style, Matrix3x2.Identity);
        List<Vector4> limited = PathFlattening2D.Stroke(contours, style with { MiterLimit = 1 }, Matrix3x2.Identity);
        List<Vector4> bevel = PathFlattening2D.Stroke(contours, style with { Join = LineJoin2D.Bevel }, Matrix3x2.Identity);
        List<Vector4> round = PathFlattening2D.Stroke(contours, style with { Join = LineJoin2D.Round }, Matrix3x2.Identity);
        Vector2 sharpCorner = new(34.5f, 15.5f);
        Assert.True(Contains(miter, sharpCorner));
        Assert.False(Contains(limited, sharpCorner));
        Assert.False(Contains(bevel, sharpCorner));
        Assert.False(Contains(round, sharpCorner));
        Vector2 roundedCorner = new(33.1f, 16.9f);
        Assert.True(Contains(round, roundedCorner));
        Assert.False(Contains(bevel, roundedCorner));
    }

    /// <summary>Round joins convert at their own ratio threshold without being capped by the ordinary miter limit.</summary>
    /// <param name="limit">Round-to-miter threshold.</param>
    /// <param name="sharp">Whether the right-angle outer corner becomes a miter.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1.05f, false)]
    [InlineData(1.5f, true)]
    [InlineData(2, true)]
    public void RoundJoinLimitControlsOuterCorner(float limit, bool sharp)
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(20, 20));
        path.LineTo(new(30, 20));
        path.LineTo(new(30, 30));
        List<PathFlattening2D.Contour> contours = PathFlattening2D.Flatten(path.Build(), Matrix3x2.Identity);
        var style = new StrokeStyle2D { Width = 10, Join = LineJoin2D.Round, MiterLimit = 1, RoundLimit = limit };
        List<Vector4> triangles = PathFlattening2D.Stroke(contours, style, Matrix3x2.Identity);
        Assert.Equal(sharp, Contains(triangles, new(34.5f, 15.5f)));
        Assert.Equal(0, new StrokeStyle2D().RoundLimit);
        Assert.True(Contains(triangles, new(30, 20)));
    }

    /// <summary>Invalid limits are refused by the canvas before recording a native stroke.</summary>
    [Fact]
    public void InvalidRoundLimitsRejectBeforeRecording()
    {
        foreach (float limit in new[] { -1f, float.NaN, float.PositiveInfinity })
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            Assert.Throws<ArgumentOutOfRangeException>(() => canvas.DrawLine(Vector2.Zero, Vector2.One, new SRgba<float>(1, 1, 1, 1), new StrokeStyle2D { RoundLimit = limit }));
            Assert.Equal(0, canvas.End().Count);
        }
    }

    /// <summary>Round tessellation accounts for the maximum stretch of a sheared transform.</summary>
    [Fact]
    public void ShearedRoundCapStaysWithinItsPixelErrorBudget()
    {
        var transform = new Matrix3x2(1, 0, 1, 1, 0, 0);
        List<Vector4> triangles = PathFlattening2D.Stroke(Line(Vector2.Zero, Vector2.Zero), new StrokeStyle2D { Width = 12.2f, Cap = LineCap2D.Round }, transform);
        Vector2[] boundary = triangles.Where((_, index) => index % 3 == 1).Select(vertex => Vector2.Transform(new Vector2(vertex.X, vertex.Y), transform)).ToArray();
        boundary = [.. boundary, boundary[0]];
        for (int i = 0; i < 1024; i++)
        {
            float angle = MathF.Tau * i / 1024;
            var analytic = Vector2.Transform(new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 6.1f, transform);
            Assert.InRange(DistanceToPolyline(analytic, boundary), 0, 0.126f);
        }
    }

    /// <summary>Unrepresentably large arc subdivision requirements fail explicitly instead of wrapping to a tiny polygon.</summary>
    [Fact]
    public void EnormousRoundStrokeRejectsItsSubdivisionBudget() => Assert.Throws<NotSupportedException>(() => PathFlattening2D.Stroke(Line(Vector2.Zero, Vector2.One), new StrokeStyle2D { Width = 1e30f, Cap = LineCap2D.Round }, Matrix3x2.Identity));

    /// <summary>Square-cap extrema remain inside the scissor after the Canvas transform, scale, and target origin.</summary>
    /// <param name="transformed">Whether to include a nontrivial Canvas transform.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SquareCapBoundsRemainConservativeAfterTransform(bool transformed)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        if (transformed)
        {
            canvas.ConcatTransform(new Matrix3x2(1, 0.3f, 0.6f, 1, 20, 10));
        }

        var style = new StrokeStyle2D { Width = 20, Cap = LineCap2D.Square, MiterLimit = 1 };
        canvas.DrawLine(new Vector2(30, 30), new Vector2(70, 70), new SRgba<float>(1, 1, 1, 1), style);
        var path = new PathBuilder2D();
        path.MoveTo(new Vector2(30, 30));
        path.LineTo(new Vector2(70, 70));
        canvas.StrokePath(path.Build(), new SRgba<float>(1, 1, 1, 1), style);
        DrawList2D draws = canvas.End();
        DrawingTargetInfo2D target = Target() with { PixelScale = 2, PixelOrigin = new Vector2(5, 10) };
        float extent = 10 * MathF.Sqrt(2);
        Vector2[] corners = [new(30 - extent, 30), new(30, 30 - extent), new(70 + extent, 70), new(70, 70 + extent)];
        foreach (DrawingCommand2D command in draws.Commands)
        {
            ScissorRect bounds = DrawingBounds2D.GetScissor(command, null, target, null, false, false);
            foreach (Vector2 corner in corners)
            {
                Vector2 pixel = (Vector2.Transform(corner, command.State.Transform) * target.PixelScale) - target.PixelOrigin;
                Assert.InRange(pixel.X, bounds.X, bounds.X + bounds.Width);
                Assert.InRange(pixel.Y, bounds.Y, bounds.Y + bounds.Height);
            }
        }
    }

    /// <summary>Distinct paint nodes still fail before exceeding the finite shader budget.</summary>
    [Fact]
    public void DistinctPaintNodesFailBeforeExceedingShaderCapacity()
    {
        var paint = PaintGraph2D.Layers(Enumerable.Range(0, 256)
            .Select(i => PaintGraph2D.Solid(new SRgba<float>(i / 255f, 0, 0, 1)))
            .ToArray());

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawPaintGraph(paint);
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        using var table = new RejectingArgumentTable();
        var compiler = new DrawingProgram2D(new ArgumentTablePlan(new ProfilingDevice { TableFactory = _ => table }).CreateShaderResources(), Target());
        Assert.Throws<NotSupportedException>(() => compiler.Compile(command));
        Assert.InRange(compiler.Instructions.Count, 1, DrawingProgram2D.MaximumInstructions);
    }
}
