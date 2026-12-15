using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Explicit source fractions remain independent from clipped or nonuniform local geometry length.</summary>
public sealed class SourceProgressPaintTests
{
    /// <summary>Both input arrays are snapshotted and nonuniform fractions survive compact remapping.</summary>
    [Fact]
    public void SourceFractionsAndCompactMetric()
    {
        Vector2[] points = [new(0, 0), new(100, 0), new(100, 100)];
        double[] fractions = [0.2, 0.7, 0.8];
        var paint = PaintGraph2D.PolylineGradient(points, fractions, [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))], true);
        PolylinePaintNode2D node = Assert.IsType<PolylinePaintNode2D>(paint.Root);
        Array.Fill(points, Vector2.Zero);
        Array.Fill(fractions, 0);
        Assert.Equal(new double[] { 0.2, 0.7, 0.8 }, node.SourceProgress);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 200, 200), paint);
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        var clips = new ClipNormalizationCache2D(target);
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        var program = new DrawingProgram2D(plan.CreateShaderResources(), target, clips);
        uint root = program.Compile(command);
        program.ValidateFiniteData();
        DrawingInstruction gradient = Assert.Single(program.Instructions, value => value.Kind == 19);
        Assert.Equal(1, gradient.D.W);
        Assert.Equal(0.2f, program.Data[1].Z);
        Assert.InRange(program.Data[1].W, 0.4999999f, 0.5000001f);
        Assert.InRange(program.Data[3].W, 0.0999999f, 0.1000001f);
        var page = new DrawRecordPage2D();
        NormalizedClip2D clip = clips.Get(command.State.Clip, Matrix3x2.Identity, command.State.Clip.Elements);
        Assert.True(page.FitsAddition(program, root, clip, default, 4096, out _, out _));
        page.Add(command, program, root, new(0, 0, 256, 256), clip);
        DrawDirectoryEntry2D leaf = Assert.Single(page.Paints, value => value.Kind == 10);
        Vector4 descriptor = page.Numeric[(int)leaf.PayloadOffset16 + 2];
        Assert.Equal(1, descriptor.W);
        Assert.Equal(0.2f, page.Numeric[(int)descriptor.X + 1].Z);
    }

    /// <summary>Ambiguous or float-collapsed source intervals reject instead of silently normalizing.</summary>
    [Fact]
    public void InvalidSourceFractions()
    {
        ColorStop2D[] stops = [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))];
        Assert.Throws<ArgumentException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, Vector2.One], [0d], stops));
        Assert.Throws<ArgumentException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, Vector2.Zero, Vector2.One], [0d, 0.5, 1], stops));
        foreach (double[] invalid in new double[][] { [0.5, 0.4], [-0.1, 1], [0, 1.1], [0, double.NaN], [0.5, 0.5000000001] })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.PolylineGradient([Vector2.Zero, Vector2.One], invalid, stops));
        }
    }
}
