using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Native isolated blends use a stable backdrop and independent alpha algebra at every style blend mode.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>All17 blend modes, overlapping translucent fill/line members and group opacity have independent linear-color oracles.</summary>
    /// <param name="line">Whether to render line geometry instead of polygons.</param>
    /// <param name="mode">The layer blend mode to compare with the independent oracle.</param>
    /// <returns>Three native readbacks per mode/geometry case at DPI1/1.5/2 through the supported public drawing pipeline.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuTheory]
    [InlineData(false, "normal")]
    [InlineData(false, "multiply")]
    [InlineData(false, "color")]
    [InlineData(false, "luminosity")]
    [InlineData(false, "plus-lighter")]
    [InlineData(false, "screen")]
    [InlineData(false, "overlay")]
    [InlineData(false, "difference")]
    [InlineData(false, "exclusion")]
    [InlineData(false, "soft-light")]
    [InlineData(false, "hard-light")]
    [InlineData(false, "darken")]
    [InlineData(false, "lighten")]
    [InlineData(false, "color-dodge")]
    [InlineData(false, "color-burn")]
    [InlineData(false, "hue")]
    [InlineData(false, "saturation")]
    [InlineData(true, "normal")]
    [InlineData(true, "multiply")]
    [InlineData(true, "color")]
    [InlineData(true, "luminosity")]
    [InlineData(true, "plus-lighter")]
    [InlineData(true, "screen")]
    [InlineData(true, "overlay")]
    [InlineData(true, "difference")]
    [InlineData(true, "exclusion")]
    [InlineData(true, "soft-light")]
    [InlineData(true, "hard-light")]
    [InlineData(true, "darken")]
    [InlineData(true, "lighten")]
    [InlineData(true, "color-dodge")]
    [InlineData(true, "color-burn")]
    [InlineData(true, "hue")]
    [InlineData(true, "saturation")]
    public async Task WholeLayerBlendPixelsAsync(bool line, string mode)
    {
        using var device = VulkanDevice.Create();
        MapTilePath a = line ? new([new(320, 512), new(576, 512)], false) : new([new(320, 320), new(576, 320), new(576, 448), new(320, 448)], false);
        MapTilePath b = line ? new([new(448, 512), new(704, 512)], false) : new([new(448, 320), new(704, 320), new(704, 448), new(448, 448)], false);
        MapGeometryType geometry = line ? MapGeometryType.LineString : MapGeometryType.Polygon;
        var content = new MapTileContent([new("roads", 1024, [new(1, geometry, [a], []), new(2, geometry, [b], [])])], "v1", 4096, 8192);
        MapStyleLayer layer = new MapStyleLayer("roads", new(1, 0, 0, 0.5f), line ? new StrokeStyle2D { Width = 16 } : null).WithLayerBlend(mode).WithLayerOpacity(MapStyleExpression.Parse("0.5"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.BackgroundPass(new(0, 0, 1, 1)), layer], content: content);
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        canvas.FillRect(new(0, 0, 8, 8), new Lumyte.Mathematics.Colors.SRgba<float>(0, 1, 0, 1));
        RenderGraphDrawList2D draw = canvas.End();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            Vector4[] pixels = await RenderOpacityGroupAsync(device, draw, dpi);
            int width = (int)(256 * dpi);
            Vector4 At(int x, int y) => pixels[((int)(y * dpi) * width) + (int)(x * dpi)];
            int y = line ? 128 : 64;
            Near(At(64, y), Expected(mode, 0.25f));
            Near(At(128, y), Expected(mode, 0.375f));
            Near(At(192, y), Expected(mode, 0.25f));
            Near(At(240, 180), new(0, 0, 1, 1));
            Near(At(4, 4), new(0, 1, 0, 1));
        }

        static Vector4 Expected(string mode, float alpha)
        {
            if (mode == "plus-lighter")
            {
                return new(alpha, 0, 1, 1);
            }

            // Independent W3C red-over-blue blend results; opacity is applied only after member accumulation.
            Vector3 blend = mode switch
            {
                "normal" or "hard-light" => new(1, 0, 0),
                "multiply" or "darken" => Vector3.Zero,
                "screen" or "difference" or "exclusion" or "lighten" => new(1, 0, 1),
                "overlay" or "soft-light" or "color-dodge" or "color-burn" or "saturation" => new(0, 0, 1),
                "hue" or "color" => new(11f / 30, 0, 0),
                "luminosity" => new(19f / 89, 19f / 89, 1),
                _ => throw new InvalidOperationException("Missing independent blend oracle."),
            };
            return new((alpha * blend) + ((1 - alpha) * Vector3.UnitZ), 1);
        }

        static void Near(Vector4 actual, Vector4 expected)
        {
            Assert.InRange(Vector4.Distance(actual, expected), 0, 0.006f);
        }
    }
}
