using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>MapLibre literal v8 import contracts and fail-closed unsupported features.</summary>
public sealed class MapLibreStyleTests
{
    /// <summary>Painter order, defaults, color alpha, zoom selection and dash units survive import.</summary>
    [Fact]
    public void ImportsLiteralPaints()
    {
        MapStyle style = Parse("""
            {"id":"background","type":"background","paint":{"background-color":"#abc"}},
            {"id":"land","type":"fill","source":"osm","source-layer":"land"},
            {"id":"roads","type":"line","source":"osm","source-layer":"roads","minzoom":5,"maxzoom":15,
             "paint":{"line-color":"#ff000080","line-opacity":0.5,"line-width":3,"line-dasharray":[2,4]},
             "layout":{"line-cap":"round","line-join":"bevel"}},
            {"id":"poi","type":"circle","source":"osm","source-layer":"poi"}
            """);
        Assert.Equal("schema", style.SchemaId);
        Assert.Equal(3, style.Layers.Count);
        Assert.Equal("land", style.Layers[0].SourceLayer);
        Assert.Equal(5, style.Layers[1].Rule!.MinZoom);
        Assert.Equal(15, style.Layers[1].Rule!.MaxZoom);
        Assert.Equal(LineCap2D.Round, style.Layers[1].Stroke!.Cap);
        Assert.Equal(new float[] { 6, 12 }, style.Layers[1].Dash!.Pattern);
        Assert.Equal(5, style.Layers[2].PointRadius);
    }

    /// <summary>Legacy enum functions select discrete values across zoom stops.</summary>
    [Fact]
    public void LegacyLineEnumsUseDiscreteZoom()
    {
        MapStyleLayer layer = Parse("""
            {"id":"road","type":"line","source":"osm","source-layer":"roads","layout":{
              "line-cap":{"type":"interval","property":"rank","stops":[[{"zoom":0,"value":0},"butt"],[{"zoom":10,"value":0},"round"]]},
              "line-join":{"stops":[[0,"miter"],[10,"bevel"]]}}}
            """).Layers[0];
        MapTileFeature feature = new(1, MapGeometryType.LineString, [], [new("rank", 1L)]);
        Assert.Equal(LineCap2D.Butt, layer.Resolve(feature, 5)!.Stroke!.Cap);
        Assert.Equal(LineCap2D.Round, layer.Resolve(feature, 10)!.Stroke!.Cap);
        Assert.Equal(LineJoin2D.Miter, layer.Resolve(feature, 5)!.Stroke!.Join);
        Assert.Equal(LineJoin2D.Bevel, layer.Resolve(feature, 10)!.Stroke!.Join);
    }

    /// <summary>Missing and nonnumeric attributes select the explicit legacy fallback.</summary>
    /// <param name="function">Numeric legacy function.</param>
    [Theory]
    [InlineData("""{"type":"interval","property":"rank","default":5,"stops":[[0,1],[10,3]]}""")]
    [InlineData("""{"property":"rank","default":5,"stops":[[0,1],[10,3]]}""")]
    [InlineData("""{"property":"rank","default":5,"stops":[[0,1]]}""")]
    public void LegacyWidthUsesDefault(string function)
    {
        MapStyleLayer layer = Parse("""
            {"id":"road","type":"line","source":"osm","source-layer":"roads","paint":{"line-width":
            """ + function + "}}").Layers[0];
        Assert.Equal(5, layer.Resolve(new(1, MapGeometryType.LineString, [], []), 5)!.Stroke!.Width);
        Assert.Equal(5, layer.Resolve(new(1, MapGeometryType.LineString, [], [new("rank", "2")]), 5)!.Stroke!.Width);
        Assert.Equal(1, layer.Resolve(new(1, MapGeometryType.LineString, [], [new("rank", 0L)]), 5)!.Stroke!.Width);
    }

