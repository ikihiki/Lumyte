using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks physical capacity and public contracts independently of the eliminated unit instruction.</summary>
public sealed partial class UnitOpacityRegressionTests
{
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
