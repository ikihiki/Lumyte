using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Pixel regressions for geometry spatial filtering on complex map-like paths.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Spatial filtering preserves holes, translucent union coverage, clipping and subpixel transforms.</summary>
    /// <returns>The completed real GPU readback comparison.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task IndexedGeometryPreservesComplexCoverageAsync()
    {
        using var device = VulkanDevice.Create();
        await VerifyIndexedGeometryAsync(device);
    }

    /// <summary>The native WebGPU path preserves sample coverage and painter order across instanced solid runs.</summary>
    /// <returns>The completed actual WebGPU readback comparison.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task IndexedGeometryPreservesWebGpuCoverageAsync()
    {
        using var device = WgpuDevice.Create();
        await VerifyIndexedGeometryAsync(device);
    }

    private static async Task VerifyIndexedGeometryAsync(IGraphicDevice device)
    {
        foreach (float dpi in new[] { 1f, 2f })
        {
            foreach (FillRule2D rule in new[] { FillRule2D.NonZero, FillRule2D.EvenOdd })
            {
                foreach (float offset in new[] { 0f, 0.5f })
                {
                    var canvas = new Canvas2D();
                    canvas.Begin();
                    canvas.FillRect(new(0, 0, 512, 128), new SRgba<float>(0, 0, 0, 1));
                    canvas.ClipRect(new(8, 8, 496, 112));
                    if (offset != 0)
                    {
                        canvas.ConcatTransform(new(-1, 0, 0, 1, 512, 0));
                    }

                    canvas.Translate(new(offset, offset * 0.5f));
                    var polygon = new PathBuilder2D();
                    Ring(180, 45, false);
                    Ring(80, 20, true);
                    canvas.FillPath(polygon.Build(), new SRgba<float>(1, 0, 0, 0.5f), rule);
                    canvas.FillPath(polygon.Build(), new SRgba<float>(0, 0, 1, 0.5f), rule);
                    var road = new PathBuilder2D();
                    road.MoveTo(new(12, 98));
                    for (int i = 1; i <= 80; i++)
                    {
                        road.LineTo(new(12 + (i * 6), 98 + (MathF.Sin(i * 0.5f) * 14)));
                    }

                    canvas.StrokePath(road.Build(), new SRgba<float>(0, 1, 0, 0.5f), new() { Width = 8, Join = LineJoin2D.Round, Cap = LineCap2D.Round });
                    DrawList2D drawing = canvas.End();
                    byte[] linear;
                    try
                    {
                        AppContext.SetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", true);
                        linear = await RenderAsync(device, drawing, null, dpi);
                    }
                    finally
                    {
                        AppContext.SetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", false);
                    }

                    byte[] indexed = await RenderAsync(device, drawing, null, dpi);
                    Assert.Equal(linear, indexed);
                    using var scene = new DrawingScene2D();
                    scene.Insert(scene.Root, 0, drawing);
                    using DrawingSceneReadLease2D borrow = scene.Borrow();
                    Assert.Equal(linear, await RenderAsync(device, null, borrow, dpi));
                    Pixel(indexed, dpi, 256, 64, 0, 0, 0);
                    Pixel(indexed, dpi, 120, 64, 137, 0, 188);
                    Pixel(indexed, dpi, 5, 64, 0, 0, 0);

                    void Ring(float rx, float ry, bool reverse)
                    {
                        for (int i = 0; i < 96; i++)
                        {
                            float angle = i * MathF.Tau / 96 * (reverse ? -1 : 1);
                            Vector2 point = new(256 + (MathF.Cos(angle) * rx), 64 + (MathF.Sin(angle) * ry));
                            if (i == 0)
                            {
                                polygon.MoveTo(point);
                            }
                            else
                            {
                                polygon.LineTo(point);
                            }
                        }

                        polygon.Close();
                    }
                }
            }
        }
    }
}
