using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Line edge softness follows strict paint expressions and recording capacity.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Literal, camera, feature and legacy paint policies reach immutable stroke commands.</summary>
    /// <param name="blur">Distance expression or literal.</param>
    /// <param name="expected">Resolved softness.</param>
    /// <returns>Recorded line style.</returns>
    [Theory]
    [InlineData("4", 4)]
    [InlineData("[\"literal\",3]", 3)]
    [InlineData("[\"step\",[\"zoom\"],2,1,4]", 2)]
    [InlineData("[\"case\",[\"has\",\"name\"],5,6]", 5)]
    [InlineData("{\"stops\":[[0,2],[1,6]]}", 2)]
    public async Task LineBlurRecordingAsync(string blur, float expected)
    {
        MapStyle style = BlurStyle(blur);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!;
        StrokePathCommand2D[] strokes = commands.OfType<StrokePathCommand2D>().ToArray();
        Assert.NotEmpty(strokes);
        Assert.All(strokes, command => Assert.Equal(expected, command.Style.EdgeSoftness));
    }

    /// <summary>Invalid evaluated values reject before background/canvas mutation.</summary>
    /// <param name="value">Invalid distance.</param>
    /// <returns>Atomic validation failure.</returns>
    [Theory]
    [InlineData("-1")]
    [InlineData("65")]
    [InlineData("\"4\"")]
    [InlineData("true")]
    [InlineData("null")]
    public async Task LineBlurInvalidAsync(string value)
    {
        MapStyle style = BlurStyle("[\"literal\"," + value + "]");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        if (value is "-1" or "65")
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => scene.Map.Record(canvas));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        }

        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Generated coverage masks are charged before recording.</summary>
    /// <returns>No partial background under a tight reservation.</returns>
    [Fact]
    public async Task LineBlurBudgetAsync()
    {
        MapStyle style = BlurStyle("4");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxRecordingCpuBytes = 8192 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    private static MapStyle BlurStyle(string blur) => MapLibreStyle.Parse(
        "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"line\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-width\":16,\"line-color\":[\"case\",[\"has\",\"name\"],\"white\",\"red\"],\"line-blur\":" + blur + "}}]}", "schema", "v1", "osm");
}