    /// <summary>Explicit polygon outline alpha is multiplied by fill opacity.</summary>
    [Fact]
    public void ImportsFillOutline()
    {
        MapStyle style = Parse("""{"id":"x","type":"fill","source":"osm","source-layer":"land","paint":{"fill-outline-color":"#ff000080","fill-opacity":0.5}}""");
        Assert.NotNull(style.Layers[0].OutlinePaint);
        Assert.Equal(128f / 255 * 0.5f, style.Layers[0].OutlineColor!.Value.A, 6);
    }

    /// <summary>Circle stroke opacity is independent of the fill opacity, including zero-radius circles.</summary>
    [Fact]
    public void ImportsCircleStroke()
    {
        MapStyle style = Parse("""{"id":"x","type":"circle","source":"osm","source-layer":"poi","paint":{"circle-radius":0,"circle-opacity":0,"circle-stroke-width":2,"circle-stroke-color":"#ff000080","circle-stroke-opacity":0.5}}""");
        Assert.Equal(0, style.Layers[0].PointRadius);
        Assert.Equal(2, style.Layers[0].CircleStrokeWidth);
        Assert.Equal(128f / 255 * 0.5f, style.Layers[0].CircleStrokeColor.A, 6);
    }

    /// <summary>Unsupported visible rendering is not silently approximated.</summary>
    /// <param name="layer">Unsupported layer definition.</param>
    [Theory]
    [InlineData("{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\"}")]
    [InlineData("{\"id\":\"x\",\"type\":\"fill\",\"source\":\"other\",\"source-layer\":\"land\"}")]
    [InlineData("{\"id\":\"x\",\"type\":\"fill\",\"source\":\"osm\",\"source-layer\":\"land\",\"paint\":{\"fill-pattern\":\"x\"}}")]
    [InlineData("{\"id\":\"x\",\"type\":\"fill\",\"source\":\"osm\",\"source-layer\":\"land\",\"filter\":[\"unknown\",\"class\"]}")]
    public void RejectsUnsupportedLayers(string layer) => Assert.Throws<NotSupportedException>(() => Parse(layer));

    /// <summary>Malformed legacy stops fail before returning a usable style.</summary>
    /// <param name="stops">Unsupported stop data.</param>
    [Theory]
    [InlineData("[[0]]")]
    [InlineData("[[0,1,2]]")]
    [InlineData("[[0,null]]")]
    [InlineData("[[{},1]]")]
    [InlineData("[[\"bad\",1]]")]
    [InlineData("[[1,1],[0,2]]")]
    [InlineData("[[1,1],[1,2]]")]
    [InlineData("""[[{"zoom":0,"value":1},1]]""")]
    public void RejectsMalformedLegacyStops(string stops) => Assert.Throws<NotSupportedException>(() => Parse(
        "{\"id\":\"x\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-width\":{\"stops\":" + stops + "}}}"));

    /// <summary>Identity functions without a named property are rejected during import.</summary>
    /// <param name="function">Malformed identity function.</param>
    [Theory]
    [InlineData("""{"type":"identity"}""")]
    [InlineData("""{"type":"identity","property":1}""")]
    [InlineData("""{"type":"identity","property":""}""")]
    public void RejectsMalformedIdentity(string function) => Assert.Throws<NotSupportedException>(() => Parse(
        "{\"id\":\"x\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-width\":" + function + "}}"));

    /// <summary>Signed translations and both anchors use logical pixels on the rotation-free camera.</summary>
    /// <param name="type">Geometry layer type.</param>
    /// <param name="anchor">Translation anchor.</param>
    [Theory]
    [InlineData("fill", "map")]
    [InlineData("line", "viewport")]
    [InlineData("circle", "map")]
    public void ImportsGeometryTranslation(string type, string anchor)
    {
        MapStyle style = Parse("{\"id\":\"x\",\"type\":\"" + type + "\",\"source\":\"osm\",\"source-layer\":\"layer\",\"paint\":{\"" + type + "-translate\":[-12,7],\"" + type + "-translate-anchor\":\"" + anchor + "\"}}");
        Assert.Equal(new System.Numerics.Vector2(-12, 7), style.Layers[0].Translation);
    }

