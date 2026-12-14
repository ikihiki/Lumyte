using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks signed winding and parity with GPU readback.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks winding on Vulkan.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanWindingAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckWindingAsync(device);
    }

    /// <summary>Checks winding on wgpu.</summary>
    /// <returns>The asynchronous GPU checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuWindingAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckWindingAsync(device);
    }

    private static async Task CheckWindingAsync(IGraphicDevice device)
    {
        foreach (FillRule2D rule in new[] { FillRule2D.NonZero, FillRule2D.EvenOdd })
        {
            foreach (bool reverse in new[] { false, true })
            {
                // Duplicate contours distinguish signed winding +/-2 from parity zero.
                // The last contour stays open to exercise implicit closing.
                var path = new PathBuilder2D();
                AddRectangle(path, 1, 1, 6, 6, reverse);
                path.MoveTo(new(1, 1));
                path.LineTo(reverse ? new(1, 7) : new(7, 1));
                path.LineTo(new(7, 7));
                path.LineTo(reverse ? new(7, 1) : new(1, 7));
                Path2D outline = path.Build();
                Vector4 expected = rule == FillRule2D.NonZero ? Vector4.One : Vector4.Zero;
                Vector4[] pixels = await RenderAsync(device, 9, 9, canvas =>
                    canvas.FillPath(outline, _white, rule));
                for (int y = 0; y < 9; y++)
                {
                    for (int x = 0; x < 9; x++)
                    {
                        AssertPixel(pixels, 9, x, y, x >= 1 && x < 7 && y >= 1 && y < 7 ? expected : Vector4.Zero);
                    }
                }

                Vector4[] clipped = await RenderAsync(device, 9, 9, canvas =>
                {
                    canvas.ClipPath(outline, rule);
                    canvas.FillRect(new(0, 0, 9, 9), _white);
                });
                AssertPixel(clipped, 9, 3, 3, expected);
                AssertPixel(clipped, 9, 0, 0, Vector4.Zero);
            }
        }
    }
}
