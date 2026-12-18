using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Distinct color/signed-distance views share one pinned prepared namespace catalog.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Color commands stay untinted, selected fields use tint, and color patterns ignore unselected fields.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task AvailableMixedSpriteCatalogCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using MapSpriteAtlasOwner color = await PrepareMixedAtlasAsync(device, false);
        await using MapSpriteAtlasOwner field = await PrepareMixedAtlasAsync(device, true);
        Assert.Throws<ArgumentException>(() => MapSpriteCatalogUse.AcquireUnqualified([color, color]));
        Assert.Throws<InvalidOperationException>(() => MapSpriteCatalogUse.AcquireUnqualified([color, field], maxEntries: 1));
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (int profile in new[] { 0, 1, 2, 3 })
            {
                using var use = MapSpriteCatalogUse.AcquireUnqualified([color, field]);
                bool pattern = profile == 1;
                string json = pattern
                    ? "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pattern\",\"type\":\"background\",\"paint\":{\"background-pattern\":\"icon\",\"background-opacity\":0.5}}]}"
                    : "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"mixed\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":[\"coalesce\",[\"image\",\"missing\"],[\"image\",[\"get\",\"kind\"]]],\"icon-size\":4},\"paint\":{\"icon-color\":\"#00ff00\",\"icon-opacity\":0.5}}]}";
                if (profile >= 2)
                {
                    json = json.Replace("\"icon-opacity\":0.5", "\"icon-opacity\":0.5,\"icon-halo-color\":\"blue\",\"icon-halo-width\":4" + (profile == 3 ? ",\"icon-halo-blur\":2" : string.Empty), StringComparison.Ordinal);
                }

                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("mixed-atlas-gpu", new Source(), [new MixedSpriteStage()], memory, new Runtime());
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
                DrawList2D draw = canvas.End();
                byte[] contract = await RecordCommandsAsync(device, draw, null, dpi, spriteCatalogUse: use);

                using var retained = new DrawingScene2D();
                retained.Insert(retained.Root, 0, draw);
                using DrawingSceneReadLease2D borrow = retained.Borrow();
                using var consuming = MapSpriteCatalogUse.AcquireUnqualified([color, field]);
                Assert.Equal(contract, await RecordCommandsAsync(device, null, borrow, dpi, spriteCatalogUse: consuming));
            }
        }
    }
}
