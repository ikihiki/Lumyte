using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared color line-pattern import, independent opacity/width policies and zero-write admission.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Pattern paint ignores ordinary line color even without a dynamic width or opacity.</summary>
    [Fact]
    public void LiteralLinePatternIgnoresColorExpression()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("""{"Road":{"x":1,"y":1,"width":2,"height":2,"pixelRatio":2}}""", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        const string Json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"road","type":"line","source":"osm","source-layer":"roads",
               "paint":{"line-pattern":"Road","line-color":["get","unavailable"],"line-width":8,"line-opacity":0.5}}]}
            """;
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(Json, "schema", "v1", "osm", sprites);
        Assert.True(Assert.Single(style.Layers).HasLinePattern);
    }

    /// <summary>Integer selector/floor width, continuous stroke width and source phase survive dynamic resolution.</summary>
    /// <param name="zoom">Continuous camera zoom.</param>
    /// <returns>Recorded pattern matrices and ignored invalid ordinary color.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1.5)]
    public async Task LinePatternPoliciesAsync(double zoom)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":1,\"y\":1,\"width\":2,\"height\":2,\"pixelRatio\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        string json = PatternDocument("[\"case\",[\">\",[\"zoom\"],1.25],\"absent\",\"Road\"]");
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(json, "schema", "v1", "osm", sprites);
        sprites.Clear();
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: GradientContent(new([0.2, 0.7, 0.8], 1)));
        scene.Map.SetCamera(new(0, 0, zoom));
        StrokePathCommand2D stroke = Assert.Single(GradientStrokes(scene));
        float current = (float)(8 + (zoom * 4));
        float floor = (float)(8 + (Math.Floor(zoom) * 4));
        Assert.Equal(current, stroke.Style.Width);
        OpacityPaintNode2D alpha = Assert.IsType<OpacityPaintNode2D>(stroke.Paint.Root);
        Assert.Equal(0.5f, alpha.Opacity);
        PolylineImagePaintNode2D image = Assert.IsType<PolylineImagePaintNode2D>(alpha.Child);
        Assert.Equal(floor / 2, image.Pattern.PatternToLocal.M11);
        Assert.Equal(current / 2, image.Pattern.PatternToLocal.M22);
        Assert.Equal(-current / 2, image.Pattern.PatternToLocal.M32);
        double phase = (512 * Math.Pow(2, zoom) * 0.2) % floor;
        Assert.InRange(Math.Abs(image.Pattern.PatternToLocal.M31 + phase), 0, 0.0001);
        scene.Map.SetCamera(new(0, 0, 2));
        Assert.Empty(GradientStrokes(scene));
        Assert.False(texture.Disposed);
    }

    /// <summary>Unsupported pattern combinations reject at import rather than silently dropping visible settings.</summary>
    /// <param name="extra">Unsupported geometry/paint setting.</param>
    [Theory]
    [InlineData(",\"line-dasharray\":[1,1]")]
    [InlineData(",\"line-gradient\":[\"literal\",\"red\"]")]
    public void LinePatternUnsupported(string extra)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.ParseWithRasterIcons(PatternDocument("\"Road\"", extra), "schema", "v1", "osm", sprites));
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.Parse(PatternDocument("\"Road\""), "schema", "v1", "osm"));
    }

    /// <summary>Bad selector/geometry/image precision and tight recording capacities fail before background or clipping writes.</summary>
    /// <param name="mode">Invalid contract.</param>
    /// <returns>Zero recorded commands.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task LinePatternAtomicAsync(int mode)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":" + (mode == 2 ? "3" : "2") + ",\"height\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        string json = PatternDocument(mode == 0 ? "[\"literal\",null]" : "\"Road\"");
        if (mode == 4)
        {
            json = json.Replace("[\"interpolate\",[\"linear\"],[\"zoom\"],0,8,2,16]", "0.0001", StringComparison.Ordinal);
        }

        MapStyle style = MapLibreStyle.ParseWithRasterIcons(json, "schema", "v1", "osm", sprites);
        MapTileContent content = GradientContent(mode == 5 ? new([0, 1], 1) : null);
        if (mode == 1)
        {
            MapTileFeature bad = new(1, MapGeometryType.LineString, [new([new(int.MinValue, 512), new(512, 512)], false)], []);
            content = content with { Layers = [new("roads", 1024, [content.Layers[0].Features[0], bad])] };
        }

        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), mode == 3 ? new() { MaxRecordingCpuBytes = 8192 } : null, content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Exception? error = Xunit.Record.Exception(() => scene.Map.Record(canvas));
        Assert.True(error is InvalidOperationException or ArgumentException or NotSupportedException);
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Polygon outlines close their recorded geometry while preserving closed native image coordinates.</summary>
    /// <returns>Explicit closing verb and immutable closed line coordinate loop.</returns>
    [Fact]
    public async Task LinePatternPolygonAsync()
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(PatternDocument("\"Road\""), "schema", "v1", "osm", sprites);
        var feature = new MapTileFeature(1, MapGeometryType.Polygon, [new([new(320, 320), new(576, 320), new(576, 576)], false)], []);
        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        StrokePathCommand2D stroke = Assert.Single(GradientStrokes(scene));
        Assert.Equal(PathVerb2D.Close, stroke.Path.Segments[^1].Verb);
        PolylineImagePaintNode2D image = Assert.IsType<PolylineImagePaintNode2D>(Assert.IsType<OpacityPaintNode2D>(stroke.Paint.Root).Child);
        Assert.Equal(image.Points[0], image.Points[^1]);
    }

    private static string PatternDocument(string selector, string extra = "") => "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"road\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-pattern\":" + selector + ",\"line-color\":[\"get\",\"unavailable\"],\"line-width\":[\"interpolate\",[\"linear\"],[\"zoom\"],0,8,2,16],\"line-opacity\":{\"type\":\"identity\",\"property\":\"alpha\",\"default\":0.5}" + extra + "}}]}";
}
