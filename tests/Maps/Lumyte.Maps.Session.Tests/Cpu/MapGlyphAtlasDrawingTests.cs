using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Decoded PBF alpha bytes reach existing native SDF rendering under actual consuming submission pins.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Two packed glyph fields preserve source rectangles, tint, independent halo alpha and retained replay.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task PreparedGlyphAtlasCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        MapLibreGlyphRange range = GlyphAtlasRange();
        var encoding = new MapSpriteSdfEncoding(8, 0.75f, 2);
        var atlas = MapLibreGlyphAtlas.Prepare([range], 40, 20, encoding);
        await using MapSpriteAtlasOwner owner = await UploadGlyphAtlasAsync(device, atlas);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool halo in new[] { false, true })
            {
                using MapSpriteAtlasUse use = owner.BeginUse();
                string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"glyphs\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":[\"get\",\"glyph\"],\"icon-size\":3},\"paint\":{\"icon-color\":\"green\",\"icon-opacity\":0.5" + (halo ? ",\"icon-halo-color\":\"blue\",\"icon-halo-width\":3" : string.Empty) + "}}]}";
                json = json.Replace("\"green\"", "\"#00ff00\"", StringComparison.Ordinal);
                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("glyph-atlas-gpu", new Source(), [new GlyphAtlasStage()], memory, new Runtime());
                await using var map = new MapSession(manager, new CartographicTiles(), style, new(), [new(0, 0, 0)]);
                map.SetViewport(new(512, 128));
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
