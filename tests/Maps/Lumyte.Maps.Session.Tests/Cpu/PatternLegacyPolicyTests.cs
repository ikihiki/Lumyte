using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Image-name functions are discrete while opacity remains independently continuous and typed.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>All three prepared pattern types use integer camera image selection and continuous legacy opacity.</summary>
    /// <param name="type">Pattern layer type.</param>
    /// <returns>Image regions and opacity at fractional and integral zoom.</returns>
    [Theory]
    [InlineData("fill")]
    [InlineData("background")]
    [InlineData("line")]
    public async Task PatternLegacyCameraAsync(string type)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2},\"Other\":{\"x\":4,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = manifest.Entries.ToDictionary(pair => pair.Key, pair => new MapPreparedSprite(new(view, sampler), pair.Value));
        const string Policy = "{\"stops\":[[0,\"Road\"],[1.25,\"Other\"]]}";
        const string Opacity = "{\"stops\":[[0,0.25],[2,0.75]]}";
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(LegacyPatternDocument(type, Policy, Opacity), "schema", "v1", "osm", sprites);
        MapTileFeature feature = GradientContent(null).Layers[0].Features[0];
        foreach (double zoom in new[] { 1.5, 2 })
        {
            PaintGraph2D paint = (await ResolvePolicyPaintAsync(style.Layers[0], type, feature, zoom))!;
            OpacityPaintNode2D alpha = Assert.IsType<OpacityPaintNode2D>(paint.Root);
            Assert.Equal((float)(0.25 + (zoom / 4)), alpha.Opacity);
            Rect2D region = alpha.Child is ImagePaintNode2D image ? image.Pattern.Source : Assert.IsType<PolylineImagePaintNode2D>(alpha.Child).Pattern.Source;
            Assert.Equal(zoom == 1.5 ? 0 : 4, region.X);
        }
    }

    /// <summary>Identity, categorical, interval and composite image-name functions never interpolate strings or coerce attributes.</summary>
    /// <param name="policy">Legacy image-name function.</param>
    /// <param name="expected">Expected sprite name at fractional zoom.</param>
    /// <param name="missing">Whether the feature attributes are absent.</param>
    /// <returns>Typed selection or omitted paint, including integer zoom composite steps.</returns>
    [Theory]
    [InlineData("{\"type\":\"identity\",\"property\":\"name\"}", "Road", false)]
    [InlineData("{\"type\":\"identity\",\"property\":\"rank\",\"default\":\"Other\"}", "Other", false)]
    [InlineData("{\"type\":\"identity\",\"property\":\"name\"}", "", true)]
    [InlineData("{\"type\":\"categorical\",\"property\":\"name\",\"stops\":[[\"Road\",\"Other\"]]}", "Other", false)]
    [InlineData("{\"type\":\"categorical\",\"property\":\"name\",\"stops\":[[\"Road\",\"Other\"]]}", "", true)]
    [InlineData("{\"type\":\"interval\",\"property\":\"name\",\"stops\":[[0,\"Road\"],[3,\"Other\"]],\"default\":\"Other\"}", "Other", false)]
    [InlineData("{\"property\":\"rank\",\"stops\":[[0,\"Road\"],[3,\"Other\"]]}", "Road", false)]
    [InlineData("{\"property\":\"rank\",\"stops\":[[0,\"Road\"],[3,\"Other\"]]}", "", true)]
    [InlineData("{\"type\":\"categorical\",\"property\":\"rank\",\"stops\":[[{\"zoom\":0,\"value\":2},\"Road\"],[{\"zoom\":2,\"value\":2},\"Other\"]]}", "Road", false)]
    public async Task PatternLegacyFeatureFunctionsAsync(string policy, string expected, bool missing)
    {
        using var texture = new RasterTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using var sampler = new RasterSampler();
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2},\"Other\":{\"x\":4,\"y\":0,\"width\":2,\"height\":2}}", 16, 16);
        var sprites = manifest.Entries.ToDictionary(pair => pair.Key, pair => new MapPreparedSprite(new(view, sampler), pair.Value));
        foreach (string type in new[] { "fill", "line" })
        {
            MapStyle style = MapLibreStyle.ParseWithRasterIcons(LegacyPatternDocument(type, policy, "1"), "schema", "v1", "osm", sprites);
            MapTileFeature feature = GradientContent(null).Layers[0].Features[0] with { Attributes = missing ? [] : [new("name", "Road"), new("rank", 2)] };
            PaintGraph2D? paint = await ResolvePolicyPaintAsync(style.Layers[0], type, feature, 1.5);
            if (expected.Length == 0)
            {
                Assert.Null(paint);
            }
            else
            {
                Rect2D region = paint!.Root is ImagePaintNode2D image ? image.Pattern.Source : Assert.IsType<PolylineImagePaintNode2D>(paint.Root).Pattern.Source;
                Assert.Equal(expected == "Road" ? 0 : 4, region.X);
            }
        }
    }

    /// <summary>Mixed outputs/defaults, malformed stops and feature-dependent background selectors reject during import.</summary>
    /// <param name="policy">Unsupported pattern contract.</param>
    [Theory]
    [InlineData("{\"type\":\"identity\",\"property\":\"name\",\"default\":1}")]
    [InlineData("{\"stops\":[],\"default\":null}")]
    [InlineData("{\"stops\":[[0,\"Road\"]],\"default\":null}")]
    [InlineData("{\"stops\":[]}")]
    [InlineData("{\"stops\":[[0,\"Road\"],[1,2]]}")]
    [InlineData("{\"stops\":[[1,\"Road\"],[0,\"Other\"]]}")]
    [InlineData("{\"type\":\"identity\",\"property\":\"name\"}")]
    public void PatternLegacyBackgroundRejection(string policy)
        => Assert.True(Xunit.Record.Exception(() => MapLibreStyle.ParseWithRasterIcons(LegacyPatternDocument("background", policy, "1"), "schema", "v1", "osm", new Dictionary<string, MapPreparedSprite>())) is ArgumentException or NotSupportedException);

    /// <summary>Generated image functions reject oversized repeated names/defaults and stop tables before expansion.</summary>
    /// <param name="mode">Bounded preparation contract to violate.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PatternLegacyPreparationBounds(int mode)
    {
        string policy = mode switch
        {
            0 => "{\"stops\":[[0,\"" + new string('x', 514) + "\"]]}",
            1 => "{\"type\":\"identity\",\"property\":\"name\",\"default\":\"" + new string('x', 514) + "\"}",
            2 => "{\"base\":-1,\"stops\":[[0,\"Road\"]]}",
            _ => "{\"stops\":[" + string.Join(",", Enumerable.Range(0, 4097).Select(index => "[" + index + ",\"Road\"]")) + "]}",
        };
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.ParseWithRasterIcons(LegacyPatternDocument("fill", policy, "1"), "schema", "v1", "osm", new Dictionary<string, MapPreparedSprite>()));
    }

    private static string LegacyPatternDocument(string type, string policy, string opacity) => "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pattern\",\"type\":\"" + type + "\"" + (type == "background" ? string.Empty : ",\"source\":\"osm\",\"source-layer\":\"roads\"") + ",\"paint\":{\"" + type + "-pattern\":" + policy + ",\"" + type + "-opacity\":" + opacity + "}}]}";

    private static async Task<PaintGraph2D?> ResolvePolicyPaintAsync(MapStyleLayer layer, string type, MapTileFeature feature, double zoom)
    {
        if (type == "background")
        {
            return layer.ResolveBackgroundPattern(new(0, 0, zoom), new(256, 256));
        }

        if (type == "fill")
        {
            return layer.ResolveFillPattern(feature, new(0, 0, zoom), new(256, 256));
        }

        var content = new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([layer], content: content);
        scene.Map.SetCamera(new(0, 0, zoom));
        return GradientStrokes(scene).FirstOrDefault()?.Paint;
    }
}
