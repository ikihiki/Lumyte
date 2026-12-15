using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Literal style blend enums select isolated whole-pass composition, never per-feature paint blending.</summary>
public sealed partial class CartographicStyleTests
{
    private static readonly string[] _layerBlendNames = ["normal", "multiply", "color", "luminosity", "plus-lighter", "screen", "overlay", "difference", "exclusion", "soft-light", "hard-light", "darken", "lighten", "color-dodge", "color-burn", "hue", "saturation"];

    /// <summary>Both importer types support exactly the pinned literal enum, independent of dynamic feature paint.</summary>
    /// <param name="type">Fill or line.</param>
    /// <returns>Immutable policies and plain canvas atomic rejection for nonnormal mode.</returns>
    [Theory]
    [InlineData("fill")]
    [InlineData("line")]
    public async Task LiteralLayerBlendAsync(string type)
    {
        foreach (string mode in _layerBlendNames)
        {
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pass\",\"type\":\"" + type + "\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"" + type + "-color\":[\"case\",[\"has\",\"name\"],\"red\",\"blue\"],\"" + type + "-layer-blend\":\"" + mode + "\"}}]}";
            MapStyleLayer layer = MapLibreStyle.Parse(json, "schema", "v1", "osm").Layers[0];
            Assert.Equal(mode == "normal", layer.LayerBlend == CompositeMode2D.SrcOver);
            await using Scene scene = await Scene.CreateAsync([layer]);
            var canvas = new Canvas2D();
            canvas.Begin();
            if (mode == "normal")
            {
                scene.Map.Record(canvas);
                Assert.True(canvas.End().Count > 0);
            }
            else
            {
                Assert.Throws<NotSupportedException>(() => scene.Map.Record(canvas));
                Assert.Equal(0, canvas.End().Count);
            }
        }
    }

    /// <summary>Unsupported enums/expressions reject, clones preserve normal defaults and invalid generic enums never record.</summary>
    [Fact]
    public void LayerBlendPolicyAdmission()
    {
        var original = new MapStyleLayer("roads", new(1, 0, 0, 1), new());
        Assert.Equal(CompositeMode2D.Multiply, original.WithLayerBlend("multiply").LayerBlend);
        Assert.Equal(CompositeMode2D.SrcOver, original.LayerBlend);
        Assert.Throws<NotSupportedException>(() => original.WithLayerBlend("src-over"));
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        Assert.Throws<ArgumentOutOfRangeException>(() => canvas.BeginBlendLayer(new(0, 0, 16, 16), 1, (CompositeMode2D)999));
        Assert.Empty(LayerCommands(canvas.End()));
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pass\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-layer-blend\":[\"literal\",\"multiply\"]}}]}";
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(json, "schema", "v1", "osm"));
    }
}
