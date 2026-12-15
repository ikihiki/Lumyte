using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks program construction and identity folding without a native device.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks every former GPU folding combination lowers to exactly the unwrapped CPU program.</summary>
    /// <param name="layers">The number of independent source-over layers.</param>
    /// <param name="opacity">The number of identity wrappers.</param>
    [Theory]
    [InlineData(126, 1)]
    [InlineData(126, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 0)]
    [InlineData(6, 1)]
    [InlineData(6, 2)]
    public void UnitOpacityCapacityCombinationsHaveIdenticalCpuPrograms(int layers, int opacity)
    {
        var paint = PaintGraph2D.Layers(Enumerable.Range(0, layers)
            .Select(_ => PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1))).ToArray());
        DrawingProgram2D expected = CompileCapacityPaint(paint);
        for (int index = 0; index < opacity; index++)
        {
            paint = PaintGraph2D.Opacity(1, paint);
        }

        DrawingProgram2D actual = CompileCapacityPaint(paint);
        Assert.Equal((2 * layers) + 3, expected.Instructions.Count);
        Assert.Equal(expected.Instructions.ToArray(), actual.Instructions.ToArray());
        Assert.Equal(expected.Data.ToArray(), actual.Data.ToArray());
        Assert.Empty(actual.Views);
        Assert.Empty(actual.Samplers);
    }

    /// <summary>Checks the retained physical maximum is 256 instructions and the next layer is rejected on CPU.</summary>
    [Fact]
    public void NonunitCapacityLimitIsEnforcedWithoutGpu()
    {
        PaintGraph2D Paint(int layers) => PaintGraph2D.Opacity(0.5f, PaintGraph2D.Layers(Enumerable.Range(0, layers)
            .Select(_ => PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1))).ToArray()));
        DrawingProgram2D maximum = CompileCapacityPaint(Paint(126));
        Assert.Equal(DrawingProgram2D.MaximumInstructions, maximum.Instructions.Count);
        Assert.Throws<NotSupportedException>(() => CompileCapacityPaint(Paint(127)));
    }

    private static DrawingProgram2D CompileCapacityPaint(PaintGraph2D paint)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 1, 1), paint);
        var target = new DrawingTargetInfo2D
        {
            Description = new() { Width = 2, Height = 1, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment },
            LoadOp = AttachmentLoadOp.Clear,
        };
        var program = new DrawingProgram2D(null, target);
        program.Compile(Assert.Single(canvas.End().Commands));
        program.ValidateFiniteData();
        return program;
    }
}
