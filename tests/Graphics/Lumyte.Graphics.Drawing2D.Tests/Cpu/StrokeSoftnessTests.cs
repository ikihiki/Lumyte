using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Bounded weighted-union stroke softness without repeated paint application.</summary>
public sealed class StrokeSoftnessTests
{
    /// <summary>Zero preserves single-mask compilation; positive softness uses bounded whole-stroke unions.</summary>
    /// <param name="softness">Logical edge ramp.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(20)]
    public void SinglePaintCompilation(float softness)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawLine(new(10, 32), new(50, 32), new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), new StrokeStyle2D { Width = 16, EdgeSoftness = softness });
        var program = new DrawingProgram2D(new ArgumentTablePlan(new ProfilingDevice()).CreateShaderResources(), new DrawingTargetInfo2D
        {
            Description = new TextureDesc { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
        });
        program.Compile(Assert.Single(canvas.End().Commands));
        program.ValidateFiniteData();
        if (softness == 0)
        {
            Assert.Single(program.Instructions, node => node.Kind == 5);
        }
        else
        {
            DrawingInstruction shape = Assert.Single(program.Instructions, node => node.Kind == 18);
            Assert.Equal(16u, shape.Count);
            Vector4[] slices = program.Data.Skip((int)shape.First).Take((int)shape.Count).ToArray();
            Assert.Equal(softness == 4 ? 16 : 11, slices.Count(slice => slice.Y > 0));
            Assert.InRange(slices.Sum(slice => slice.Z), 0.75f, 1f);
        }

        Assert.Single(program.Instructions, node => node.Kind == 0 && node.A == new Vector4(0.5f, 0, 0, 0.5f));
        Assert.InRange(program.Instructions.Count, 1, 80);
    }

    /// <summary>Compact records remap every weighted range and admit all payload bytes before allocation.</summary>
    [Fact]
    public void WeightedRecordRangesAndAdmission()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawLine(new(10, 32), new(50, 32), new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), new StrokeStyle2D { Width = 16, EdgeSoftness = 4 });
        canvas.DrawLine(new(10, 20), new(50, 20), new Lumyte.Mathematics.Colors.SRgba<float>(1, 0, 0, 0.5f), new StrokeStyle2D { Width = 16, EdgeSoftness = 20 });
        var target = new DrawingTargetInfo2D { Description = new TextureDesc { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
        var clips = new ClipNormalizationCache2D(target);
        var page = new DrawRecordPage2D();
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        foreach (DrawingCommand2D command in canvas.End().Commands)
        {
            var program = new DrawingProgram2D(plan.CreateShaderResources(), target, clips, recordLowering: true);
            uint root = program.Compile(command);
            NormalizedClip2D clip = clips.Get(command.State.Clip, Matrix3x2.Identity, command.State.Clip.Elements);
            Assert.False(page.FitsAddition(program, root, clip, default, 256, out _, out _));
            Assert.True(page.FitsAddition(program, root, clip, default, 16384, out _, out _));
            page.Add(command, program, root, new(0, 0, 64, 64), clip);
        }

        Assert.Equal(2, page.Records.Count);
        Assert.All(page.Records, record =>
        {
            Assert.Equal(10u, record.Kind);
            Assert.Equal(16u, record.PayloadCount);
            for (int i = 0; i < 16; i++)
            {
                Vector4 slice = page.Numeric[(int)record.PayloadOffset16 + i];
                Assert.InRange(slice.Z, 0, 1);
                Assert.True(slice.X + (slice.Y * 3) <= page.Numeric.Count);
            }
        });
    }

    /// <summary>Repeated mask generation rejects incrementally rather than accumulating sixteen oversized meshes.</summary>
    [Fact]
    public void SoftStrokePayloadBudget()
    {
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        for (int i = 1; i <= 3000; i++)
        {
            path.LineTo(new(i, (i % 2) * 20));
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.StrokePath(path.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)), new StrokeStyle2D { Width = 16, EdgeSoftness = 4, Join = LineJoin2D.Bevel });
        var program = new DrawingProgram2D(null, new DrawingTargetInfo2D
        {
            Description = new TextureDesc { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
        });
        Assert.Throws<NotSupportedException>(() => program.Compile(Assert.Single(canvas.End().Commands)));
        Assert.InRange(program.AdmissionDataCount, 16, 262144);
    }

    /// <summary>Invalid or unbounded expanded widths reject before canvas recording.</summary>
    /// <param name="softness">Invalid ramp width.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(65537)]
    public void RejectInvalidSoftness(float softness)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<ArgumentOutOfRangeException>(() => canvas.DrawLine(Vector2.Zero, Vector2.One, new Lumyte.Mathematics.Colors.SRgba<float>(1, 1, 1, 1), new StrokeStyle2D { EdgeSoftness = softness }));
        Assert.Empty(canvas.End().Commands);
    }
}
