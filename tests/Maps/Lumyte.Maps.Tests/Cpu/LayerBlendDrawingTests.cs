using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Native isolated blends use a stable backdrop and independent alpha algebra at every style blend mode.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>All17 blend modes, overlapping translucent fill/line members and group opacity have independent linear-color oracles.</summary>
    /// <param name="line">Whether to render line geometry instead of polygons.</param>
    /// <param name="mode">The layer blend mode to compare with the independent oracle.</param>
    /// <returns>Independent blend selection, group opacity, primitive paint and painter-order checks.</returns>
    [Theory]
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
    public async Task WholeLayerBlendCommandsAsync(bool line, string mode)
    {
        MapTilePath a = line ? new([new(320, 512), new(576, 512)], false) : new([new(320, 320), new(576, 320), new(576, 448), new(320, 448)], false);
        MapTilePath b = line ? new([new(448, 512), new(704, 512)], false) : new([new(448, 320), new(704, 320), new(704, 448), new(448, 448)], false);
        MapGeometryType geometry = line ? MapGeometryType.LineString : MapGeometryType.Polygon;
        var content = new MapTileContent([new("roads", 1024, [new(1, geometry, [a], []), new(2, geometry, [b], [])])], "v1", 4096, 8192);
        MapStyleLayer layer = new MapStyleLayer("roads", new(1, 0, 0, 0.5f), line ? new StrokeStyle2D { Width = 16 } : null).WithLayerBlend(mode).WithLayerOpacity(MapStyleExpression.Parse("0.5"));
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.BackgroundPass(new(0, 0, 1, 1)), layer], content: content);
        var canvas = new Fake2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        canvas.FillRect(new(0, 0, 8, 8), new Lumyte.Mathematics.Colors.SRgba<float>(0, 1, 0, 1));
        DrawList2D draw = canvas.End();
        Assert.Equal(7, draw.ObservedCommands().Count);
        FillRectCommand2D initial = Assert.IsType<FillRectCommand2D>(draw.ObservedCommands()[0]);
        FillRectCommand2D background = Assert.IsType<FillRectCommand2D>(draw.ObservedCommands()[1]);
        Assert.Equal(new SRgba<float>(1, 1, 1, 1), Assert.IsType<SolidPaintNode2D>(initial.Paint.Root).Color);
        Assert.Equal(new SRgba<float>(0, 0, 1, 1), Assert.IsType<SolidPaintNode2D>(background.Paint.Root).Color);
        Fake2D.BeginLayer begin = Assert.IsType<Fake2D.BeginLayer>(draw.ObservedCommands()[2]);
        Assert.Equal(0.5f, begin.Opacity);
        CompositeMode2D expected = mode switch
        {
            "normal" => CompositeMode2D.SrcOver,
            "multiply" => CompositeMode2D.Multiply,
            "color" => CompositeMode2D.HslColor,
            "luminosity" => CompositeMode2D.HslLuminosity,
            "plus-lighter" => CompositeMode2D.Plus,
            "screen" => CompositeMode2D.Screen,
            "overlay" => CompositeMode2D.Overlay,
            "difference" => CompositeMode2D.Difference,
            "exclusion" => CompositeMode2D.Exclusion,
            "soft-light" => CompositeMode2D.SoftLight,
            "hard-light" => CompositeMode2D.HardLight,
            "darken" => CompositeMode2D.Darken,
            "lighten" => CompositeMode2D.Lighten,
            "color-dodge" => CompositeMode2D.ColorDodge,
            "color-burn" => CompositeMode2D.ColorBurn,
            "hue" => CompositeMode2D.HslHue,
            "saturation" => CompositeMode2D.HslSaturation,
            _ => throw new InvalidOperationException("Missing independent blend expectation."),
        };
        Assert.Equal(expected, begin.Mode);
        foreach (DrawingCommand2D member in draw.ObservedCommands().Skip(3).Take(2))
        {
            PaintGraph2D paint = line
                ? Assert.IsType<StrokePathCommand2D>(member).Paint
                : Assert.IsType<FillPathCommand2D>(member).Paint;
            Assert.Equal(new SRgba<float>(1, 0, 0, 0.5f), Assert.IsType<SolidPaintNode2D>(paint.Root).Color);
        }

        Assert.IsType<Fake2D.EndLayer>(draw.ObservedCommands()[5]);
        FillRectCommand2D overlay = Assert.IsType<FillRectCommand2D>(draw.ObservedCommands()[6]);
        Assert.Equal(new SRgba<float>(0, 1, 0, 1), Assert.IsType<SolidPaintNode2D>(overlay.Paint.Root).Color);
    }
}
