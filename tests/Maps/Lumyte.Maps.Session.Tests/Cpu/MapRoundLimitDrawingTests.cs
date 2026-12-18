using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual adaptive round-join geometry through imported MapLibre styles.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Only eligible round joins become sharp, independent of the ordinary miter limit.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task RoundLimitCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (float limit in new[] { 0f, 1.05f, 2f })
            {
                string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"round\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"line-join\":\"round\",\"line-miter-limit\":1,\"line-round-limit\":[\"case\",[\"has\",\"name\"]," + limit.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0]},\"paint\":{\"line-width\":32,\"line-color\":\"#00ff00\",\"line-opacity\":0.5}}]}";
                MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm");
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("round-limit-gpu", new Source(), [new RoundLimitStage()], memory, new Runtime());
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
                byte[] contract = await RecordCommandsAsync(device, canvas.End(), null, dpi);
            }
        }
    }
}
