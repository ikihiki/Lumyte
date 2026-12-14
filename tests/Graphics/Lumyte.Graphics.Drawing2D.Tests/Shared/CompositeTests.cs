using Lumyte.Graphics.Abstractions;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Verifies isolated composite compilation and shared paint graph evaluation.</summary>
public sealed partial class CompositeTests
{
    private static DrawingProgram2D Compile(PaintGraph2D paint)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new Rect2D(0, 0, 20, 20), paint);
        DrawingProgram2D program = Program();
        program.Compile(Assert.Single(canvas.End().Commands));
        return program;
    }

    private static DrawingProgram2D Program() => new(new ArgumentTablePlan(new ProfilingDevice()).CreateShaderResources(), new DrawingTargetInfo2D
    {
        Description = new TextureDesc { Width = 64, Height = 64, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment },
    });
}
