using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Verifies sharing and isolation of tile-local label metadata across placement passes.</summary>
public sealed partial class MapTileLabelCatalogTests
{
    /// <summary>Shapes are shared inside a tile and each pass applies its own halo cost.</summary>
    [Fact]
    public void SharedLayoutsPreservePassCostsAndTileIdentity()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.Close();
        var outline = new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(0, 0, 0, 1)));
        var source = new MapTileLabelSource((_, name) => TextLayout2D.FromDrawings(name, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [outline]));
        var style = new MapStyle("recording", "shared", new(0, 0, 0, 1), [
            MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source)),
            MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source, haloWidth: 2)),
        ]);
        var point = new MapTileFeature(null, MapGeometryType.Point, [new([new(128, 128)], false)], [new("name", "Town")]);
        var tile = new MapTileContent([new("poi", 4096, [point])], "v1", 0, 0);
        MapStyle first = style.PrepareTile(tile, default);
        MapStyle second = style.PrepareTile(tile, default);
        Assert.True(first.Layers[0].Label!.TryGet(point, out TextLayout2D? layout, out long plain));
        Assert.True(first.Layers[1].Label!.TryGet(point, out TextLayout2D? same, out long outlined));
        Assert.Same(layout, same);
        Assert.Equal(2048 + 1056 + (outline.Path.Segments.Count * 192L), plain);
        Assert.Equal(2048 + ((plain - 2048) * 2), outlined);
        Assert.True(first.Layers[1].Label!.ContainsLayout(layout!));
        Assert.False(second.Layers[0].Label!.ContainsLayout(layout!));
        Assert.False(style.Layers[0].Label!.TryGet(point, out _, out _));
    }

    /// <summary>A point pass must not bypass the line pass's validation of a shared layout.</summary>
    [Fact]
    public void SharedLayoutsValidateEveryPlacement()
    {
        var source = new MapTileLabelSource((_, name) => TextLayout2D.FromDrawings(name, default, default, 2, []));
        var style = new MapStyle("recording", "shared", new(0, 0, 0, 1), [
            MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source)),
            MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source, placement: MapLabelPlacement.AlongLine)),
        ]);
        var point = new MapTileFeature(null, MapGeometryType.Point, [], [new("name", "A")]);
        var tile = new MapTileContent([new("poi", 4096, [point])], "v1", 0, 0);
        Assert.Throws<ArgumentException>(() => style.PrepareTile(tile, default));
    }
}
