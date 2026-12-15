using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks scratch capacities against independent pixel expectations.</summary>
public sealed partial class Drawing2DTests
{
    private static async Task CheckProgramCapacitiesAsync(IGraphicDevice device)
    {
        // Run the retained nonunit 256-entry case before any other shader use in
        // this fixture, including the dedicated cold-cache Vulkan invocation.
        await CheckNonunitProgramCapacity256Async(device);

        // Unit-opacity folding combinations are checked against the exact CPU
        // instruction stream. Retain native small/large program execution here.
        using var reuse = new SerialDrawingResources(device);
        foreach (int layers in new[] { 2, 3 })
        {
            var paint = PaintGraph2D.Layers(Enumerable.Range(0, layers).Select(_ => PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1))).ToArray());
            Vector4[] pixels = await RenderAsync(device, 2, 1, canvas => canvas.FillRect(new(0, 0, 1, 1), paint));
            AssertPixel(pixels, 2, 0, 0, new(1, 0, 0, 1));
            AssertPixel(pixels, 2, 1, 0, Vector4.Zero);
            Vector4[] records = await RenderAsync(device, 2, 1, canvas => canvas.FillRect(new(0, 0, 1, 1), paint), useDefaultResources: true);
            AssertPixel(records, 2, 0, 0, new(1, 0, 0, 1));
            AssertPixel(records, 2, 1, 0, Vector4.Zero);
        }
    }
}
