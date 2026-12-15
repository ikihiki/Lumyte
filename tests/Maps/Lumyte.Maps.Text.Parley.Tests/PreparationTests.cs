using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Xunit;

namespace Lumyte.Maps.Text.Parley.Tests;

/// <summary>Real native-font preparation independent of the recording lifetime.</summary>
public sealed class PreparationTests
{
    /// <summary>Registered-font shaping feeds owned true-distance generation without retaining native fonts.</summary>
    [Fact]
    public void NativeDistanceAtlasOutlivesEngine()
    {
        MapLibreTextDistanceAtlas atlas;
        using (var engine = new ParleyTextEngine2D())
        {
            string latin = AddFont(engine, "DejaVuSans.ttf");
            string japanese = AddFont(engine, "LumyteSampleJapanese.ttf");
            atlas = MapLibreParleyText.PrepareDistanceAtlas(engine, ["office", "日本語"], ["Map Latin", "Map Japanese"], new Dictionary<string, string> { ["Map Latin"] = latin, ["Map Japanese"] = japanese }, new(256, 128, maxFieldDimension: 128), 20);
        }

        Assert.Equal(2, atlas.TextCount);
        Assert.True(atlas.FieldCount >= 5);
        Assert.Equal(256 * 128 * 4, atlas.Pixels.Length);
        Assert.Equal(0.5f, atlas.Encoding.Contour);
        Assert.Equal(8, atlas.Encoding.DistanceRange);
        Assert.Equal(3, atlas.Encoding.HaloPadding);
        Assert.Contains(atlas.Pixels.Where((_, index) => index % 4 == 3), value => value > 128);
        Assert.All(atlas.Manifest.Entries.Values, entry => Assert.True(entry.IsSdf));
    }

    /// <summary>Explicit justification selects the same physical edge in both paragraph directions.</summary>
    /// <param name="text">A right-to-left or left-to-right sample.</param>
    [Theory]
    [InlineData("שלום\nא")]
    [InlineData("hello\na")]
    public void JustificationUsesPhysicalEdges(string text)
    {
        using var engine = new ParleyTextEngine2D();
        string family = AddFont(engine, "DejaVuSans.ttf");
        var fonts = new Dictionary<string, string> { ["Map"] = family };
        TextLayout2D Shape(string justify) =>
            MapLibreParleyText.Prepare(engine, [text], ["Map"], fonts, 20, new(8, 1.5f, justify: justify)).Layouts[text];

        TextLayout2D left = Shape("left");
        Assert.Equal(2, left.LineCount);
        Assert.True(left.Bounds.X < Shape("right").Bounds.X);
    }

