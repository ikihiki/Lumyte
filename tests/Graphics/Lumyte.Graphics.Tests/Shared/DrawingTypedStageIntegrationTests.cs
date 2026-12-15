using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks explicit typed acquisition, transfer ordering and failure retirement for drawing components.</summary>
public sealed partial class DrawingTypedStageIntegrationTests
{
    private static TextureDesc Description => new() { Width = 4, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    private static DrawList2D List()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }
}
