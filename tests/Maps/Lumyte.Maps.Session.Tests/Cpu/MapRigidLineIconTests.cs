using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Rigid line symbols preserve one icon transform across every geometry component.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Map tangents, viewport axes, explicit rotation and upright normalization share rigid multi-part icons.</summary>
    /// <param name="alignment">Icon orientation.</param>
    /// <param name="rotation">Additional degrees.</param>
    /// <param name="reverse">Use a reversed horizontal line rather than vertical.</param>
    /// <param name="upright">Normalize reversed direction.</param>
    /// <param name="m11">Expected horizontal basis X component.</param>
    /// <param name="m12">Expected horizontal basis Y component.</param>
    /// <returns>Actual recorded rigid transforms.</returns>
    [Theory]
    [InlineData("auto", 0, false, false, 0, 1)]
    [InlineData("map", 90, false, false, -1, 0)]
    [InlineData("viewport", 0, false, false, 1, 0)]
    [InlineData("viewport", 90, false, false, 0, 1)]
    [InlineData("map", 0, true, false, -1, 0)]
    [InlineData("map", 0, true, true, 1, 0)]
    public async Task RigidLineIconTransformsAsync(string alignment, int rotation, bool reverse, bool upright, float m11, float m12)
    {
        string extra = "\"symbol-placement\":\"line-center\",\"icon-rotation-alignment\":\"" + alignment + "\",\"icon-rotate\":" + rotation + ",\"icon-keep-upright\":" + (upright ? "true" : "false");
        MapStyle style = RigidIconStyle(extra, glyphs: 2);
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new(reverse ? [new(768, 512), new(256, 512)] : [new(512, 256), new(512, 768)], false)], []);
        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        FillPathCommand2D[] fills = LineOrientationFills(scene.Map);
        Assert.Equal(2, fills.Length);
        Assert.Equal(fills[0].State.Transform, fills[1].State.Transform);
        Assert.InRange(fills[0].State.Transform.M11, m11 - 0.0001f, m11 + 0.0001f);
        Assert.InRange(fills[0].State.Transform.M12, m12 - 0.0001f, m12 + 0.0001f);
        Assert.True(style.Layers[0].Label!.IsRigidLineSymbol);
    }

    /// <summary>Camera spacing and upright values resolve in both candidate reservation and actual repeated placement.</summary>
    /// <param name="zoom">Camera state.</param>
    /// <param name="count">Expected repeated icons.</param>
    /// <returns>Actual candidate counts and immutable preparation.</returns>
    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 4)]
    public async Task CameraRigidIconSpacingAsync(int zoom, int count)
    {
        MapStyle style = RigidIconStyle("\"symbol-placement\":\"line\",\"symbol-spacing\":[\"step\",[\"zoom\"],64,1,128],\"icon-keep-upright\":[\"step\",[\"zoom\"],false,1,true]");
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(768, 512), new(256, 512)], false)], []);
        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        scene.Map.SetViewport(new(512, 512));
        scene.Map.SetCamera(new(0, 0, zoom));
        Assert.Equal(count, LineOrientationFills(scene.Map).Length);
        var original = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["m"] = Layout("m") }, MapStyleExpression.Parse("\"m\""));
        MapLabelStyle line = original.WithRigidLinePlacement(64);
        Assert.Equal(MapLabelPlacement.Point, original.Placement);
        Assert.False(original.IsRigidLineSymbol);
        Assert.Equal(MapLabelPlacement.AlongLine, line.Placement);
        Assert.False(line.KeepUpright);
        Assert.Equal(64, line.RepeatDistance);
        Assert.Throws<ArgumentException>(() => line.WithRigidLinePlacement());
        Assert.Throws<ArgumentException>(() => original.WithRigidLinePlacement(float.NaN));
    }

    /// <summary>Strict camera enum/boolean/spacing errors fail before any commands even without source features.</summary>
    /// <param name="property">Policy.</param>
    /// <param name="value">Malformed output.</param>
    /// <returns>Whole-record atomic rejection.</returns>
    [Theory]
    [InlineData("icon-rotation-alignment", "null")]
    [InlineData("icon-rotation-alignment", "\"viewport-glyph\"")]
    [InlineData("icon-keep-upright", "\"true\"")]
    [InlineData("symbol-spacing", "0")]
    public async Task InvalidRigidIconPolicyAsync(string property, string value)
    {
        MapStyle style = RigidIconStyle("\"symbol-placement\":\"line\",\"" + property + "\":[\"literal\"," + value + "]");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: new([], "v1", 65536, 65536));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Short nondegenerate lines admit rigid icons but empty/collapsed geometry cannot create anchors.</summary>
    /// <param name="kind">Short, collapsed, or empty.</param>
    /// <returns>Actual imported icon count.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RigidIconLineAdmissionAsync(int kind)
    {
        MapStyle style = RigidIconStyle("\"symbol-placement\":\"line-center\"");
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new(kind == 2 ? [] : [new(512, 512), new(kind == 0 ? 516 : 512, 512)], false)], []);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: new([new("roads", 1024, [feature])], "v1", 65536, 65536));
        Assert.Equal(kind == 0 ? 1 : 0, LineOrientationFills(scene.Map).Length);
    }

    /// <summary>The optimized literal vector snapshot retains its precomputed anchor when converted to a rigid line icon.</summary>
    /// <returns>One transform for both icon geometry components.</returns>
    [Fact]
    public async Task LiteralRigidLineIconAsync()
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"icon-image\":\"marker\",\"symbol-placement\":\"line-center\"}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "cartographic", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker", 2) });
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(512, 256), new(512, 768)], false)], []);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: new([new("roads", 1024, [feature])], "v1", 65536, 65536));
        FillPathCommand2D[] fills = LineOrientationFills(scene.Map);
        Assert.Equal(2, fills.Length);
        Assert.Equal(fills[0].State.Transform, fills[1].State.Transform);
        Assert.InRange(fills[0].State.Transform.M12, 0.9999f, 1.0001f);
    }

    /// <summary>Camera enum alignment changes a rigid line icon without rebuilding its prepared geometry.</summary>
    /// <returns>Tangent and viewport transform assertions at two camera states.</returns>
    [Fact]
    public async Task CameraRigidIconAlignmentAsync()
    {
        MapStyle style = RigidIconStyle("\"symbol-placement\":\"line-center\",\"icon-rotation-alignment\":[\"step\",[\"zoom\"],\"map\",1,\"viewport\"]");
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(512, 256), new(512, 768)], false)], []);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: new([new("roads", 1024, [feature])], "v1", 65536, 65536));
        Assert.InRange(LineOrientationFills(scene.Map)[0].State.Transform.M12, 0.9999f, 1.0001f);
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.InRange(LineOrientationFills(scene.Map)[0].State.Transform.M11, 0.9999f, 1.0001f);
    }

    private static MapStyle RigidIconStyle(string layout, int glyphs = 1)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"icon-image\":\"marker\",\"icon-allow-overlap\":true," + layout + "},\"paint\":{\"icon-color\":\"green\"}}]}";
        return MapLibreStyle.Parse(json, "cartographic", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker", glyphs) });
    }
}
