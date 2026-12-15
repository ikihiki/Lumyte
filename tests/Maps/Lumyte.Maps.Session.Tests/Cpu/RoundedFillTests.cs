using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Ground-meter corner geometry and strict pre-record style validation.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Equatorial meters, latitude scale, zoom and tile identity are not screen-pixel aliases.</summary>
    [Fact]
    public void RoundedFillMercatorScale()
    {
        double meters = 40075016.68557849 / 512;
        Assert.Equal(1, RoundedDistance(meters, 512, 0.5), 10);
        Assert.Equal(2, RoundedDistance(meters, 1024, 0.5), 10);
        Assert.Equal(2, RoundedDistance(meters, 512, (1 - (Math.Acosh(2) / Math.PI)) / 2), 10);
        Assert.Equal(RoundedDistance(meters, 512, 0), RoundedDistance(meters, 512, -1));
        var first = new PathBuilder2D();
        var child = new PathBuilder2D();
        AppendRounded(first, new([new(100, 400), new(200, 400), new(200, 500), new(100, 500)], false), 1024, new(0, 0, 0), 0, 0, 512, meters);
        AppendRounded(child, new([new(200, 800), new(400, 800), new(400, 1000), new(200, 1000)], false), 1024, new(1, 0, 0), 0, 0, 512, meters);
        Assert.Equal(first.Build().Segments, child.Build().Segments);
    }

    /// <summary>Duplicate vertices, winding and extreme distances remain finite and edge-bounded.</summary>
    [Fact]
    public void RoundedFillNormalizedContours()
    {
        var builder = new PathBuilder2D();
        AppendRounded(builder, new([new(0, 0), new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(0, 0)], false), 512, new(0, 0, 0), 0, 0, 512, 40075017);
        Path2D result = builder.Build();
        Assert.Equal(9, result.Segments.Count);
        Assert.Equal(new Vector2(0, 5), result.Segments[0].P0);
        Assert.Equal(4, result.Segments.Count(segment => segment.Verb == PathVerb2D.Quadratic));
        Assert.All(result.Segments, segment => Assert.True(float.IsFinite(segment.P0.X) && float.IsFinite(segment.P0.Y)));
    }

    /// <summary>Camera rounding survives dynamic paint resolution and zero preserves original straight geometry.</summary>
    /// <param name="zoom">Camera zoom.</param>
    /// <returns>Captured style-generated paths.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task RoundedFillRecordingAsync(int zoom)
    {
        string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"fill","type":"fill","source":"osm","source-layer":"parks","paint":{"fill-rounded-corner-distance":["step",["zoom"],0,1,100000],"fill-color":["case",["has","name"],"green","red"],"fill-outline-color":"blue"}}]}""";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "v1", "osm");
        Assert.Equal(zoom == 0 ? 0 : 100000, style.Layers[0].ResolveFillRoundedCornerDistance(zoom));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        scene.Map.SetCamera(new(0, 0, zoom));
        var canvas = new Canvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!;
        Assert.NotEmpty(commands.OfType<FillPathCommand2D>());
        foreach (FillPathCommand2D command in commands.OfType<FillPathCommand2D>())
        {
            Assert.Equal(zoom != 0, command.Path.Segments.Any(segment => segment.Verb == PathVerb2D.Quadratic));
        }
    }

    /// <summary>Bad camera results fail atomically even when the source layer is absent.</summary>
    /// <param name="value">Strict invalid numeric result.</param>
    /// <returns>No canvas mutation.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("\"1\"")]
    [InlineData("-1")]
    [InlineData("40075018")]
    public async Task RoundedFillInvalidResultAsync(string value)
    {
        MapStyleLayer layer = new MapStyleLayer("absent", new(0, 1, 0, 1)).WithFillRoundedCornerDistance(MapStyleExpression.Parse("[\"literal\"," + value + "]"));
        await using Scene scene = await Scene.CreateAsync([layer]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Rounded generation reserves more than straight paths before drawing and rejects feature-dependent policies.</summary>
    /// <returns>Strict configuration and recording capacity checks.</returns>
    [Fact]
    public async Task RoundedFillBudgetAndPolicyAsync()
    {
        var basis = new MapStyleLayer("parks", new(0, 1, 0, 1));
        Assert.Throws<NotSupportedException>(() => basis.WithFillRoundedCornerDistance(MapStyleExpression.Parse("[\"get\",\"distance\"]")));
        Assert.Throws<ArgumentOutOfRangeException>(() => basis.WithFillRoundedCornerDistance(double.NaN));
        Assert.Throws<NotSupportedException>(() => new MapStyleLayer("poi", default, pointRadius: 2).WithFillRoundedCornerDistance(2));
        Assert.Equal(0, basis.FillRoundedCornerDistance);
        await using Scene scene = await Scene.CreateAsync([basis.WithFillRoundedCornerDistance(100)], new() { MaxRecordingCpuBytes = 8192 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    private static double RoundedDistance(double meters, double world, double y) =>
        (double)typeof(MapStyleLayer).Assembly.GetType("Lumyte.Maps.MapRoundedFill")!.GetMethod("LogicalDistance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, [meters, world, y])!;

    private static void AppendRounded(PathBuilder2D builder, MapTilePath path, uint extent, MapTileId tile, double left, double top, double world, double meters) =>
        typeof(MapStyleLayer).Assembly.GetType("Lumyte.Maps.MapRoundedFill")!.GetMethod("Append", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, [builder, path, extent, tile, left, top, world, meters]);
}
