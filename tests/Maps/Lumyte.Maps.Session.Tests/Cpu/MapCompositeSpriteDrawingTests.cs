using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Composite source namespaces share borrowed color/SDF atlases through one consuming submission.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Source painter order, mixed sprite profiles and original-id fitted text survive composition.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task CompositePreparedSpriteCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using MapSpriteAtlasOwner color = await PrepareMixedAtlasAsync(device, false);
        await using MapSpriteAtlasOwner field = await PrepareMixedAtlasAsync(device, true);
        var composition = new MapLibreSourceComposition(["a", "ab"]);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool reverse in new[] { false, true })
            {
                using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["color"] = color, ["sdf"] = field });
                const string Bitmap = "{\"id\":\"bitmap\",\"type\":\"symbol\",\"source\":\"a\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"color:icon\",\"icon-size\":16,\"icon-allow-overlap\":true}}";
                const string Field = "{\"id\":\"field\",\"type\":\"symbol\",\"source\":\"ab\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"sdf:mask\",\"icon-size\":4,\"icon-allow-overlap\":true},\"paint\":{\"icon-color\":\"#00ff00\",\"icon-opacity\":0.5}}";
                const string Pair = "{\"id\":\"combo\",\"type\":\"symbol\",\"source\":\"ab\",\"source-layer\":\"labels\",\"layout\":{\"icon-image\":\"color:icon\",\"icon-text-fit\":\"both\",\"icon-allow-overlap\":true,\"text-font\":[\"Test Font\"],\"text-field\":\"T\",\"text-allow-overlap\":true},\"paint\":{\"text-color\":\"blue\",\"text-opacity\":0.5}}";
                string json = "{\"version\":8,\"sources\":{\"a\":{\"type\":\"vector\"},\"ab\":{\"type\":\"vector\"}},\"layers\":[" + (reverse ? Field + "," + Bitmap : Bitmap + "," + Field) + "," + Pair + "]}";
                var texts = new Dictionary<string, MapLibreTextCatalog> { ["combo"] = new(new Dictionary<string, TextLayout2D> { ["T"] = RectangleLayout("T", 1) }, ["Test Font"]) };
                MapStyle imported = composition.ParseStyleWithRasterIcons(json, "cartographic-gpu", "v1", use.Sprites, texts);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("composite-sprite-gpu", new Source(), [new CompositeSpriteStage(composition)], memory, new Runtime());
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
                byte[] contract = await RecordCommandsAsync(device, canvas.End(), null, dpi, spriteCatalogUse: use);
            }
        }
    }
}
