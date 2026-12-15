using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared-source gradient recording rejects ambiguous data atomically and preserves dynamic style state.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Only the explicit prepared GeoJSON entry point permits gradient syntax.</summary>
    [Fact]
    public void GradientImporterScope()
    {
        string json = GradientDocument();
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(json, "schema", "v1", "osm"));
        MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(json, "v1", "osm");
        Assert.Equal(MapLineMetrics.PreparedGeoJsonSchemaId, style.SchemaId);
        Assert.NotNull(style.Layers[0].LineGradient);
        foreach (string extra in new[] { ",\"line-dasharray\":[1,1]" })
        {
            Assert.Throws<NotSupportedException>(() => MapLibreStyle.ParsePreparedGeoJsonLineMetrics(GradientDocument(extra), "v1", "osm"));
        }
    }

    /// <summary>Explicit metrics, not local geometry distance, reach the cached gradient through dynamic width/opacity.</summary>
    /// <returns>Recorded native source fraction and opacity assertions.</returns>
    /// <param name="color">An ignored literal or an expression referencing a missing property.</param>
    [Theory]
    [InlineData("\"#00000000\"")]
    [InlineData("""["get","missing"]""")]
    public async Task GradientDynamicRecordingAsync(string color)
    {
        string json = GradientDocument().Replace("\"#00000000\"", color, StringComparison.Ordinal);
        MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(json, "v1", "osm");
        MapTileContent content = GradientContent(new([0.2, 0.7, 0.8], 1));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!;
        StrokePathCommand2D stroke = Assert.Single(commands.OfType<StrokePathCommand2D>());
        Assert.Equal(8, stroke.Style.Width);
        OpacityPaintNode2D opacity = Assert.IsType<OpacityPaintNode2D>(stroke.Paint.Root);
        Assert.Equal(0.5f, opacity.Opacity);
        PolylinePaintNode2D gradient = Assert.IsType<PolylinePaintNode2D>(opacity.Child);
        Assert.Equal(new double[] { 0.2, 0.7, 0.8 }, gradient.SourceProgress);
        Assert.Equal(65, gradient.Stops.Count);
    }

    /// <summary>Missing/misaligned/float-collapsed metrics and invalid opacity fail before background writes.</summary>
    /// <param name="mode">Invalid source contract.</param>
    /// <returns>An empty command list on rejection, even after an earlier valid feature.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task GradientAtomicRejectionAsync(int mode)
    {
        MapLineMetrics? metrics = mode switch
        {
            0 => null,
            1 => new([0, 1], 1),
            2 => new([0.5, 0.5000000001, 0.8], 1),
            _ => new([0, 0.5, 1], 1),
        };
        MapTileContent invalid = GradientContent(metrics);
        MapTileFeature valid = GradientContent(new([0, 0.5, 1], 1)).Layers[0].Features[0];
        MapTileLayer layer = invalid.Layers[0] with { Features = [valid, invalid.Layers[0].Features[0]] };
        MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(GradientDocument(opacity: mode == 3 ? "[\"literal\",null]" : null), "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: invalid with { Layers = [layer] });
        var canvas = new Canvas2D();
        canvas.Begin();
        Exception? error = Xunit.Record.Exception(() => scene.Map.Record(canvas));
        Assert.True(error is InvalidOperationException or ArgumentException);
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Extra native metric/color preparation is reserved before any gradient geometry allocation.</summary>
    /// <returns>Strict recording budget rejection without partial background.</returns>
    [Fact]
    public async Task GradientRecordingBudgetAsync()
    {
        MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(GradientDocument(), "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxRecordingCpuBytes = 8192 }, content: GradientContent(new([0, 0.5, 1], 1)));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    private static MapTileContent GradientContent(MapLineMetrics? metrics) =>
        new([new("roads", 1024, [new(1, MapGeometryType.LineString, [new([new(256, 512), new(512, 512), new(768, 512)], false) { LineMetrics = metrics }], [new("name", "Road")])])], "v1", 65536, 65536);

    private static string GradientDocument(string extra = "", string? opacity = null) =>
        "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"road\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-gradient\":[\"interpolate\",[\"linear\"],[\"line-progress\"],0,\"red\",1,\"blue\"],\"line-color\":\"#00000000\",\"line-width\":[\"case\",[\"has\",\"name\"],8,4],\"line-opacity\":" + (opacity ?? "[\"case\",[\"has\",\"name\"],0.5,1]") + extra + "}}]}";
}
