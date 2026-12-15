using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks immutable command pages and sharing boundaries.</summary>
public sealed partial class RetainedSceneContentTests
{
    private static DrawList2D Record(int count)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < count; index++)
        {
            canvas.FillRect(new(index, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        }

        return canvas.End();
    }
}
