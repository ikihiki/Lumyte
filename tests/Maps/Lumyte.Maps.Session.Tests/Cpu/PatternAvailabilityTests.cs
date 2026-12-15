using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared pattern catalogs bind availability once, preserve integer zoom and reject atomically.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Unavailable primary images fall back to known names; later caller changes do not alter availability.</summary>
    /// <param name="type">Prepared pattern kind.</param>
    /// <returns>Image regions at fractional and integer camera zoom.</returns>
    [Theory]
    [InlineData("fill")]
    [InlineData("background")]
    [InlineData("line")]
    public async Task PatternAvailabilityAsync(string type)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2},\"Other\":{\"x\":4,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = manifest.Entries.ToDictionary(pair => pair.Key, pair => new MapPreparedSprite(new(view, sampler), pair.Value));
        const string Policy = "[\"coalesce\",[\"image\",[\"case\",[\">\",[\"zoom\"],1.25],\"Other\",\"missing\"]],[\"image\",\"Road\"]]";
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(LegacyPatternDocument(type, Policy, "1"), "schema", "v1", "osm", sprites);
        sprites.Clear();
        foreach (double zoom in new[] { 1.5, 2 })
        {
            PaintGraph2D paint = (await ResolvePolicyPaintAsync(style.Layers[0], type, GradientContent(null).Layers[0].Features[0], zoom))!;
            Rect2D region = paint.Root is ImagePaintNode2D image ? image.Pattern.Source : Assert.IsType<PolylineImagePaintNode2D>(paint.Root).Pattern.Source;
            Assert.Equal(zoom == 1.5 ? 0 : 4, region.X);
        }
    }

    /// <summary>Invalid later name types or small selector reservations leave no background or earlier primitive commands.</summary>
    /// <param name="type">Prepared pattern kind.</param>
    /// <param name="budget">Whether to reject the recording budget instead of a name type.</param>
    /// <returns>No canvas writes on rejection.</returns>
    [Theory]
    [InlineData("fill", false)]
    [InlineData("line", false)]
    [InlineData("background", true)]
    public async Task PatternAvailabilityAtomicAsync(string type, bool budget)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = new Dictionary<string, MapPreparedSprite> { ["Road"] = new(new(view, sampler), manifest.Entries["Road"]) };
        string selector = budget ? "[\"image\",\"Road\"]" : "[\"image\",[\"get\",\"name\"]]";
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(LegacyPatternDocument(type, selector, "1"), "schema", "v1", "osm", sprites);
        var good = new MapTileFeature(1, type == "fill" ? MapGeometryType.Polygon : MapGeometryType.LineString, [new([new(256, 384), new(768, 384), new(768, 640), new(256, 640)], false)], [new("name", "Road")]);
        MapTileFeature bad = good with { Attributes = [new("name", 1)] };
        var content = new MapTileContent([new("roads", 1024, [good, bad])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), budget ? new() { MaxRecordingCpuBytes = 8192 } : null, content: content);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }
}
