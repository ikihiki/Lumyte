using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Native line pair components share canonical source anchors and actual external atlas leases.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Independent SDF icon and map/viewport text transform, required-member gates and camera optional fallback render together.</summary>
    /// <returns>Forty-eight immediate/retained readbacks with actual consuming retirement.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task AvailableLinePairPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using MapSpriteAtlasOwner owner = await PrepareMixedAtlasAsync(device, true);
        foreach (int profile in new[] { 0, 1, 2, 3 })
        {
            foreach (int zoom in new[] { 0, 1 })
            {
                using MapSpriteAtlasUse snapshot = owner.BeginUse();
                string icon = profile == 2 ? "[\"coalesce\",[\"image\",\"missing\"],[\"image\",\"also-missing\"]]" : "[\"coalesce\",[\"image\",\"missing\"],[\"image\",\"mask\"]]";
                string field = profile == 3 ? "Missing" : "AB";
                string optional = profile == 2 ? ",\"icon-optional\":[\"step\",[\"zoom\"],false,1,true]" : profile == 3 ? ",\"text-optional\":[\"step\",[\"zoom\"],false,1,true]" : string.Empty;
                string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pair\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"symbol-placement\":\"line-center\",\"icon-image\":" + icon + ",\"icon-size\":2,\"icon-offset\":[2,0],\"icon-rotation-alignment\":\"viewport\",\"icon-rotate\":[\"step\",[\"zoom\"],0,1,90],\"text-field\":\"" + field + "\",\"text-font\":[\"Test Font\"],\"text-rotation-alignment\":\"" + (profile == 0 ? "map" : "viewport") + "\"" + optional + "},\"paint\":{\"icon-color\":\"red\",\"icon-opacity\":0.5,\"icon-translate\":[-24,0],\"text-color\":\"#00ff00\",\"text-opacity\":0.5,\"text-translate\":[24,0]}}]}";
                var texts = new Dictionary<string, MapLibreTextCatalog> { ["pair"] = new(new Dictionary<string, TextLayout2D> { ["AB"] = RectangleLayout("AB", 2) }, ["Test Font"]) };
                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", snapshot.Sprites, texts);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("line-pair-gpu", new Source(), [new OrientationStage()], memory, new Runtime());
                await using var map = new MapSession(manager, new CameraOverlapTiles(), new("cartographic-gpu", "v1", new(0, 0, 0, 1), imported.Layers), new(), [new(0, 0, 0)]);
                map.SetViewport(new(512, 128));
                map.SetCamera(new(0, 0, zoom));
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (map.PublishedTiles != 1)
                {
                    map.Advance();
                    await Task.Delay(1, deadline.Token);
                }

                var canvas = new Canvas2D();
                canvas.Begin();
                map.Record(canvas);
                DrawList2D recording = canvas.End();
                bool iconVisible = profile < 2 || (profile == 3 && zoom == 1);
                bool textVisible = profile < 2 || (profile == 2 && zoom == 1);
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    using MapSpriteAtlasUse consuming = owner.BeginUse();
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recording);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteUse: consuming);
                    Pixel(pixels, dpi, zoom == 0 ? 236 : 232, zoom == 0 ? 64 : 68, iconVisible ? (byte)188 : (byte)0, 0, 0);
                    Pixel(pixels, dpi, profile == 0 ? 280 : 268, profile == 0 ? 52 : 64, 0, textVisible ? (byte)188 : (byte)0, 0);
                    Pixel(pixels, dpi, profile == 0 ? 280 : 292, profile == 0 ? 76 : 64, 0, textVisible ? (byte)188 : (byte)0, 0);
                    Pixel(pixels, dpi, 256, 64, 0, 0, 0);
                    using MapSpriteAtlasUse retainedUse = owner.BeginUse();
                    using var retained = new DrawingScene2D();
                    DrawingNodeId2D node = retained.Insert(retained.Root, 0, recording);
                    retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = retained.Borrow();
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteUse: retainedUse));
                }
            }
        }
    }
}
