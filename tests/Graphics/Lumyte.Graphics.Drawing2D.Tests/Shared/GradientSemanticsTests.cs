using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Verifies COLR color lines and geometries reach the standard GPU evaluator without approximation.</summary>
public sealed partial class GradientSemanticsTests
{
    private static DrawingProgram2D Compile(PaintGraph2D paint)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new Rect2D(0, 0, 100, 100), paint);
        var target = new DrawingTargetInfo2D
        {
            Description = new TextureDesc { Width = 100, Height = 100, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
        };
        var program = new DrawingProgram2D(new ArgumentTablePlan(new ProfilingDevice()).CreateShaderResources(), target);
        program.Compile(Assert.Single(canvas.End().Commands));
        program.ValidateFiniteData();
        return program;
    }
}
