using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared glyph runs remain distance masks through MapLibre text colors, point and line placement.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Positioned glyph fields follow dynamic size/rotation/color/opacity/halo without being replaced by solid rectangles.</summary>
    /// <returns>Seventy-two immediate/retained software-Vulkan readbacks with confirmed atlas retirement.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task PreparedGlyphTextPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        MapLibreGlyphRange range = GlyphAtlasRange();
        var atlas = MapLibreGlyphAtlas.Prepare([range], 40, 20, new(8, 0.75f, 2));
        await using MapSpriteAtlasOwner owner = await UploadGlyphAtlasAsync(device, atlas);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool line in new[] { false, true })
            {
                foreach (bool blur in new[] { false, true })
                {
                    foreach (int zoom in new[] { 0, 1 })
                    {
                        byte[]? reference = null;
                        foreach (bool dynamic in new[] { false, true })
                        {
                            using MapSpriteAtlasUse use = owner.BeginUse();
                            var run = MapPreparedGlyphRun.Prepare("AB", [new(use.Sprites["g65"], new(-8, -10)), new(use.Sprites["g66"], new(16, -10))], new(-8, -10, 40, 16), new(0, -10, 48, 16));
                            var catalog = MapLibreTextCatalog.FromGlyphRuns(new Dictionary<string, MapPreparedGlyphRun> { ["AB"] = run }, ["Test Glyphs"]);
                            string size = dynamic ? "[\"step\",[\"zoom\"],16,1,32]" : zoom == 0 ? "16" : "32";
                            string rotation = line ? "0" : dynamic ? "[\"step\",[\"zoom\"],0,1,90]" : zoom == 0 ? "0" : "90";
                            string color = dynamic ? "[\"case\",[\"has\",\"name\"],\"#00ff00\",\"red\"]" : "\"#00ff00\"";
                            string opacity = dynamic ? "[\"step\",[\"zoom\"],0.5,1,0.5]" : "0.5";
                            string halo = dynamic ? "[\"step\",[\"zoom\"],1,1,1]" : "1";
                            string fade = blur ? dynamic ? "[\"step\",[\"zoom\"],0.5,1,0.5]" : "0.5" : "0";
                            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-field\":[\"get\",\"name\"],\"text-font\":[\"Test Glyphs\"],\"text-size\":" + size + ",\"text-rotate\":" + rotation + ",\"symbol-placement\":\"" + (line ? "line-center" : "point") + "\"},\"paint\":{\"text-color\":" + color + ",\"text-opacity\":" + opacity + ",\"text-halo-color\":\"blue\",\"text-halo-width\":" + halo + ",\"text-halo-blur\":" + fade + "}}]}";
                            MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog });
                            var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                            await using var memory = new MemoryManager();
                            await using var manager = new ResourceManager("glyph-text-gpu", new Source(), [new GlyphTextStage(line)], memory, new Runtime());
                            await using var map = new MapSession(manager, new CameraOverlapTiles(), style, new(), [new(0, 0, 0)]);
                            map.SetViewport(new(512, 128));
                            map.SetCamera(new(0, 0, zoom));
                            Assert.Equal(zoom, map.Camera.Zoom);
                            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                            while (map.PublishedTiles != 1)
                            {
                                map.Advance();
                                await Task.Delay(1, deadline.Token);
                            }

                            var canvas = new Canvas2D();
                            canvas.Begin();
                            map.Record(canvas);
                            DrawList2D recorded = canvas.End();
                            var replay = new Canvas2D();
                            replay.Begin();
                            replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                            replay.Replay(recorded);
                            byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteUse: use);
                            bool rotated = !line && zoom == 1;
                            Pixel(pixels, dpi, rotated ? 256 : zoom == 0 ? 244 : 232, rotated ? 40 : 64, 0, 188, 137);
                            Pixel(pixels, dpi, rotated ? 256 : zoom == 0 ? 268 : 280, rotated ? 88 : 64, 0, 188, 137);
                            Pixel(pixels, dpi, 220, 10, 0, 0, 0);
                            bool haloOnly = false;
                            for (int index = 0; index < pixels.Length; index += 4)
                            {
                                haloOnly |= pixels[index] == 0 && pixels[index + 1] == 0 && pixels[index + 2] > 20;
                            }

                            Assert.True(haloOnly);
                            if (reference is null)
                            {
                                reference = pixels;
                            }
                            else
                            {
                                Assert.Equal(reference, pixels);
                                using MapSpriteAtlasUse retainedUse = owner.BeginUse();
                                using var scene = new DrawingScene2D();
                                DrawingNodeId2D node = scene.Insert(scene.Root, 0, recorded);
                                scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                                using DrawingSceneReadLease2D borrow = scene.Borrow();
                                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteUse: retainedUse));
                            }
                        }
                    }
                }
            }
        }
    }

    private sealed class GlyphTextStage(bool line) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, line ? MapGeometryType.LineString : MapGeometryType.Point, [line ? new([new(256, 512), new(768, 512)], false) : new([new(512, 512)], false)], [new("name", "AB")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
