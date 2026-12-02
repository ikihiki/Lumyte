using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks unit-opacity lowering without changing public graphs or borrowed image inputs.</summary>
public sealed class UnitOpacityTests
{
    /// <summary>Unit wrappers retain public identity but compile to exactly the bare image program and page.</summary>
    /// <param name="wrappers">The number of unit wrappers.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void UnitImageMatchesBareChild(int wrappers)
    {
        using var image = new DispatchTexture();
        using IGraphicsTextureView view = image.CreateView();
        var bare = PaintGraph2D.ImagePattern(new() { View = view, Source = new(0, 0, 16, 16) });
        PaintGraph2D wrapped = bare;
        for (int i = 0; i < wrappers; i++)
        {
            wrapped = PaintGraph2D.Opacity(1, wrapped);
        }

        Assert.IsType<OpacityPaintNode2D>(wrapped.Root);
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        DrawingTargetInfo2D target = Target();
        var clips = new ClipNormalizationCache2D(target);
        DrawingCommand2D Command(PaintGraph2D paint)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.Translate(new(2, 3));
            canvas.FillRect(new(0, 0, 8, 8), paint);
            return Assert.Single(canvas.End().Commands);
        }

        DrawingCommand2D bareCommand = Command(bare), wrappedCommand = Command(wrapped);
        var baseline = new DrawingProgram2D(plan.CreateShaderResources(), target, clips);
        var actual = new DrawingProgram2D(plan.CreateShaderResources(), target, clips);
        uint bareRoot = baseline.Compile(bareCommand), wrappedRoot = actual.Compile(wrappedCommand);
        Assert.DoesNotContain(actual.Instructions, instruction => instruction.Kind == 10);
        Assert.Equal(bareRoot, wrappedRoot);
        Assert.Equal(baseline.Instructions.ToArray(), actual.Instructions.ToArray());
        Assert.Equal(baseline.Data.ToArray(), actual.Data.ToArray());
        Assert.Same(view, Assert.Single(actual.Views));
        Assert.Same(image, Assert.Single(actual.Textures));
        Assert.Equal(baseline.Samplers.ToArray(), actual.Samplers.ToArray());
        baseline.ValidateFiniteData();
        actual.ValidateFiniteData();
        var barePage = new DrawRecordPage2D();
        var actualPage = new DrawRecordPage2D();
        NormalizedClip2D outer = clips.Get(bareCommand.State.Clip, Matrix3x2.Identity, bareCommand.State.Clip.Elements);
        barePage.Add(bareCommand, baseline, bareRoot, new(0, 0, 64, 64), outer);
        actualPage.Add(wrappedCommand, actual, wrappedRoot, new(0, 0, 64, 64), outer);
        Assert.Equal(barePage.Records.ToArray(), actualPage.Records.ToArray());
        Assert.Equal(barePage.Paints.ToArray(), actualPage.Paints.ToArray());
        Assert.Equal(barePage.Images.ToArray(), actualPage.Images.ToArray());
        Assert.Equal(barePage.Numeric.ToArray(), actualPage.Numeric.ToArray());
        Assert.Equal(2, actualPage.PaintClosureBound);
        Assert.Equal(5u, actualPage.Paints[(int)Assert.Single(actualPage.Records).PaintId].Kind);
        Assert.False(image.Disposed);
    }

    /// <summary>Nonunit opacity still compiles its image and retains the multiplier instruction.</summary>
    /// <param name="opacity">The nonunit opacity.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    public void NonunitOpacityRetainsChildAndMultiplier(float opacity)
    {
        using var image = new DispatchTexture();
        using IGraphicsTextureView view = image.CreateView();
        var child = PaintGraph2D.ImagePattern(new() { View = view, Source = new(0, 0, 16, 16) });
        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        var program = new DrawingProgram2D(plan.CreateShaderResources(), Target());
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), PaintGraph2D.Opacity(opacity, child));
        program.Compile(Assert.Single(canvas.End().Commands));
        DrawingInstruction instruction = Assert.Single(program.Instructions, n => n.Kind == 10);
        Assert.Equal(opacity, instruction.A.X);
        Assert.Equal(9u, program.Instructions[(int)instruction.First].Kind);
        Assert.Same(view, Assert.Single(program.Views));
        Assert.Same(image, Assert.Single(program.Textures));
    }

    /// <summary>Unit folding still traverses each wrapper and rejects the original compiler depth overflow.</summary>
    [Fact]
    public void UnitWrappersPreserveCompilerDepthLimit()
    {
        var paint = PaintGraph2D.Solid(default);
        for (int i = 0; i < 65; i++)
        {
            paint = PaintGraph2D.Opacity(1, paint);
        }

        using var plan = new ArgumentTablePlan(new ProfilingDevice());
        var program = new DrawingProgram2D(plan.CreateShaderResources(), Target());
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), paint);
        Assert.Throws<NotSupportedException>(() => program.Compile(Assert.Single(canvas.End().Commands)));
    }

    private static DrawingTargetInfo2D Target() => new()
    {
        Description = new() { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
    };
}
