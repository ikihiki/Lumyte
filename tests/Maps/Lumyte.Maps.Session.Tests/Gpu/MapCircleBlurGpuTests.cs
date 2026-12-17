using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual normalized inward circle fades compared with independently sampled smoothstep coverage.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Multiple centers, opacity and blur0.5/1/2 survive both DPI scales without offscreen filters.</summary>
    /// <returns>Interior, fade and outside pixel comparisons against ideal smoothstep.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CircleBlurPixelsAsync()
    {
        using var device = VulkanDevice.Create();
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

                    var canvas = new Canvas2D();
                    canvas.Begin();
                    map.Record(canvas);
                    byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi);
                    foreach (int center in new[] { 128, 384 })
                    {
                        foreach (int distance in new[] { 0, 8, 16, 23, 24, 26, 30, 36 })
                        {
                            int x = center + distance;
                            (byte red, byte green) = IdealCircleColor(blur, dpi, center, x, 64, strokeWidth);
                            Pixel(pixels, dpi, x, 64, red, green, 0);
                        }

                        (byte boundaryRed, byte boundaryGreen) = IdealCircleColor(blur, dpi, center, center + 23, 69, strokeWidth);
                        Pixel(pixels, dpi, center + 23, 69, boundaryRed, boundaryGreen, 0);
                    }
                }
            }
        }
    }

    private static (byte Red, byte Green) IdealCircleColor(float blur, float dpi, int center, int x, int y, int strokeWidth)
    {
        double red = 0;
        double green = 0;
        for (int sy = 0; sy < 4; sy++)
        {
            for (int sx = 0; sx < 4; sx++)
            {
                double px = x + ((sx + 0.5) / (4 * dpi));
                double py = y + ((sy + 0.5) / (4 * dpi));
                double radius = Math.Sqrt(((px - center) * (px - center)) + ((py - 64) * (py - 64))) / 32;
                double amount = Math.Clamp((radius - (1 - blur)) / blur, 0, 1);
                double fade = 1 - (amount * amount * (3 - (2 * amount)));
                if (strokeWidth > 0 && radius >= (32 - strokeWidth) / 32d)
                {
                    red += fade * 0.5;
                }
                else
                {
                    green += fade * 0.75;
                }
            }
        }

        return (EncodeCircleChannel(red / 16), EncodeCircleChannel(green / 16));
    }

    private static byte EncodeCircleChannel(double value)
    {
        double encoded = value <= 0.0031308 ? 12.92 * value : (1.055 * Math.Pow(value, 1 / 2.4)) - 0.055;
        return (byte)Math.Clamp(Math.Round(encoded * 255), 0, 255);
    }

    private sealed class CircleBlurStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var points = new MapTileFeature(1, MapGeometryType.Point, [new([new(256, 512), new(768, 512)], false)], [new("name", "dots")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [points])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
