using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks deterministic CPU normalization and the sixteen-bit sample oracle.</summary>
public sealed partial class IntegerClipScissorTests
{
    private static DrawingCommand2D Command(Action<Canvas2D> clip)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        clip(canvas);
        canvas.FillCircle(new(16, 16), 32, new SRgba<float>(1, 0, 0, 1));
        return Assert.Single(canvas.End().Commands);
    }

    private static DrawingProgram2D Program() => new(new ArgumentTablePlan(new ProfilingDevice()).CreateShaderResources(), Target());

    private static DrawingTargetInfo2D Target()
        => new() { Description = new() { Width = 32, Height = 32, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
}
