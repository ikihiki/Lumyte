using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared glyph runs remain distance masks through MapLibre text colors, point and line placement.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Positioned glyph fields follow dynamic size/rotation/color/opacity/halo without being replaced by solid rectangles.</summary>
    /// <returns>Fixed 2D command contracts without shader execution or pixel readback.</returns>
    [Fact]
    public async Task PreparedGlyphTextCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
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

                            var canvas = new Fake2D();
                            canvas.Begin();
                            map.Record(canvas);
                            DrawList2D recorded = canvas.End();
                            var replay = new Fake2D();
                            replay.Begin();
                            replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                            replay.Replay(recorded);
                            byte[] contract = await RecordCommandsAsync(device, replay.End(), null, dpi, spriteUse: use);
                            DistanceFieldPaintNode2D[] fields = recorded.Commands.OfType<FillPathCommand2D>().Select(command => command.Paint.Root).OfType<DistanceFieldPaintNode2D>().ToArray();
                            Assert.NotEmpty(fields);
                            Assert.Contains(fields, field => field.Child is SolidPaintNode2D { Color.B: 1 });
                            Assert.Contains(fields, field => field.Child is SolidPaintNode2D { Color.G: 1 });
                            if (reference is null)
                            {
                                reference = contract;
                            }
                            else
                            {
                                Assert.Equal(reference, contract);
                                using MapSpriteAtlasUse retainedUse = owner.BeginUse();
                                using var scene = new DrawingScene2D();
                                DrawingNodeId2D node = scene.Insert(scene.Root, 0, recorded);
                                scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                                using DrawingSceneReadLease2D borrow = scene.Borrow();
                                Assert.Equal(contract, await RecordCommandsAsync(device, null, borrow, dpi, spriteUse: retainedUse));
                            }
                        }
                    }
                }
            }
        }
    }
}
