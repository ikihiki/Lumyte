using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Text rotates independently from line glyph centers and resolves viewport alignment before placement.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Map alignment follows tangents while viewport keeps a complete shaped label at the line anchor.</summary>
    /// <param name="alignment">Literal alignment.</param>
    /// <param name="angle">Additional glyph rotation.</param>
    /// <param name="m11">Expected first rotation component.</param>
    /// <param name="m12">Expected second rotation component.</param>
    /// <returns>Actual recorded glyph transform assertions.</returns>
    [Theory]
    [InlineData("map", 0, 0, 1)]
    [InlineData("auto", 0, 0, 1)]
    [InlineData("map", 90, -1, 0)]
    [InlineData("viewport", 0, 1, 0)]
    [InlineData("viewport", 90, 0, 1)]
    [InlineData("viewport-glyph", 0, 1, 0)]
    [InlineData("viewport-glyph", 90, 0, 1)]
    public async Task LineOrientationTransformsAsync(string alignment, int angle, float m11, float m12)
    {
        MapStyle style = LineOrientationStyle("\"" + alignment + "\"", angle.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(512, 256), new(512, 768)], false)], []);
        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        FillPathCommand2D[] fills = LineOrientationFills(scene.Map);
        Assert.Equal(2, fills.Length);
        Assert.InRange(fills[0].State.Transform.M11, m11 - 0.0001f, m11 + 0.0001f);
        Assert.InRange(fills[0].State.Transform.M12, m12 - 0.0001f, m12 + 0.0001f);
    }

    /// <summary>Camera alignment and feature rotation compose without mutating the original prepared catalog.</summary>
    /// <returns>Enum switching and immutable reset/dependency guards.</returns>
    [Fact]
    public async Task CameraLineOrientationAsync()
    {
        MapStyle style = LineOrientationStyle("[\"step\",[\"zoom\"],\"map\",1,\"viewport\"]", "[\"case\",[\"==\",[\"id\"],1],90,0]");
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(512, 256), new(512, 768)], false)], []);
        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        Assert.InRange(LineOrientationFills(scene.Map)[0].State.Transform.M11, -1.0001f, -0.9999f);
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.InRange(LineOrientationFills(scene.Map)[0].State.Transform.M12, 0.9999f, 1.0001f);
        MapLabelStyle original = style.Layers[0].Label!;
        Assert.Equal(MapSymbolRotationAlignment.Map, original.ResolveRotationAlignment(0));
        MapLabelStyle viewport = original.WithRotationAlignment(MapSymbolRotationAlignment.Viewport);
        Assert.Null(viewport.RotationAlignmentExpression);
        Assert.Equal(MapSymbolRotationAlignment.Viewport, viewport.ResolveRotationAlignment(0));
        Assert.Equal(MapSymbolRotationAlignment.Map, original.ResolveRotationAlignment(0));
        Assert.Throws<NotSupportedException>(() => original.WithRotationAlignment(MapStyleExpression.Parse("[\"get\",\"alignment\"]")));
        Assert.Throws<ArgumentException>(() => original.WithRotationAlignment((MapSymbolRotationAlignment)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => original.ResolveRotationAlignment(double.NaN));
    }

    /// <summary>Strict camera alignment and rotation errors reject even when no source feature exists.</summary>
    /// <param name="rotation">Choose numeric rotation instead of alignment.</param>
    /// <param name="value">Malformed output.</param>
    /// <returns>Whole-record atomic rejection.</returns>
    [Theory]
    [InlineData(false, "null")]
    [InlineData(false, "1")]
    [InlineData(false, "\"wrong\"")]
    [InlineData(true, "null")]
    [InlineData(true, "\"90\"")]
    public async Task InvalidLineOrientationAsync(bool rotation, string value)
    {
        MapStyle style = LineOrientationStyle(rotation ? "\"map\"" : "[\"literal\"," + value + "]", rotation ? "[\"literal\"," + value + "]" : "0");
        var content = new MapTileContent([], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Viewport paragraphs fit at short line anchors without imposing tangent glyph length.</summary>
    /// <returns>Map-only length admission and unchanged candidate budget.</returns>
    [Fact]
    public async Task ViewportShortLineOrientationAsync()
    {
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(508, 512), new(516, 512)], false)], []);
        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        foreach (string alignment in new[] { "map", "viewport" })
        {
            MapStyle style = LineOrientationStyle("\"" + alignment + "\"", "0");
            await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
            Assert.Equal(alignment == "map" ? 0 : 2, LineOrientationFills(scene.Map).Length);
        }
    }

    /// <summary>Viewport alignment does not synthesize a source anchor for empty or collapsed paths.</summary>
    /// <param name="empty">Use an empty path rather than two identical points.</param>
    /// <returns>No generated label for a missing line segment.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DegenerateViewportLineOrientationAsync(bool empty)
    {
        MapStyle style = LineOrientationStyle("\"viewport\"", "0");
        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new(empty ? [] : [new(512, 512), new(512, 512)], false)], []);
        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        Assert.Empty(LineOrientationFills(scene.Map));
    }

    private static MapStyle LineOrientationStyle(string alignment, string rotation)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"symbol-placement\":\"line-center\",\"text-field\":\"AB\",\"text-font\":[\"Test Font\"],\"text-rotation-alignment\":" + alignment + ",\"text-rotate\":" + rotation + "}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["AB"] = Layout("AB", 2) }, ["Test Font"]) };
        return MapLibreStyle.Parse(json, "cartographic", "v1", "osm", null, texts);
    }

    private static FillPathCommand2D[] LineOrientationFills(MapSession map)
    {
        DrawList2D recording = Record(map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().ToArray();
    }
}
