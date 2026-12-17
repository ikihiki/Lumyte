using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual normalized inward circle fades compared with independently sampled smoothstep coverage.</summary>
public sealed partial class MapVisualTests
{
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
