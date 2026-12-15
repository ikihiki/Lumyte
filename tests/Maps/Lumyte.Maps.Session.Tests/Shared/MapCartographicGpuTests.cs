using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Independent interior pixel checks for newly added cartographic primitives.</summary>
public sealed partial class MapVisualTests
{
    private static TextLayout2D RectangleLayout(string text, int glyphs)
    {
        var drawings = new List<TextDrawing2D>();
        for (int index = 0; index < glyphs; index++)
        {
            float width = glyphs == 1 ? 20 : 12;
            var builder = new PathBuilder2D();
            builder.MoveTo(new(index * 24, 0));
            builder.LineTo(new((index * 24) + width, 0));
            builder.LineTo(new((index * 24) + width, 10));
            builder.LineTo(new(index * 24, 10));
            builder.Close();
            drawings.Add(new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1))));
        }

        float total = glyphs == 1 ? 20 : 36;
        return TextLayout2D.FromDrawings(text, new(0, 0, total, 10), new(0, 0, total, 10), 1, drawings);
    }

    private sealed class CartographicTiles() : MapTileSet("cartographic-gpu", "v1", "cartographic-gpu", 0, 0, "handmade analytic GPU fixture", new("cartographic-gpu"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new("cartographic-gpu/tile");
    }

    private sealed class CartographicStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var straight = new MapTileFeature(1, MapGeometryType.LineString, [new([new(0, 512), new(1024, 512)], false)], [new("kind", "straight")]);
            var curved = new MapTileFeature(2, MapGeometryType.LineString, [new([new(256, 544), new(512, 480), new(768, 544)], false)], [new("name", "Curve")]);
            var vertical = new MapTileFeature(5, MapGeometryType.LineString, [new([new(512, 256), new(512, 768)], false)], [new("name", "Vertical")]);
            var arrow = new MapTileFeature(6, MapGeometryType.LineString, [new([new(1024, 512), new(0, 512)], false)], [new("name", "Arrow")]);
            var area = new MapTileFeature(3, MapGeometryType.Polygon, [new([new(256, 384), new(768, 384), new(768, 640), new(256, 640)], false), new([new(448, 480), new(448, 544), new(576, 544), new(576, 480)], true)], [new("name", "Area")]);
            var points = new MapTileFeature(4, MapGeometryType.Point, [new([new(512, 512), new(520, 512)], false)], [new("name", "Point")]);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [straight, curved, vertical, arrow]), new("parks", 1024, [area]), new("poi", 1024, [points])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
