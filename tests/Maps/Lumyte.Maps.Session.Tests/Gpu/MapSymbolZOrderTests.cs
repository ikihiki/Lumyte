using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Painter sorting is independent from collision placement and uses original symbol anchors.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Viewport-y and source order diverge in actual overlapping pixels and survive retained replay.</summary>
    /// <returns>Thirty-six native readbacks across explicit enum policies and sort-key precedence.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task SymbolZOrderPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (string mode in new[] { "source", "viewport-y", "auto" })
        {
            foreach (bool keyed in new[] { false, true })
            {
                await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(true, false, false, ordering: "\"" + mode + "\"", viewportCase: true, keyed: keyed);
                var canvas = new Canvas2D();
                canvas.Begin();
                scene.Map.Record(canvas);
                DrawList2D recording = canvas.End();
                bool red = mode == "viewport-y" || (mode == "auto" && !keyed);
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recording);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                    Pixel(pixels, dpi, 256, 60, (byte)(red ? 255 : 0), 0, (byte)(red ? 0 : 255));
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
