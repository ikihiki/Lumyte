using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Immutable bounded path-coordinate gradients and compact numeric range lowering.</summary>
public sealed class PolylineGradientTests
{
    /// <summary>Factories normalize duplicates and copy both caller arrays.</summary>
    [Fact]
    public void ImmutableNormalizedInputs()
    {
        Vector2[] points = [new(0, 0), new(0, 0), new(100, 0), new(100, 100)];
        ColorStop2D[] stops = [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))];
        var paint = PaintGraph2D.PolylineGradient(points, stops, true);
        PolylinePaintNode2D node = Assert.IsType<PolylinePaintNode2D>(paint.Root);
        Array.Fill(points, Vector2.One);
        Array.Fill(stops, new(0.5f, new(0, 1, 0, 1)));
        Assert.Equal(new Vector2[] { new(0, 0), new(100, 0), new(100, 100) }, node.Points);
        Assert.Equal(0, node.Stops[0].Offset);
        Assert.Equal(1, node.Stops[^1].Offset);
        Assert.True(node.InterpolateSrgb);
    }

    /// <summary>Geometry/stop caps and degenerate finite ranges reject outside render recording.</summary>
    [Fact]
    public void BoundedFactoryAdmission()
    {
        ColorStop2D[] stops = [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))];
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineGradient(new Vector2[1026], stops));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, Vector2.One], new ColorStop2D[257]));
        Assert.Throws<ArgumentException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, Vector2.Zero], stops));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, new(0.00001f, 0)], stops));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, new(float.NaN, 0)], stops));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, new(1e13f, 0)], stops));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, Vector2.One], [new(-1, new(1, 0, 0, 1)), stops[1]]));
    }

    /// <summary>Path metrics, stop data and transforms survive compact remapping for both direct and composite leaves.</summary>
    /// <param name="opacity">Whether to nest the gradient in an opacity graph.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompactPathMetricRanges(bool opacity)
    {
        var paint = PaintGraph2D.PolylineGradient([new(0, 0), new(100, 0), new(100, 100)], [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))], true);
        if (opacity)
        {
            paint = PaintGraph2D.Opacity(0.5f, paint);
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.Translate(new(2, 3));
        canvas.FillRect(new(0, 0, 200, 200), paint);
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        var clips = new ClipNormalizationCache2D(target);
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        var program = new DrawingProgram2D(plan.CreateShaderResources(), target, clips);
        uint root = program.Compile(command);
        program.ValidateFiniteData();
        DrawingInstruction gradient = Assert.Single(program.Instructions, node => node.Kind == 19);
        Assert.Equal(new Vector4(0, 2, 200, 0), gradient.D);
        Assert.Equal(new Vector4(0, 100, 0, 0), program.Data[1]);
        Assert.Equal(new Vector4(100, 100, 0, 0), program.Data[3]);
        var page = new DrawRecordPage2D();
        NormalizedClip2D clip = clips.Get(command.State.Clip, Matrix3x2.Identity, command.State.Clip.Elements);
        Assert.False(page.FitsAddition(program, root, clip, default, 96, out _, out _));
        Assert.True(page.FitsAddition(program, root, clip, default, 4096, out _, out _));
        page.Add(command, program, root, new(0, 0, 256, 256), clip);
        DrawDirectoryEntry2D leaf = Assert.Single(page.Paints, entry => entry.Kind == 10);
        Vector4 metric = page.Numeric[(int)leaf.PayloadOffset16 + 2];
        Assert.Equal(2, metric.Y);
        Assert.Equal(200, metric.Z);
        Assert.True(metric.X + (metric.Y * 2) <= page.Numeric.Count);
        Assert.Equal(new Vector4(1, 0, -2, 0), page.Numeric[(int)leaf.PayloadOffset16]);
    }
}
