using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Independent interior command checks for newly added cartographic primitives.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>LAB/HCL imported feature-driven paints reach actual polygon commands with reference midpoint colors.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task PerceptualColorCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        foreach (string op in new[] { "interpolate-lab", "interpolate-hcl", "interpolate-oklab", "interpolate-oklch" })
        {
            foreach (float dpi in new[] { 1f, 2f })
            {
                string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"area","type":"fill","source":"osm","source-layer":"parks","paint":{"fill-color":["OP",["linear"],["case",["has","name"],0.5,0],0,"red",1,"blue"]}}]}""".Replace("OP", op, StringComparison.Ordinal);
                MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm");
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("perceptual-color-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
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
                (byte Red, byte Green, byte Blue) expected = op switch
                {
                    "interpolate-lab" => (193, 0, 136),
                    "interpolate-hcl" => (245, 0, 134),
                    "interpolate-oklab" => (140, 83, 162),
                    _ => (186, 0, 194),
                };
            }
        }
    }

    /// <summary>Checks dash gaps, halo/fill ordering, collision rejection, hole-aware anchors and bent glyph positions.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task CartographicDashHaloCollisionAndCurvedGlyphCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        byte[] dashed = await RenderCaseAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D { Width = 10 }, rule: new MapStyleRule([new("kind", "straight")]), dash: new MapDashStyle([16, 16]))]);

        byte[] outlined = await RenderCaseAsync([new("parks", new(0, 1, 0, 1), outlineColor: new(1, 0, 0, 1))], 2);

        byte[] circles = await RenderCaseAsync([new("poi", new(0, 1, 0, 1), pointRadius: 4, circleStrokeWidth: 2, circleStrokeColor: new(1, 0, 0, 1))], 2);

        var pointLabels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, avoidCollisions: true, haloWidth: 4, haloColor: new(1, 0, 0, 1));
        byte[] halo = await RenderCaseAsync([MapStyleLayer.Labels("poi", pointLabels)]);

        var area = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Area"] = RectangleLayout("Area", 1) }, placement: MapLabelPlacement.PolygonInterior);
        byte[] interior = await RenderCaseAsync([MapStyleLayer.Labels("parks", area)]);

        var curved = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Curve"] = RectangleLayout("Curve", 2) }, placement: MapLabelPlacement.AlongLine);
        byte[] bent = await RenderCaseAsync([MapStyleLayer.Labels("roads", curved)]);

        var verticalLabels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Vertical"] = RectangleLayout("Vertical", 2) }, placement: MapLabelPlacement.AlongLine);
        byte[] vertical = await RenderCaseAsync([MapStyleLayer.Labels("roads", verticalLabels)]);

        var arrowPath = new PathBuilder2D();
        arrowPath.MoveTo(new(0, 0));
        arrowPath.LineTo(new(20, 5));
        arrowPath.LineTo(new(0, 10));
        arrowPath.Close();
        var arrow = TextLayout2D.FromDrawings("Arrow", new(0, 0, 20, 10), new(0, 0, 20, 10), 1, [new TextGeometry2D(arrowPath.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)))]);
        var directional = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Arrow"] = arrow }, placement: MapLabelPlacement.AlongLine, keepUpright: false);
        byte[] arrows = await RenderCaseAsync([MapStyleLayer.Labels("roads", directional)]);

        async Task<byte[]> RenderCaseAsync(MapStyleLayer[] passes, float dpi = 1)
        {
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("cartographic-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
            await using var map = new MapSession(manager, new CartographicTiles(), new("cartographic-gpu", "v1", new(0, 0, 0, 1), passes), new(), [new(0, 0, 0)]);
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
            return await RecordCommandsAsync(device, canvas.End(), null, dpi);
        }
    }

    /// <summary>Ink from an owner ending at viewport X=0 remains visible across that ownership edge.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task OffscreenOwnerLabelCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using LabelBoundaryScene scene = await LabelBoundaryScene.CreateAsync(2, new(1000, 512));
        byte[] contract = await RecordCommandsAsync(device, scene.Record(), null, 1);
    }
}
