using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks scratch capacities against independent pixel expectations.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks the small/large boundary and maximum program size on wgpu.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuProgramCapacitiesAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckProgramCapacitiesAsync(device);
    }

    /// <summary>Checks the small/large boundary and maximum program size on Vulkan.</summary>
    /// <returns>The asynchronous pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanProgramCapacitiesAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckProgramCapacitiesAsync(device);
    }

    private static async Task CheckProgramCapacitiesAsync(IGraphicDevice device)
    {
        // Run the retained nonunit 256-entry case before any other shader use in
        // this fixture, including the dedicated cold-cache Vulkan invocation.
        await CheckNonunitProgramCapacity256Async(device);

        // Shape + initial transparent layer + two nodes per layer + final
        // multiply = 2 * layers + 3. Only nonunit opacity adds an instruction.
        // Existing unit wrappers now exercise folding, not physical capacity.
        foreach ((int layers, int opacity) in new[] { (126, 1), (126, 0), (2, 1), (3, 0), (6, 1), (6, 2) })
        {
            var paint = PaintGraph2D.Layers(Enumerable.Range(0, layers).Select(_ => PaintGraph2D.Solid(new SRgba<float>(1, 0, 0, 1))).ToArray());
            for (int i = 0; i < opacity; i++)
            {
                paint = PaintGraph2D.Opacity(1, paint);
            }

            Vector4[] pixels = await RenderAsync(device, 2, 1, canvas => canvas.FillRect(new(0, 0, 1, 1), paint));
            AssertPixel(pixels, 2, 0, 0, new(1, 0, 0, 1));
            AssertPixel(pixels, 2, 1, 0, Vector4.Zero);
            Vector4[] records = await RenderAsync(device, 2, 1, canvas => canvas.FillRect(new(0, 0, 1, 1), paint), useDefaultResources: true);
            AssertPixel(records, 2, 0, 0, new(1, 0, 0, 1));
            AssertPixel(records, 2, 1, 0, Vector4.Zero);
        }
    }
}
