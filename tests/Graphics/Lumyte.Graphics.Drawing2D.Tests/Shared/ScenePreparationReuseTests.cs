using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks placement reuse, local spatial invalidation, and immutable clip sharing.</summary>
public sealed partial class ScenePreparationReuseTests
{
    private static DrawList2D Content()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 4, 4), new SRgba<float>(1, 0, 0, 1));
        return canvas.End();
    }
}
