using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Tests;

/// <summary>Retains a physical maximum-sized program independently of unit-opacity folding.</summary>
public sealed partial class Drawing2DTests
{
    private static async Task CheckNonunitProgramCapacity256Async(IGraphicDevice device)
    {
        // Distinct solid nodes prevent DAG deduplication: shape + transparent +
        // 126 * (solid + source-over) + nonunit opacity + final multiply = 256.
        var layers = PaintGraph2D.Layers(Enumerable.Range(0, 126).Select(_ => PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1))).ToArray());
        var paint = PaintGraph2D.Opacity(0.5f, layers);
        foreach (bool records in new[] { false, true })
        {
            Vector4[] pixels = await RenderAsync(device, 2, 1, canvas => canvas.FillRect(new(0, 0, 1, 1), paint), useDefaultResources: records);
            AssertPixel(pixels, 2, 0, 0, new(0.5f, 0, 0, 0.5f));
            AssertPixel(pixels, 2, 1, 0, Vector4.Zero);
        }
    }
}
