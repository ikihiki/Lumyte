using Lumyte.Graphics.Abstractions;
using Lumyte.UI;
using Lumyte.UI.Media;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Exercises borrowed media through real immutable Drawing2D recordings.</summary>
public sealed partial class UiMediaRecordingTests
{
    private static PreparedImage Source(IGraphicsTextureView view, IGraphicsSampler sampler) => new(new(view, sampler), new(20, 10), new(2, 3, 10, 5));

    private static DrawList2D Record(UiSurface surface)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }
}
