using System.Numerics;
using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Explicit prepared GeoJSON world content integrates with existing Session lifetime and recording.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Projected positions reach source-layer recording without normalizing or consuming source metrics.</summary>
    /// <returns>Actual adopted resource and recorded path assertions; no automatic GeoJSON style import.</returns>
    [Fact]
    public async Task PreparedGeoJsonRecordingAsync()
    {
        byte[] input = Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}""");
        MapTileContent content = GeoJsonLinePreparation.Parse(input, new("geojson-session"), "roads", "v1");
        MapLineMetrics metrics = content.Layers[0].Features[0].Paths[0].LineMetrics!;
        Array.Fill(input, (byte)0);
        await using Scene scene = await Scene.CreateAsync([new("roads", new(0, 0, 1, 1), new StrokeStyle2D { Width = 4 })], content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!;
        StrokePathCommand2D stroke = Assert.Single(commands.OfType<StrokePathCommand2D>());
        Assert.Equal(new Vector2[] { new(64, 128), new(128, 128), new(192, 128) }, stroke.Path.Segments.Select(segment => Vector2.Transform(segment.P0, stroke.State.Transform)));
        Assert.Equal(new double[] { 0, 0.5, 1 }, metrics.Progress);
        Assert.True(metrics.CoversCompleteComponent);
        Assert.Same(metrics, content.Layers[0].Features[0].Paths[0].LineMetrics);
    }
}
