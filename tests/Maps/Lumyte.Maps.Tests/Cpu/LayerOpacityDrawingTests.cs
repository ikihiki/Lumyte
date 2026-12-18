using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual offscreen layer alpha keeps overlapping features distinct from per-feature paint opacity.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Opaque/translucent overlapping fill and line features composite group alpha once at three physical DPI scales.</summary>
    /// <returns>Independent group opacity, primitive paint and painter-order assertions.</returns>
    [Fact]
    public async Task WholeLayerOpacityCommandsAsync()
    {
        foreach (bool line in new[] { false, true })
        {
            foreach (float alpha in new[] { 1f, 0.5f })
            {
                MapTilePath a = line ? new([new(320, 512), new(576, 512)], false) : new([new(320, 320), new(576, 320), new(576, 448), new(320, 448)], false);
                MapTilePath b = line ? new([new(448, 512), new(704, 512)], false) : new([new(448, 320), new(704, 320), new(704, 448), new(448, 448)], false);
                MapGeometryType geometry = line ? MapGeometryType.LineString : MapGeometryType.Polygon;
                var content = new MapTileContent([new("roads", 1024, [new(1, geometry, [a], []), new(2, geometry, [b], [])])], "v1", 4096, 8192);
                MapStyleLayer layer = new MapStyleLayer("roads", new(0, 0, 1, alpha), line ? new StrokeStyle2D { Width = 16 } : null).WithLayerOpacity(MapStyleExpression.Parse("0.5"));
                await using Scene scene = await Scene.CreateAsync([MapStyleLayer.BackgroundPass(new(0, 0, 0, 1)), layer], content: content);
                var canvas = new Fake2D();
                canvas.Begin();
                scene.Map.Record(canvas);
                canvas.FillRect(new(0, 0, 8, 8), new Lumyte.Mathematics.Colors.SRgba<float>(0, 1, 0, 1));
                DrawList2D draw = canvas.End();
                Assert.Equal(7, draw.ObservedCommands().Count);
                FillRectCommand2D initial = Assert.IsType<FillRectCommand2D>(draw.ObservedCommands()[0]);
                FillRectCommand2D background = Assert.IsType<FillRectCommand2D>(draw.ObservedCommands()[1]);
                Assert.Equal(new SRgba<float>(1, 1, 1, 1), Assert.IsType<SolidPaintNode2D>(initial.Paint.Root).Color);
                Assert.Equal(new SRgba<float>(0, 0, 0, 1), Assert.IsType<SolidPaintNode2D>(background.Paint.Root).Color);
                Fake2D.BeginLayer begin = Assert.IsType<Fake2D.BeginLayer>(draw.ObservedCommands()[2]);
                Assert.Equal(0.5f, begin.Opacity);
                Assert.Equal(CompositeMode2D.SrcOver, begin.Mode);
                Assert.IsType<Fake2D.EndLayer>(draw.ObservedCommands()[5]);
                foreach (DrawingCommand2D member in draw.ObservedCommands().Skip(3).Take(2))
                {
                    PaintGraph2D paint = line
                        ? Assert.IsType<StrokePathCommand2D>(member).Paint
                        : Assert.IsType<FillPathCommand2D>(member).Paint;
                    Assert.Equal(new SRgba<float>(0, 0, 1, alpha), Assert.IsType<SolidPaintNode2D>(paint.Root).Color);
                }

                FillRectCommand2D overlay = Assert.IsType<FillRectCommand2D>(draw.ObservedCommands()[6]);
                Assert.Equal(new SRgba<float>(0, 1, 0, 1), Assert.IsType<SolidPaintNode2D>(overlay.Paint.Root).Color);
                Assert.Equal(begin.State.Transform, overlay.State.Transform);
            }
        }
    }
}
