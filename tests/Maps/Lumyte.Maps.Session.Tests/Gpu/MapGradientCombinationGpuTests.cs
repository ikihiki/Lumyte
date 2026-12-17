using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Combined gradient side geometry and legacy opacity use the native imported-source pipeline.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Offsets, center gaps and identity opacity retain source colors, clear gaps and retained equality.</summary>
    /// <returns>Eighteen native readbacks for three geometry configurations and DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task GradientGapOffsetLegacyPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach ((int gap, int offset) in new[] { (0, 10), (20, 10), (20, -10) })
        {
            string json = """{"version":8,"sources":{"route":{"type":"geojson","lineMetrics":true,"data":{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road","alpha":0.5},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}}},"layers":[{"id":"bg","type":"background","paint":{"background-color":"black"}},{"id":"road","type":"line","source":"route","paint":{"line-width":8,"line-color":"#00000000","line-gradient":["interpolate",["linear"],["line-progress"],0,"red",1,"blue"],"line-opacity":{"type":"identity","property":"alpha","default":1},"line-translate":[12,-4],"line-blur":1,"line-gap-width":["step",["zoom"],GAP,1,0],"line-offset":["case",["has","name"],OFFSET,0]}}]}""".Replace("GAP", gap.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("OFFSET", offset.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            var prepared = GeoJsonLineStylePreparation.Create(json, "route", "gradient-combination", "v1", new("gradient-combination"), "synthetic");
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("gradient-combination", new GeoJsonLineSource(prepared.Registration), [new GeoJsonLineResourceStage(prepared.Registration)], memory, new Runtime());
            await using var map = new MapSession(manager, prepared.Tiles, prepared.Style, new(), [new(0, 0, 0)]);
            map.SetViewport(new(512, 128));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (map.PublishedTiles != 1)
            {
                map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            var canvas = new Canvas2D();
            canvas.Begin();
            map.Record(canvas);
            DrawList2D draw = canvas.End();
            using var retained = new DrawingScene2D();
            DrawingNodeId2D node = retained.Insert(retained.Root, 0, draw);
            retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
            using DrawingSceneReadLease2D borrow = retained.Borrow();
            foreach (float dpi in new[] { 1f, 1.5f, 2f })
            {
                var replay = new Canvas2D();
                replay.Begin();
                replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                replay.Replay(draw);
                byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                int center = 60 + offset;
                int side = gap > 0 ? (gap + 8) / 2 : 0;
                Purple(pixels, dpi, center - side);
                if (gap > 0)
                {
                    Purple(pixels, dpi, center + side);
                    Pixel(pixels, dpi, 268, center, 0, 0, 0);
                }

                Pixel(pixels, dpi, 268, 110, 0, 0, 0);
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
            }

            await map.DisposeAsync();
            Assert.Equal(0, map.PublishedTiles);
        }

        static void Purple(byte[] pixels, float dpi, int y)
        {
            int at = (((int)(y * dpi) * (int)(512 * dpi)) + (int)(268 * dpi)) * 4;
            Assert.InRange((int)pixels[at], 88, 96);
            Assert.InRange((int)pixels[at + 2], 88, 96);
        }
    }
}
