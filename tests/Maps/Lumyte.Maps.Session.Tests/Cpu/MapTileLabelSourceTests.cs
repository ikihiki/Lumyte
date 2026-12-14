using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Verifies that deferred label passes are resolved within each drawing tile.</summary>
public sealed partial class MapTileLabelSourceTests
{
    /// <summary>Each tile shares shapes between placement passes, with its own bounded name set.</summary>
    /// <returns>The drawing and shaping assertions.</returns>
    [Fact]
    public async Task ShapeOnlyRequestedLayerNamesOncePerTileAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device, new() { MaxCellSize = 32 });
        var calls = new List<(string Layer, string Name)>();
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.Close();
        var geometry = new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(0, 0, 0, 1)));
        var source = new MapTileLabelSource(
            (layer, name) =>
            {
                calls.Add((layer, name));
                return TextLayout2D.FromDrawings(name, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [geometry]);
            },
            attributeName: "title",
            maxNames: 2,
            maxNameLength: 3);
        var style = new MapStyle("recording", "tile-labels", new(0, 0, 0, 1), [
            MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source)),
            MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source, placement: MapLabelPlacement.LineCenter)),
            MapStyleLayer.Labels("water", MapLabelStyle.ForTile(source)),
        ]);

        static MapTileFeature Point(string name, int x = 2048) => new(null, MapGeometryType.Point, [new([new(x, 2048)], false)], [new("name", "x"), new("title", name)]);

        var first = new MapTileContent(
            [
                new("unused", 4096, [Point("A")]),
                new("poi", 4096, [Point("long"), Point(" "), Point("A\nB"), Point("B"), Point("B", 1024)]),
                new("water", 4096, [Point("B", 3072), Point("C")]),
            ],
            "first",
            0,
            0);
        var second = new MapTileContent([new("poi", 4096, [Point("C")])], "second", 0, 0);
        Assert.Empty(calls);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        (DrawingScene2D scene, int count) = await MapSession.PrepareDrawingTileAsync(new(8, 201, 112), first, style, 8, 1, text, deadline.Token);
        using (scene)
        {
            Assert.Equal(3, count);
            Assert.Equal([("poi", "B"), ("water", "B")], calls);
        }

        (DrawingScene2D other, int next) = await MapSession.PrepareDrawingTileAsync(new(8, 202, 112), second, style, 8, 1, text, deadline.Token);
        using (other)
        {
            Assert.Equal(1, next);
            Assert.Equal([("poi", "B"), ("water", "B"), ("poi", "C")], calls);
        }
    }

    /// <summary>Cancellation interrupts name shaping before the next feature.</summary>
    /// <returns>The cancellation assertions.</returns>
    [Fact]
    public async Task CancellationStopsDeferredShapingAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        using var cancellation = new CancellationTokenSource();
        int calls = 0;
        var source = new MapTileLabelSource((_, name) =>
        {
            calls++;
            cancellation.Cancel();
            return TextLayout2D.FromDrawings(name, default, default, 1, []);
        });
        var style = new MapStyle("recording", "cancel", new(0, 0, 0, 1), [MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source))]);
        var tile = new MapTileContent([new("poi", 4096, [new(null, MapGeometryType.Point, [], [new("name", "A")]), new(null, MapGeometryType.Point, [], [new("name", "B")])])], "names", 0, 0);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await MapSession.PrepareDrawingTileAsync(new(8, 201, 112), tile, style, 8, 1, text, cancellation.Token));
        Assert.Equal(1, calls);
    }
}
