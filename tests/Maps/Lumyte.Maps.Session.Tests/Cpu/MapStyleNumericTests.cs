using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Typed source numbers are finite numeric values, not double-only boxes or implicitly coerced strings.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>All primitive numeric representations reach symbol and geometry scalar/vector resolvers identically.</summary>
    /// <param name="kind">CLR numeric representation.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    public void TypedNumericStyleResolvers(int kind)
    {
        object two = NumericRepresentation(kind, 2);
        var feature = new MapTileFeature(7, MapGeometryType.Point, [], [new("n", two), new("alpha", NumericRepresentation(kind, 1)), new("pair", Array.AsReadOnly<object?>([two, NumericRepresentation(kind, 3)]))]);
        var number = MapStyleExpression.Parse("[\"get\",\"n\"]");
        var pair = MapStyleExpression.Parse("[\"get\",\"pair\"]");
        var labels = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["m"] = Layout("m") }, MapStyleExpression.Parse("\"m\""), pointScaleExpression: number, pointRotationExpression: number, haloWidthExpression: number, colorExpression: MapStyleExpression.Parse("\"red\""), opacityExpression: MapStyleExpression.Parse("[\"get\",\"alpha\"]"));
        Assert.Equal(2, labels.ResolvePointScale(feature, 0));
        Assert.Equal(2, labels.ResolvePointRotation(feature, 0));
        Assert.Equal(1, labels.ResolveHaloWidth(feature, 0));
        Assert.Equal(1, labels.ResolveColorOpacity(feature, 0));
        Assert.Equal(new Vector4(2), labels.WithCollisionPadding(number).ResolveCollisionPadding(feature, 0));
        Assert.Equal(new Vector4(2, 3, 2, 3), labels.WithCollisionPadding(pair).ResolveCollisionPadding(feature, 0));
        Assert.Equal(new Vector2(2, 3), labels.WithPointOffsetExpression(pair).ResolvePointOffset(feature, 0));
        Assert.Equal(new Vector2(2, 3), labels.WithRigidLinePlacement().WithLineOffset(pair).ResolveLineOffset(feature, 0));
        var line = new MapStyleLayer("roads", new(1, 0, 0, 1), new StrokeStyle2D { Width = 1 }, lineOffsetExpression: number, lineGapWidthExpression: number);
        Assert.Equal(2, line.ResolveLineOffset(feature, 0));
        Assert.Equal(2, line.ResolveLineGapWidth(feature, 0));
        Assert.Equal(2, new MapStyleRule(sortKeyExpression: number).ResolveSortKey(feature, 0));
        Assert.Equal(3d, MapStyleExpression.Parse("[\"+\",[\"get\",\"n\"],1]").Evaluate(feature, 0));
    }

    /// <summary>Non-numbers/nonfinite scalars never pass symbol numeric policies.</summary>
    /// <param name="kind">Invalid representation.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void StrictNumericStyleRejection(int kind)
    {
        object value = kind switch { 0 => "2", 1 => true, 2 => double.NaN, 3 => float.PositiveInfinity, 4 => new object(), _ => '2' };
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("n", value)]);
        var number = MapStyleExpression.Parse("[\"get\",\"n\"]");
        var labels = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["m"] = Layout("m") }, MapStyleExpression.Parse("\"m\""), pointScaleExpression: number, pointRotationExpression: number, colorExpression: MapStyleExpression.Parse("\"red\""), opacityExpression: number);
        Assert.Throws<InvalidOperationException>(() => labels.ResolvePointScale(feature, 0));
        Assert.Throws<InvalidOperationException>(() => labels.ResolvePointRotation(feature, 0));
        Assert.Throws<InvalidOperationException>(() => labels.ResolveColorOpacity(feature, 0));
        Assert.Throws<InvalidOperationException>(() => labels.WithCollisionPadding(number).ResolveCollisionPadding(feature, 0));
        Assert.Throws<InvalidOperationException>(() => new MapStyleRule(sortKeyExpression: number).ResolveSortKey(feature, 0));
    }

    /// <summary>Dynamic paints do not silently convert string/bool width, radius, opacity or dash lengths.</summary>
    /// <param name="type">Geometry family.</param>
    /// <param name="flag">Use boolean instead of numeric-looking string.</param>
    /// <returns>Whole-record failure before any writes.</returns>
    [Theory]
    [InlineData("line", false)]
    [InlineData("line", true)]
    [InlineData("circle", false)]
    [InlineData("circle", true)]
    [InlineData("fill", false)]
    [InlineData("fill", true)]
    public async Task StrictDynamicNumericPaintAsync(string type, bool flag)
    {
        string property = type == "line" ? "line-width" : type == "circle" ? "circle-radius" : "fill-opacity";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"paint\",\"type\":\"" + type + "\",\"source\":\"osm\",\"source-layer\":\"geometry\",\"paint\":{\"" + property + "\":[\"get\",\"bad\"]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "cartographic", "v1", "osm");
        MapGeometryType geometry = type == "line" ? MapGeometryType.LineString : type == "circle" ? MapGeometryType.Point : MapGeometryType.Polygon;
        var feature = new MapTileFeature(1, geometry, [new([new(256, 256), new(768, 256), new(768, 768), new(256, 768)], false)], [new("bad", flag ? true : "2")]);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: new([new("geometry", 1024, [feature])], "v1", 65536, 65536));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Real MVT float/double/int64/uint64/sint64 attributes retain their types and drive recorded symbols.</summary>
    /// <param name="kind">Wire representation.</param>
    /// <returns>Successful CPU styling directly from decoded wire values.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task DecodedNumericAttributesAsync(int kind)
    {
        MapTileContent content = MapNumericWireFixture.Decode(kind);
        MapTileFeature feature = content.Layers[0].Features[1];
        Type expected = kind == 0 ? typeof(float) : kind == 1 ? typeof(double) : kind == 3 ? typeof(ulong) : typeof(long);
        Assert.Equal(expected, feature.Attributes[0].Value.GetType());
        MapStyle style = MapLibreStyle.Parse(MapNumericWireFixture.Style(kind, false), "cartographic", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") });
        Assert.Equal(2, style.Layers[1].Label!.ResolvePointScale(feature, 0));
        Assert.Equal(90, style.Layers[1].Label!.ResolvePointRotation(feature, 0));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        Assert.NotEmpty(LineOrientationFills(scene.Map));
    }

    /// <summary>Dash components cannot acquire numeric meaning through implicit string or boolean conversion.</summary>
    /// <param name="flag">Use a boolean element instead of a string.</param>
    /// <returns>Atomic numeric dash rejection.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StrictNumericDashAsync(bool flag)
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"paint\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-dasharray\":[\"literal\",[" + (flag ? "true" : "\"2\"") + ",1]]}}]}";
        MapStyle style = MapLibreStyle.Parse(json, "cartographic", "v1", "osm");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray());
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Explicit to-number remains the opt-in conversion route after paint coercion is removed.</summary>
    /// <returns>Numeric-looking string and boolean operators still produce valid recorded geometry.</returns>
    [Fact]
    public async Task ExplicitNumericPaintConversionAsync()
    {
        const string Json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"paint\",\"type\":\"circle\",\"source\":\"osm\",\"source-layer\":\"poi\",\"paint\":{\"circle-radius\":[\"to-number\",[\"get\",\"n\"]],\"circle-opacity\":[\"to-number\",[\"get\",\"flag\"]]}}]}";
        MapStyle style = MapLibreStyle.Parse(Json, "cartographic", "v1", "osm");
        var feature = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], [new("n", "6"), new("flag", true)]);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: new([new("poi", 1024, [feature])], "v1", 65536, 65536));
        DrawList2D recording = Record(scene.Map);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillCircleCommand2D circle = Assert.Single(((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillCircleCommand2D>());
        Assert.Equal(6, circle.Radius);
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(circle.Paint.Root).Color.A);
    }

    private static object NumericRepresentation(int kind, int value) => kind switch
    {
        0 => (double)value,
        1 => (float)value,
        2 => (long)value,
        3 => (ulong)value,
        4 => value,
        5 => (uint)value,
        6 => (short)value,
        7 => (ushort)value,
        8 => (byte)value,
        9 => (sbyte)value,
        _ => (decimal)value,
    };
}
