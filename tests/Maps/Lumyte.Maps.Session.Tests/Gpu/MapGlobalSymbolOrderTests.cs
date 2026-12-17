using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Source tile boundaries do not override explicitly configured symbol priority.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Adjacent source anchors overlap on actual GPU pixels independent of source traversal.</summary>
    /// <returns>Twenty-four software/hardware Vulkan readbacks with immediate/retained equivalence.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task GlobalSymbolSortPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (bool overlap in new[] { false, true })
        {
            foreach (bool reverse in new[] { false, true })
            {
                await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(overlap, reverse, false);
                var canvas = new Canvas2D();
                canvas.Begin();
                scene.Map.Record(canvas);
                DrawList2D recording = canvas.End();
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recording);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                    Pixel(pixels, dpi, 256, 63, (byte)(overlap ? 255 : 0), 0, (byte)(overlap ? 0 : 255));
                    Pixel(pixels, dpi, 220, 10, 0, 0, 0);
                    using var retained = new DrawingScene2D();
                    DrawingNodeId2D node = retained.Insert(retained.Root, 0, recording);
                    retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = retained.Borrow();
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
                }
            }
        }
    }
}