    /// <summary>Malformed translations cannot introduce nonfinite geometry or unrecognized anchors.</summary>
    /// <param name="paint">Invalid paint properties.</param>
    [Theory]
    [InlineData("""{"circle-translate":[1]}""")]
    [InlineData("""{"circle-translate":[1,2,3]}""")]
    [InlineData("""{"circle-translate":[1e100,0]}""")]
    [InlineData("""{"circle-translate-anchor":"invalid"}""")]
    public void RejectsInvalidTranslation(string paint) => Assert.Throws<NotSupportedException>(() => Parse(
        "{\"id\":\"x\",\"type\":\"circle\",\"source\":\"osm\",\"source-layer\":\"poi\",\"paint\":" + paint + "}"));

    /// <summary>Zoom-only translations resolve identical offsets for all geometry types.</summary>
    /// <param name="type">Geometry layer type.</param>
    [Theory]
    [InlineData("fill")]
    [InlineData("line")]
    [InlineData("circle")]
    public void ImportsZoomTranslation(string type)
    {
        MapStyle style = Parse("{\"id\":\"x\",\"type\":\"" + type + "\",\"source\":\"osm\",\"source-layer\":\"layer\",\"paint\":{\"" + type + "-translate\":[\"interpolate\",[\"linear\"],[\"zoom\"],0,[\"literal\",[-12,0]],2,[\"literal\",[12,8]]]}}");
        Assert.Equal(new System.Numerics.Vector2(-12, 0), style.Layers[0].ResolveTranslation(0));
        Assert.Equal(new System.Numerics.Vector2(0, 4), style.Layers[0].ResolveTranslation(1));
        Assert.Equal(new System.Numerics.Vector2(12, 8), style.Layers[0].ResolveTranslation(3));
    }

    /// <summary>Feature-dependent translation is rejected so tile ownership cannot diverge per feature.</summary>
    /// <param name="expression">Feature-dependent expression, including lazy unused branches.</param>
    [Theory]
    [InlineData("""["get","offset"]""")]
    [InlineData("""["case",true,["literal",[0,0]],["get","offset"]]""")]
    [InlineData("""["let","x",["id"],["literal",[0,0]]]""")]
    public void RejectsFeatureTranslation(string expression) => Assert.Throws<NotSupportedException>(() => Parse(
        "{\"id\":\"x\",\"type\":\"circle\",\"source\":\"osm\",\"source-layer\":\"poi\",\"paint\":{\"circle-translate\":" + expression + "}}"));

    /// <summary>Filter trees have a total logical-node bound before any recording occurs.</summary>
    [Fact]
    public void RejectsOversizedFilterTree()
    {
        string filter = "[\"all\"," + string.Join(",", Enumerable.Repeat("true", 1024)) + "]";
        Assert.Throws<NotSupportedException>(() => Parse("{\"id\":\"x\",\"type\":\"fill\",\"source\":\"osm\",\"source-layer\":\"land\",\"filter\":" + filter + "}"));
    }

    /// <summary>Hidden unsupported layers need not have their resources resolved.</summary>
    [Fact]
    public void SkipsHiddenLayers() => Assert.Empty(Parse("""{"id":"hidden","type":"symbol","layout":{"visibility":"none"}}""").Layers);

    /// <summary>Duplicate layer ids fail before returning a style.</summary>
    [Fact]
    public void RejectsDuplicateIds() => Assert.Throws<ArgumentException>(() => Parse("""
        {"id":"x","type":"circle","source":"osm","source-layer":"poi"},
        {"id":"x","type":"circle","source":"osm","source-layer":"poi"}
        """));

    private static MapStyle Parse(string layers) => MapLibreStyle.Parse(
        "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + layers + "]}", "schema", "revision", "osm");
}
