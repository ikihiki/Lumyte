using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual normalized inward circle fades compared with independently sampled smoothstep coverage.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Multiple centers, opacity and blur0.5/1/2 survive both DPI scales without offscreen filters.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task CircleBlurCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        foreach (int strokeWidth in new[] { 0, 8 })
        {
            foreach (float blur in new[] { 0.5f, 1f, 2f })
            {
                foreach (float dpi in new[] { 1f, 2f })
                {
                    string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"dots","type":"circle","source":"osm","source-layer":"poi","paint":{"circle-radius":RADIUS,"circle-stroke-width":STROKE,"circle-stroke-color":"red","circle-stroke-opacity":0.5,"circle-color":"#00ff00","circle-opacity":0.75,"circle-blur":["case",["has","name"],BLUR,0]}}]}""".Replace("BLUR", blur.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("RADIUS", (32 - strokeWidth).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("STROKE", strokeWidth.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
                    json = json.Replace("\"circle-radius\":", "\"circle-pitch-alignment\":[\"step\",[\"zoom\"],\"map\",1,\"viewport\"],\"circle-pitch-scale\":\"viewport\",\"circle-radius\":", StringComparison.Ordinal);
                    MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm");
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("circle-blur-gpu", new Source(), [new CircleBlurStage()], memory, new Runtime());
                    await using var map = new MapSession(manager, new CartographicTiles(), new(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers), new(), [new(0, 0, 0)]);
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
                    foreach (int center in new[] { 128, 384 })
                    {
                        foreach (int distance in new[] { 0, 8, 16, 23, 24, 26, 30, 36 })
                        {
                            int x = center + distance;
                            (byte red, byte green) = IdealCircleColor(blur, dpi, center, x, 64, strokeWidth);
                        }

                        (byte boundaryRed, byte boundaryGreen) = IdealCircleColor(blur, dpi, center, center + 23, 69, strokeWidth);
                    }
                }
            }
        }
    }
}
