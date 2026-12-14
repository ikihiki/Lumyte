using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks physical capacity and public contracts independently of the eliminated unit instruction.</summary>
public sealed class UnitOpacityRegressionTests
{
    /// <summary>Nonunit opacity retains exactly 256 legacy instructions with all distinct layer leaves.</summary>
    [Fact]
    public void NonunitLayersReachPhysical256InstructionBoundary()
    {
        var layers = PaintGraph2D.Layers(Enumerable.Range(0, 126).Select(_ => PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1))).ToArray());
        var paint = PaintGraph2D.Opacity(0.5f, layers);
        Assert.Same(layers.Root, Assert.IsType<OpacityPaintNode2D>(paint.Root).Child);
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        DrawingProgram2D program = Compile(plan, paint);
        Assert.Equal(256, program.Instructions.Count);
        Assert.Equal(DrawingProgram2D.MaximumInstructions, program.Instructions.Count);
        Assert.Equal(127, program.Instructions.Count(n => n.Kind == 0));
        Assert.Equal(126, program.Instructions.Count(n => n.Kind == 12));
        DrawingInstruction opacity = Assert.Single(program.Instructions, n => n.Kind == 10);
        Assert.Equal(new Vector4(0.5f), opacity.A);
        Assert.Equal(12u, program.Instructions[(int)opacity.First].Kind);
        Assert.Equal(11u, program.Instructions[^1].Kind);
        program.ValidateFiniteData();
        var oversized = PaintGraph2D.Opacity(0.5f, PaintGraph2D.Layers(Enumerable.Range(0, 127).Select(_ => PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1))).ToArray()));
        Assert.Throws<NotSupportedException>(() => Compile(plan, oversized));
    }

    /// <summary>Unit wrappers preserve shared child identity and transform-keyed DAG compilation.</summary>
    [Fact]
    public void NestedSharedGradientPreservesMatricesAndClip()
    {
        var gradient = PaintGraph2D.LinearGradient(Vector2.Zero, Vector2.UnitX, [new(0, new SRgba<float>(1, 0, 0, 1)), new(1, new SRgba<float>(0, 0, 1, 1))]);
        var nested = PaintGraph2D.Opacity(1, PaintGraph2D.Opacity(1, gradient));
        Assert.Same(gradient.Root, Assert.IsType<OpacityPaintNode2D>(Assert.IsType<OpacityPaintNode2D>(nested.Root).Child).Child);
        PaintGraph2D Graph(PaintGraph2D child) => PaintGraph2D.Composite(
            PaintGraph2D.Transform(Matrix3x2.CreateTranslation(2, 3), child),
            PaintGraph2D.Transform(Matrix3x2.CreateTranslation(5, 7), child));
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        DrawingProgram2D bare = Compile(plan, Graph(gradient), clipped: true);
        DrawingProgram2D folded = Compile(plan, Graph(nested), clipped: true);
        Assert.Equal(bare.Instructions.ToArray(), folded.Instructions.ToArray());
        Assert.Equal(bare.Data.ToArray(), folded.Data.ToArray());
        Assert.Equal(bare.Clip!.Bounds, folded.Clip!.Bounds);
        DrawingInstruction[] gradients = folded.Instructions.Where(n => n.Kind == 6).ToArray();
        Assert.Equal(2, gradients.Length);
        Assert.Equal(new Vector4(1, 0, -2, 0), gradients[0].T0);
        Assert.Equal(new Vector4(0, 1, -3, 0), gradients[0].T1);
        Assert.Equal(new Vector4(1, 0, -5, 0), gradients[1].T0);
        Assert.Equal(new Vector4(0, 1, -7, 0), gradients[1].T1);
        Assert.Equal(new ScissorRect(1, 2, 8, 9), folded.Clip.Bounds);
        Assert.DoesNotContain(folded.Instructions, n => n.Kind == 10);
        folded.ValidateFiniteData();
    }

    /// <summary>Multiple unit parents do not duplicate a shared image or take ownership of its borrowed resources.</summary>
    [Fact]
    public void SharedImageRetainsSingleInputAndBorrowedLifetime()
    {
        var lifetime = new List<string>();
        using (var image = new DispatchTexture { Lifetime = lifetime })
        {
            using (IGraphicsTextureView view = image.CreateView())
            {
                var child = PaintGraph2D.ImagePattern(new() { View = view, Source = new(0, 0, 16, 16) });
                var source = PaintGraph2D.Opacity(1, child);
                var backdrop = PaintGraph2D.Opacity(1, PaintGraph2D.Opacity(1, child));
                using (var plan = new ArgumentTablePlan(new ProfilingDevice()))
                {
                    DrawingProgram2D program = Compile(plan, PaintGraph2D.Composite(source, backdrop));
                    Assert.Single(program.Instructions, n => n.Kind == 9);
                    DrawingInstruction composite = Assert.Single(program.Instructions, n => n.Kind == 12);
                    Assert.Equal(composite.First, composite.Count);
                    Assert.Same(view, Assert.Single(program.Views));
                    Assert.Same(image, Assert.Single(program.Textures));
                    program.ValidateFiniteData();
                }

                Assert.Empty(lifetime);
                Assert.False(image.Disposed);
            }

            Assert.Equal(new[] { "view" }, lifetime);
            Assert.False(image.Disposed);
        }

        Assert.Equal(new[] { "view", "texture" }, lifetime);
    }

    /// <summary>Factories still reject nonfinite and out-of-range values rather than relying on opacity folding.</summary>
    /// <param name="invalid">The invalid color component or opacity.</param>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-0.01f)]
    [InlineData(1.01f)]
    public void PublicFiniteUnitContractIsUnchanged(float invalid)
    {
        var solid = PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.Opacity(invalid, solid));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.Solid(new SRgba<float>(invalid, 0, 0, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PaintGraph2D.LinearGradient(Vector2.Zero, Vector2.UnitX, [new(0, new SRgba<float>(0, 0, 0, 1)), new(1, new SRgba<float>(0, invalid, 0, 1))]));
    }

    /// <summary>Signed zero remains a nonunit multiplier with its child evaluated, not a zero-pruning rule.</summary>
    [Fact]
    public void NegativeZeroOpacityRetainsChildAndSign()
    {
        float negativeZero = BitConverter.Int32BitsToSingle(int.MinValue);
        var child = PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1));
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        DrawingProgram2D program = Compile(plan, PaintGraph2D.Opacity(negativeZero, child));
        DrawingInstruction opacity = Assert.Single(program.Instructions, n => n.Kind == 10);
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(opacity.A.X));
        Assert.Equal(new Vector4(1, 0, 0, 1), program.Instructions[(int)opacity.First].A);
        program.ValidateFiniteData();
    }

    /// <summary>Unit wrappers retain the public depth and expanded-node budgets even when compiler instructions fold.</summary>
    [Fact]
    public void PublicGraphBudgetsStillCountUnitWrappers()
    {
        var solid = PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1));
        PaintGraph2D depth = solid;
        for (int i = 0; i < 127; i++)
        {
            depth = PaintGraph2D.Opacity(1, depth);
        }

        Assert.Throws<ArgumentException>(() => PaintGraph2D.Opacity(1, depth));
        PaintGraph2D expanded = solid;
        for (int i = 0; i < 15; i++)
        {
            expanded = PaintGraph2D.Composite(expanded, expanded);
        }

        var atLimit = PaintGraph2D.Opacity(1, expanded);
        Assert.Same(expanded.Root, Assert.IsType<OpacityPaintNode2D>(atLimit.Root).Child);
        Assert.Throws<ArgumentException>(() => PaintGraph2D.Opacity(1, atLimit));
    }

    private static DrawingProgram2D Compile(ArgumentTablePlan plan, PaintGraph2D paint, bool clipped = false)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        if (clipped)
        {
            canvas.ClipRect(new(1, 2, 8, 9));
        }

        canvas.FillRect(new(0, 0, 8, 8), paint);
        var program = new DrawingProgram2D(plan.CreateShaderResources(), new()
        {
            Description = new() { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
        });
        program.Compile(Assert.Single(canvas.End().Commands));
        return program;
    }
}