    /// <summary>Wrapping, shaping and fallback produce reusable outlines after native fonts are disposed.</summary>
    [Fact]
    public void NativeCatalogOutlivesEngine()
    {
        MapLibreTextCatalog catalog;
        using (var engine = new ParleyTextEngine2D())
        {
            string latin = AddFont(engine, "DejaVuSans.ttf");
            string japanese = AddFont(engine, "LumyteSampleJapanese.ttf");
            catalog = MapLibreParleyText.Prepare(engine, ["office", "日本語", "a long paragraph with several words to wrap"], ["Map Latin", "Map Japanese"], new Dictionary<string, string> { ["Map Latin"] = latin, ["Map Japanese"] = japanese }, 20, new(4, 1.5f, justify: "left"));
            Assert.True(catalog.Layouts["a long paragraph with several words to wrap"].LineCount > 1);
            Assert.NotEmpty(catalog.Layouts["office"].Geometry);
            Assert.NotEmpty(catalog.Layouts["日本語"].Geometry);
            ParleyTextLayout2D fallback = engine.CreateDetailedLayout("日本語", new() { FontFamily = latin, FallbackFontFamilies = [japanese], FontSize = 20 });
            Assert.All(fallback.Glyphs, glyph =>
            {
                Assert.NotEqual(0u, glyph.GlyphId);
                Assert.Equal(japanese, glyph.FontFamily);
            });
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        foreach (TextGeometry2D geometry in catalog.Layouts["office"].Geometry)
        {
            canvas.FillPath(geometry.Path, geometry.Paint);
        }

        Assert.True(canvas.End().Count > 0);
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"x","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Map Latin","Map Japanese"],"text-size":20,"text-field":"office","text-max-width":4,"text-line-height":1.5,"text-justify":"left"}}]}""";
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "v1", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["x"] = catalog });
        Assert.NotNull(Assert.Single(style.Layers).Label);
    }

    /// <summary>MapLibre em spacing is applied by native shaping and retained in the immutable catalog contract.</summary>
    [Fact]
    public void EmSpacingUsesNativeBackend()
    {
        using var engine = new ParleyTextEngine2D();
        string family = AddFont(engine, "DejaVuSans.ttf");
        var aliases = new Dictionary<string, string> { ["Map"] = family };
        MapLibreTextCatalog normal = MapLibreParleyText.Prepare(engine, ["abcd"], ["Map"], aliases, 20);
        MapLibreTextCatalog spaced = MapLibreParleyText.Prepare(engine, ["abcd"], ["Map"], aliases, 20, new(letterSpacing: 0.15f));
        Assert.Equal(0.15f, spaced.LayoutOptions.LetterSpacing);
        Assert.True(spaced.Layouts["abcd"].AdvanceBounds.Width > normal.Layouts["abcd"].AdvanceBounds.Width + 6);
        MapLibreTextCatalog condensed = MapLibreParleyText.Prepare(engine, ["abcd"], ["Map"], aliases, 20, new(letterSpacing: -0.1f, justify: "left"));
        Assert.Equal(-0.1f, condensed.LayoutOptions.LetterSpacing);
        Assert.True(condensed.Layouts["abcd"].AdvanceBounds.Width < normal.Layouts["abcd"].AdvanceBounds.Width - 4);
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"x","type":"symbol","source":"osm","source-layer":"poi","layout":{"text-font":["Map"],"text-size":20,"text-field":"abcd","text-justify":"auto","text-anchor":"left","text-letter-spacing":-0.1}}]}""";
        Assert.NotNull(Assert.Single(MapLibreStyle.Parse(Json, "schema", "v1", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["x"] = condensed }).Layers).Label);
    }

    /// <summary>Adapter refuses unsupported spacing/missing aliases and observes cancellation before shaping.</summary>
    [Fact]
    public void RejectsUnsupportedPreparation()
    {
        using var engine = new ParleyTextEngine2D();
        string family = AddFont(engine, "DejaVuSans.ttf");
        var aliases = new Dictionary<string, string> { ["Map"] = family };
        Assert.Throws<ArgumentOutOfRangeException>(() => MapLibreParleyText.Prepare(engine, ["word"], ["Map"], aliases, 32, new(letterSpacing: 64)));
        Assert.Throws<ArgumentException>(() => MapLibreParleyText.Prepare(engine, ["word"], ["missing"], aliases));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreParleyText.Prepare(engine, ["word"], ["Map"], aliases, cancellationToken: stopped.Token));
        Assert.Throws<InvalidOperationException>(() => MapLibreParleyText.Prepare(engine, ["word"], ["Map"], aliases, maxSnapshotBytes: 1));
    }

    /// <summary>Source feature demand drives actual native-font shaping and distance generation outside recording.</summary>
    [Fact]
    public void FeatureDemandNativeCatalog()
    {
        MapLibreTextCatalog catalog;
        using (var engine = new ParleyTextEngine2D())
        {
            string latin = AddFont(engine, "DejaVuSans.ttf");
            string japanese = AddFont(engine, "LumyteSampleJapanese.ttf");
            var aliases = new Dictionary<string, string> { ["Map Latin"] = latin, ["Map Japanese"] = japanese };
            MapTileFeature[] features = [new(1, MapGeometryType.Point, [], [new("name", "office")]), new(2, MapGeometryType.Point, [], [new("name", "日本語")])];
            var demand = MapLibreTextDemand.Collect(MapLibreStyle.CompileTextField("\"{name}\""), features, [0, 1]);
            TextLayout2D Shape(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken stop)
                => MapLibreParleyText.Prepare(engine, [text], fonts, aliases, size, options, cancellationToken: stop).Layouts[text];
            catalog = demand.PrepareCatalog(["Map Latin", "Map Japanese"], Shape, size: 20);
        }

        Assert.NotEmpty(catalog.Layouts["office"].Geometry);
        Assert.NotEmpty(catalog.Layouts["日本語"].Geometry);
        var atlas = MapLibreTextDistanceAtlas.Prepare(catalog, new(256, 128, maxFieldDimension: 128));
        Assert.Equal(2, atlas.TextCount);
        Assert.True(atlas.FieldCount >= 5);
    }

    private static string AddFont(ParleyTextEngine2D engine, string file)
    {
        using FileStream stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts", file));
        return engine.AddFont(stream);
    }
}
