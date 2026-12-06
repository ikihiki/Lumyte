using System.Reflection;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Whole-layer alpha is recorded as one isolated pass, not multiplied into overlapping feature paints.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Fill/line importer and dynamic paint retain independent camera group alpha, one begin/end pair and primitive opacity.</summary>
    /// <param name="type">Geometry pass type.</param>
    /// <returns>Actual Session recording and plain-canvas atomic rejection.</returns>
    [Theory]
    [InlineData("fill")]
    [InlineData("line")]
    public async Task WholeLayerRecordingAsync(string type)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"layer\",\"type\":\"" + type + "\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"" + type + "-color\":[\"case\",[\"has\",\"name\"],\"blue\",\"red\"],\"" + type + "-opacity\":0.5,\"" + type + "-layer-opacity\":[\"step\",[\"zoom\"],0.25,1,1]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "schema", "v1", "osm");
        Assert.Equal(0.25f, style.Layers[0].ResolveLayerOpacity(0));
        Assert.Equal(1, style.Layers[0].ResolveLayerOpacity(1));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var plain = new Canvas2D();
        plain.Begin();
        Assert.Throws<NotSupportedException>(() => scene.Map.Record(plain));
        Assert.Equal(0, plain.End().Count);
        var graph = new RenderGraphCanvas2D();
        graph.Begin();
        scene.Map.Record(graph);
        DrawingCommand2D[] commands = LayerCommands(graph.End());
        Assert.Single(commands, command => command.GetType().Name == "BeginLayerCommand2D");
        Assert.Single(commands, command => command.GetType().Name == "EndLayerCommand2D");
    }

    /// <summary>Invalid camera values and insufficient group logical budgets reject before any canvas write.</summary>
    /// <param name="value">Invalid result, or a valid group tested against a too-small pixel allowance.</param>
    /// <returns>Empty layered recording.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("-0.1")]
    [InlineData("1.1")]
    [InlineData("true")]
    [InlineData("0.5")]
    public async Task WholeLayerAtomicAsync(string value)
    {
        MapStyleLayer layer = new MapStyleLayer("roads", new(0, 0, 1, 1), new()).WithLayerOpacity(MapStyleExpression.Parse(value));
        await using Scene scene = await Scene.CreateAsync([layer], new() { MaxOpacityLayerLogicalPixels = 65535 });
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Empty(LayerCommands(canvas.End()));
    }

    /// <summary>Group policy clones are immutable, feature dependence/symbols reject, and separate layers cannot exceed count limits.</summary>
    /// <returns>Immutable state and whole-record failure checks.</returns>
    [Fact]
    public async Task WholeLayerPoliciesAsync()
    {
        var original = new MapStyleLayer("roads", new(0, 0, 1, 1), new());
        MapStyleLayer group = original.WithLayerOpacity(MapStyleExpression.Parse("0.5"));
        Assert.Equal(1, original.ResolveLayerOpacity(0));
        Assert.Equal(0.5f, group.ResolveLayerOpacity(0));
        Assert.Throws<NotSupportedException>(() => original.WithLayerOpacity(MapStyleExpression.Parse("[\"get\",\"alpha\"]")));
        Assert.Throws<ArgumentOutOfRangeException>(() => group.ResolveLayerOpacity(double.NaN));
        await using Scene scene = await Scene.CreateAsync([group, group], new() { MaxOpacityLayers = 1 });
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Empty(LayerCommands(canvas.End()));
    }

    private static DrawingCommand2D[] LayerCommands(RenderGraphDrawList2D recording)
    {
        var list = (DrawList2D)typeof(RenderGraphDrawList2D).GetProperty("Commands", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(recording)!;
        return ((IReadOnlyList<DrawingCommand2D>)typeof(DrawList2D).GetProperty("Commands", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(list)!).ToArray();
    }
}
