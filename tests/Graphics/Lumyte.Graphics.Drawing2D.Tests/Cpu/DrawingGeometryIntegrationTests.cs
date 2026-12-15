using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks consolidation against the pre-consolidation single-precision renderer.</summary>
public sealed partial class DrawingGeometryIntegrationTests
{
    /// <summary>Random curves and transforms produce bit-identical ordered points and stroke triangles.</summary>
    [Fact]
    public void FlatteningAndStrokeMatchHistoricalOracle()
    {
        var random = new Random(17417);
        for (int i = 0; i < 150; i++)
        {
            var builder = new PathBuilder2D();
            builder.MoveTo(Point());
            builder.QuadraticTo(Point(), Point());
            builder.CubicTo(Point(), Point(), Point());
            builder.Close();
            builder.LineTo(Point());
            Path2D path = builder.Build();
            Matrix3x2 transform = new(Next(), Next(), Next(), Next(), Next(), Next());
            List<PathFlattening2D.Contour> actual = PathFlattening2D.Flatten(path, transform);
            List<LegacyDrawingGeometryOracle.Contour> expected = LegacyDrawingGeometryOracle.Flatten(path, transform);
            Assert.Equal(expected.Count, actual.Count);
            for (int j = 0; j < actual.Count; j++)
            {
                Assert.Equal(expected[j].Closed, actual[j].Closed);
                Assert.Equal(expected[j].Points, actual[j].Points);
            }

            var style = new StrokeStyle2D { Width = 3, Cap = (LineCap2D)(i % 3), Join = (LineJoin2D)(i % 3) };
            Assert.Equal(LegacyDrawingGeometryOracle.Stroke(expected, style, transform), PathFlattening2D.Stroke(actual, style, transform));
        }

        float Next() => (random.NextSingle() - 0.5f) * 20;
        Vector2 Point() => new(Next(), Next());
    }

    /// <summary>Global point limits and precision failures retain their exception messages.</summary>
    [Fact]
    public void ResourceBudgetsRemainUnchanged()
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(Vector2.Zero);
        for (int i = 0; i < 65536; i++)
        {
            builder.LineTo(Vector2.One);
        }

        Path2D path = builder.Build();
        Assert.Equal(Assert.Throws<NotSupportedException>(() => LegacyDrawingGeometryOracle.Flatten(path, Matrix3x2.Identity)).Message, Assert.Throws<NotSupportedException>(() => PathFlattening2D.Flatten(path, Matrix3x2.Identity)).Message);
        var extreme = new Path2D([new(PathVerb2D.Move, Vector2.Zero, default, default), new(PathVerb2D.Quadratic, new(float.MaxValue), Vector2.Zero, default)]);
        Assert.Equal(Assert.Throws<NotSupportedException>(() => LegacyDrawingGeometryOracle.Flatten(extreme, Matrix3x2.CreateScale(float.MaxValue))).Message, Assert.Throws<NotSupportedException>(() => PathFlattening2D.Flatten(extreme, Matrix3x2.CreateScale(float.MaxValue))).Message);
    }

    /// <summary>Streaming helpers preserve callback exception identity and precision limits.</summary>
    [Fact]
    public void StreamingFlatteningPreservesFailureSemantics()
    {
        var failure = new InvalidOperationException();
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => Geometry2D.AppendFlattenedQuadraticBcl(Vector2.Zero, Vector2.One, new(2, 0), 0.125f, _ => throw failure, 24)));
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => Geometry2D.AppendFlattenedCubicBcl(Vector2.Zero, Vector2.One, new(2, -1), new(3, 0), 0.125f, _ => throw failure, 24)));
        Assert.Throws<NotSupportedException>(() => Geometry2D.AppendFlattenedQuadraticBcl(Vector2.Zero, Vector2.One, new(2, 0), 0.125f, static _ => { }, 0));
        Assert.Throws<NotSupportedException>(() => Geometry2D.AppendFlattenedCubicBcl(Vector2.Zero, Vector2.One, new(2, -1), new(3, 0), 0.125f, static _ => { }, 0));
    }

    /// <summary>Path, line and mesh bounds match the historical gather reduction.</summary>
    [Fact]
    public void GatherBoundsMatchHistoricalOracle()
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(20, 20));
        builder.CubicTo(new(80, 10), new(10, 80), new(40, 40));
        DrawingState2D state = new(Matrix3x2.Identity, ClipStack2D.Empty);
        var paint = PaintGraph2D.Solid(new(1, 1, 1, 1));
        DrawingCommand2D[] commands = [new FillPathCommand2D(builder.Build(), paint, FillRule2D.NonZero, state), new DrawLineCommand2D(new(10), new(30), paint, new(), state), new DrawMeshCommand2D(new Mesh2D([new(new(10), 1), new(new(30), 1), new(new(50), 1)], [0, 1, 2]), paint, state)];
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        foreach (DrawingCommand2D command in commands)
        {
            Assert.Equal(LegacyDrawingBoundsOracle.GetScissor(command, null, target, null, false, false), DrawingBounds2D.GetScissor(command, null, target, null, false, false));
        }
    }

    /// <summary>Control hulls, miter/cap outsets and transformed bounds match the former gather reduction.</summary>
    [Fact]
    public void ConservativeBoundsMatchHistoricalOracle()
    {
        var random = new Random(419);
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment }, PixelScale = 1.5f, PixelOrigin = new(3, 5) };
        var paint = PaintGraph2D.Solid(new(1, 1, 1, 1));
        for (int i = 0; i < 200; i++)
        {
            var builder = new PathBuilder2D();
            builder.MoveTo(Point());
            builder.QuadraticTo(Point(), Point());
            builder.CubicTo(Point(), Point(), Point());
            builder.Close();
            DrawingState2D state = new(new(Next(), Next(), Next(), Next(), Next(), Next()), ClipStack2D.Empty);
            var style = new StrokeStyle2D { Width = 5, Cap = (LineCap2D)(i % 3), MiterLimit = 4 };
            DrawingCommand2D[] commands = [new FillPathCommand2D(builder.Build(), paint, FillRule2D.NonZero, state), new StrokePathCommand2D(builder.Build(), paint, style, state), new DrawLineCommand2D(Point(), Point(), paint, style, state), new DrawMeshCommand2D(new Mesh2D([new(Point(), 1), new(Point(), 1), new(Point(), 1)], [0, 1, 2]), paint, state)];
            foreach (DrawingCommand2D command in commands)
            {
                Assert.Equal(LegacyDrawingBoundsOracle.GetScissor(command, null, target, null, false, false), DrawingBounds2D.GetScissor(command, null, target, null, false, false));
            }
        }

        float Next() => (random.NextSingle() - 0.5f) * 20;
        Vector2 Point() => new(Next(), Next());
    }
}
