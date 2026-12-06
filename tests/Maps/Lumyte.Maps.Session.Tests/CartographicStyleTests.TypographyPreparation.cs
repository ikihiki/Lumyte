using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Verifies shared typography metadata preparation contracts.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Static preparation metadata uses the same bounded typography contract as import.</summary>
    [Fact]
    public void TypographyPreparationMetadata()
    {
        MapLibreTextLayoutOptions defaults = MapLibreStyle.ReadTextLayoutOptions("""{"type":"symbol","layout":{"text-field":"x"}}""");
        Assert.Equal(10, defaults.MaxWidth);
        Assert.Equal(1.2f, defaults.LineHeight);
        Assert.Equal(0, defaults.LetterSpacing);
        Assert.Equal("center", defaults.Justify);
        MapLibreTextLayoutOptions custom = MapLibreStyle.ReadTextLayoutOptions("""{"type":"symbol","layout":{"text-field":["get","name"],"text-max-width":0,"text-line-height":2,"text-letter-spacing":-0.5,"text-justify":"right"}}""");
        Assert.Equal(0, custom.MaxWidth);
        Assert.Equal(2, custom.LineHeight);
        Assert.Equal(-0.5f, custom.LetterSpacing);
        Assert.Equal("right", custom.Justify);
    }

    /// <summary>Unsupported metadata fails before a shaping backend could be invoked.</summary>
    /// <param name="json">Invalid or unsupported layer contract.</param>
    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"type\":\"line\",\"layout\":{\"text-field\":\"x\"}}")]
    [InlineData("{\"type\":\"symbol\",\"layout\":{}}")]
    [InlineData("{\"type\":\"symbol\",\"layout\":{\"text-field\":\"x\",\"text-justify\":\"auto\",\"text-variable-anchor\":[\"left\"]}}")]
    public void TypographyPreparationRejectsUnsupported(string json)
        => Assert.Throws<NotSupportedException>(() => MapLibreStyle.ReadTextLayoutOptions(json));

    /// <summary>Static preparation refuses camera or feature typography rather than preparing incorrect snapshots.</summary>
    /// <param name="property">Typography setting requiring a concrete preparation value.</param>
    [Theory]
    [InlineData("text-max-width")]
    [InlineData("text-line-height")]
    [InlineData("text-letter-spacing")]
    [InlineData("text-justify")]
    public void TypographyPreparationRejectsDynamic(string property)
    {
        string json = "{\"type\":\"symbol\",\"layout\":{\"text-field\":\"Cafe\",\"" + property + "\":[\"get\",\"value\"]}}";
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.ReadTextLayoutOptions(json));
    }

    /// <summary>Layer storage and numeric typography bounds apply before preparation.</summary>
    [Fact]
    public void TypographyPreparationBounds()
    {
        Assert.Throws<ArgumentException>(() => MapLibreStyle.ReadTextLayoutOptions(new string(' ', 65537)));
        Assert.Throws<ArgumentException>(() => MapLibreStyle.ReadTextLayoutOptions("""{"type":"symbol","layout":{"text-field":"x","text-max-width":1025}}"""));
        Assert.Throws<ArgumentException>(() => MapLibreStyle.ReadTextLayoutOptions("""{"type":"symbol","layout":{"text-field":"x","text-line-height":0}}"""));
    }

    /// <summary>Layer demand shares token expansion and case transformation with import.</summary>
    /// <param name="field">JSON text-field representation.</param>
    /// <param name="transform">Static transform.</param>
    [Theory]
    [InlineData("\"Cafe\"", "uppercase")]
    [InlineData("[\"concat\",\"CA\",\"FE\"]", "lowercase")]
    [InlineData("\"Cafe\"", "none")]
    public void TypographyLayerDemandSelector(string field, string transform)
    {
        string layer = "{\"type\":\"symbol\",\"layout\":{\"text-field\":" + field + ",\"text-transform\":\"" + transform + "\"}}";
        MapStyleExpression actual = MapLibreStyle.CompileTextLayerField(layer);
        MapStyleExpression expected = MapLibreStyle.CompileTextField(field, transform);
        var feature = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        Assert.Equal(expected.Evaluate(feature, 0), actual.Evaluate(feature, 0));
    }

    /// <summary>Unsupported transform contracts fail before demand evaluation.</summary>
    /// <param name="transform">Unsupported JSON transform.</param>
    [Theory]
    [InlineData("1")]
    [InlineData("null")]
    [InlineData("\"invalid\"")]
    public void TypographyLayerDemandRejectsTransform(string transform)
    {
        string layer = "{\"type\":\"symbol\",\"layout\":{\"text-field\":\"Cafe\",\"text-transform\":" + transform + "}}";
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.CompileTextLayerField(layer));
    }

    /// <summary>Layer collection expands tokens, transforms, deduplicates and retains independent exact strings.</summary>
    [Fact]
    public void TypographyLayerCollection()
    {
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Cafe")]);
        var demand = MapLibreTextDemand.CollectLayer("""{"type":"symbol","layout":{"text-field":"{name}","text-transform":"uppercase"}}""", [feature], [1, 0, 1]);
        Assert.Equal(["CAFE"], demand.Texts);
        Assert.Equal(2, demand.Evaluations);
        Assert.True(demand.NodeEvaluations > 0);
    }

    /// <summary>Camera demand samples use the same expression selector as import.</summary>
    [Fact]
    public void TypographyLayerCameraCollection()
    {
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], []);
        var demand = MapLibreTextDemand.CollectLayer("""{"type":"symbol","layout":{"text-field":["step",["zoom"],"Near",5,"Far"]}}""", [feature], [0, 5]);
        Assert.Equal(["Far", "Near"], demand.Texts);
    }

    /// <summary>Layer collection preserves cancellation and whole-plan execution and memory bounds.</summary>
    [Fact]
    public void TypographyLayerCollectionBounds()
    {
        const string Layer = """{"type":"symbol","layout":{"text-field":"Cafe"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], []);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.CollectLayer(Layer, [feature], [0, 1], maxEvaluations: 1));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.CollectLayer(Layer, [feature], [0], maxPreparationBytes: 1));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.CollectLayer("invalid", [feature], [0], cancellationToken: stop.Token));
    }

    /// <summary>Layer preparation validates the entire demand before calling a shaping backend.</summary>
    [Fact]
    public void TypographyLayerCatalogAtomicDemand()
    {
        const string Layer = """{"type":"symbol","layout":{"text-field":["get","name"],"text-max-width":4,"text-letter-spacing":-0.1}}""";
        var valid = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Cafe")]);
        var invalid = new MapTileFeature(2, MapGeometryType.Point, [], []);
        int calls = 0;
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerCatalog(Layer, [valid, invalid], [0], ["Font"], (text, fonts, size, options, token) =>
        {
            calls++;
            throw new InvalidOperationException("Backend must not run.");
        }));
        Assert.Equal(0, calls);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerCatalog(
            Layer,
            [valid],
            [0],
            ["Font"],
            (text, fonts, size, options, token) =>
        {
            calls++;
            throw new InvalidOperationException("Backend must not run.");
        },
            maxCombinedBytes: 1));
        Assert.Equal(0, calls);
    }

    /// <summary>Shared layer typography reaches the backend only after finite demand deduplication.</summary>
    [Fact]
    public void TypographyLayerCatalogBackendContract()
    {
        const string Layer = """{"type":"symbol","layout":{"text-field":"Cafe","text-max-width":4,"text-line-height":2,"text-letter-spacing":-0.1,"text-justify":"right"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], []);
        int calls = 0;
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.PrepareLayerCatalog(
            Layer,
            [feature, feature],
            [0, 1],
            ["Font"],
            (text, fonts, size, options, token) =>
        {
            calls++;
            Assert.Equal("Cafe", text);
            Assert.Equal(["Font"], fonts);
            Assert.Equal(24, size);
            Assert.Equal(4, options.MaxWidth);
            Assert.Equal(2, options.LineHeight);
            Assert.Equal(-0.1f, options.LetterSpacing);
            Assert.Equal("right", options.Justify);
            throw new OperationCanceledException();
        },
            size: 24));
        Assert.Equal(1, calls);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.PrepareLayerCatalog("invalid", [], [], [], null!, cancellationToken: stop.Token));
    }

    /// <summary>Successful orchestration deduplicates before shaping and retains immutable import metadata.</summary>
    [Fact]
    public void TypographyLayerCatalogSuccess()
    {
        const string Layer = """{"type":"symbol","layout":{"text-field":"{name}","text-transform":"uppercase","text-max-width":4,"text-justify":"right"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Cafe")]);
        string[] fonts = ["Font"];
        int calls = 0;
        MapLibreTextCatalog catalog = MapLibreTextDemand.PrepareLayerCatalog(Layer, [feature, feature], [0, 1], fonts, (text, stack, size, options, token) =>
        {
            calls++;
            Assert.Equal("CAFE", text);
            Assert.Equal(4, options.MaxWidth);
            Assert.Equal("right", options.Justify);
            token.ThrowIfCancellationRequested();
            return Layout(text);
        });
        fonts[0] = "Changed";
        Assert.Equal(1, calls);
        Assert.Equal(["Font"], catalog.Fonts);
        Assert.Equal("CAFE", Assert.Single(catalog.Layouts).Key);
        Assert.Equal(4, catalog.LayoutOptions.MaxWidth);
        Assert.Equal("right", catalog.LayoutOptions.Justify);
    }

    /// <summary>Caller enumeration cannot mutate font metadata after preparation starts.</summary>
    [Fact]
    public void LayerCatalogSnapshotsBeforeDemandEnumeration()
    {
        const string Layer = """{"type":"symbol","layout":{"text-field":"x"}}""";
        string[] fonts = ["Font"];
        IEnumerable<MapTileFeature> Features()
        {
            fonts[0] = "Changed";
            yield return new MapTileFeature(1, MapGeometryType.Point, [], []);
        }

        MapLibreTextCatalog catalog = MapLibreTextDemand.PrepareLayerCatalog(Layer, Features(), [0], fonts, (text, stack, size, options, token) =>
        {
            Assert.Equal("Font", Assert.Single(stack));
            return Layout(text);
        });
        Assert.Equal("Font", Assert.Single(catalog.Fonts));
    }

    /// <summary>Invalid preparation metadata fails before demand enumerators execute.</summary>
    [Fact]
    public void LayerCatalogValidatesBeforeDemandEnumeration()
    {
        const string Layer = """{"type":"symbol","layout":{"text-field":"x"}}""";
        IEnumerable<MapTileFeature> Features() => Enumerable.Range(0, 1).Select<int, MapTileFeature>(_ => throw new InvalidOperationException("Must not enumerate."));

        Assert.Throws<ArgumentOutOfRangeException>(() => MapLibreTextDemand.PrepareLayerCatalog(Layer, Features(), [0], ["Font"], (text, stack, size, options, token) => Layout(text), size: 0));
        Assert.Throws<ArgumentException>(() => MapLibreTextDemand.PrepareLayerCatalog(Layer, Features(), [0], [], (text, stack, size, options, token) => Layout(text)));
        Assert.Throws<ArgumentException>(() => MapLibreTextDemand.PrepareLayerCatalog(Layer, Features(), [0], ["Font"], (text, stack, size, options, token) => Layout(text), maxCombinedBytes: 0));
    }

    /// <summary>Owned layer preparation admits configurable demand capacities before shaping.</summary>
    [Fact]
    public void LayerAtlasDemandPolicies()
    {
        const string Layer = """{"type":"symbol","layout":{"text-field":"x"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], []);
        var atlas = new MapTextDistanceAtlasOptions(64, 64);
        int calls = 0;
        Lumyte.Graphics.Text.TextLayout2D Prepare(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken token)
        {
            calls++;
            return Layout(text);
        }

        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerDistanceAtlas(Layer, [feature], [0, 1], ["Font"], Prepare, atlas, maxEvaluations: 1));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerDistanceAtlas(Layer, [feature], [0], ["Font"], Prepare, atlas, maxPreparationBytes: 1));
        Assert.Throws<ArgumentException>(() => MapLibreTextDemand.PrepareLayerDistanceAtlas(Layer, [feature], [0], ["Font"], Prepare, atlas, maxNodeEvaluations: 0));
        Assert.Equal(0, calls);
        MapLibreTextDistanceAtlas result = MapLibreTextDemand.PrepareLayerDistanceAtlas(Layer, [], [0], ["Font"], Prepare, atlas, maxEvaluations: 1, maxNodeEvaluations: 1, maxPreparationBytes: 131072);
        Assert.Equal(0, result.TextCount);
        Assert.Equal(0, calls);
    }

    /// <summary>Source binding selects ordinal layer names with shared finite work and stop contracts.</summary>
    [Fact]
    public void SourceLayerTextDemand()
    {
        const string Layer = """{"type":"symbol","source":"tiles","source-layer":"labels","filter":["==",["get","kind"],"road"],"layout":{"text-field":"{name}"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("kind", "road"), new("name", "Main")]);
        MapTileLayer[] layers = [new("Labels", 4096, default), new("labels", 4096, [feature]), new("labels", 4096, [feature])];
        var demand = MapLibreTextDemand.CollectSourceLayers(Layer, "tiles", layers, [0]);
        Assert.Equal("Main", Assert.Single(demand.Texts));
        Assert.Equal(2, demand.Evaluations);
        Assert.Throws<ArgumentException>(() => MapLibreTextDemand.CollectSourceLayers(Layer, "other", layers, [0]));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.CollectSourceLayers(Layer, "tiles", layers, [0], maxLayers: 2));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.CollectSourceLayers(Layer, "tiles", layers, [0], maxEvaluations: 1));
        Assert.Throws<ArgumentException>(() => MapLibreTextDemand.CollectSourceLayers(Layer, "tiles", [new("labels", 4096, default)], [0]));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.CollectSourceLayers(Layer, "tiles", layers, [0], cancellationToken: stop.Token));
    }

    /// <summary>Source preparation is atomic across selection failures and supports retry without retained source state.</summary>
    [Fact]
    public void SourceLayerCatalogPreparation()
    {
        const string Layer = """{"type":"symbol","source":"tiles","source-layer":"labels","layout":{"text-field":"{name}","text-transform":"uppercase"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Main")]);
        MapTileLayer[] layers = [new("other", 4096, default), new("labels", 4096, [feature, feature])];
        int calls = 0;
        TextLayout2D Prepare(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken token)
        {
            calls++;
            token.ThrowIfCancellationRequested();
            return Layout(text);
        }

        Assert.Throws<ArgumentException>(() => MapLibreTextDemand.PrepareSourceLayerCatalog(Layer, "wrong", layers, [0], ["Font"], Prepare));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareSourceLayerCatalog(Layer, "tiles", layers, [0], ["Font"], Prepare, maxLayers: 1));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareSourceLayerCatalog(Layer, "tiles", layers, [0], ["Font"], Prepare, maxEvaluations: 1));
        Assert.Equal(0, calls);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.PrepareSourceLayerCatalog(Layer, "tiles", layers, [0], ["Font"], Prepare, cancellationToken: stop.Token));
        for (int attempt = 0; attempt < 2; attempt++)
        {
            MapLibreTextCatalog catalog = MapLibreTextDemand.PrepareSourceLayerCatalog(Layer, "tiles", layers, [0, 1], ["Font"], Prepare);
            Assert.Equal("MAIN", Assert.Single(catalog.Layouts).Key);
        }

        Assert.Equal(2, calls);
    }

    /// <summary>Source-bound fields validate all demand before shaping and remain retryable after backend stop or failure.</summary>
    [Fact]
    public void SourceLayerDistancePreparation()
    {
        const string Layer = """{"type":"symbol","source":"tiles","source-layer":"labels","filter":["==",["get","kind"],"road"],"layout":{"text-field":"{name}"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("kind", "road"), new("name", "x")]);
        MapTileLayer[] layers = [new("other", 4096, default), new("labels", 4096, [feature, feature])];
        var options = new MapTextDistanceAtlasOptions(64, 64);
        int calls = 0;
        TextLayout2D Prepare(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions layout, CancellationToken token)
        {
            calls++;
            token.ThrowIfCancellationRequested();
            return Layout(text);
        }

        Assert.Throws<ArgumentException>(() => MapLibreTextDemand.PrepareSourceLayerDistanceAtlas(Layer, "wrong", layers, [0], ["Font"], Prepare, options));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareSourceLayerDistanceAtlas(Layer, "tiles", layers, [0], ["Font"], Prepare, options, maxLayers: 1));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareSourceLayerDistanceAtlas(Layer, "tiles", layers, [0], ["Font"], Prepare, options, maxEvaluations: 1));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareSourceLayerDistanceAtlas(Layer, "tiles", layers, [0], ["Font"], Prepare, options, maxCombinedBytes: 1));
        Assert.Equal(0, calls);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.PrepareSourceLayerDistanceAtlas(Layer, "tiles", layers, [0], ["Font"], Prepare, options, cancellationToken: stop.Token));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareSourceLayerDistanceAtlas(Layer, "tiles", layers, [0], ["Font"], (text, fonts, size, layout, token) => throw new InvalidOperationException("backend"), options));
        for (int attempt = 0; attempt < 2; attempt++)
        {
            MapLibreTextDistanceAtlas atlas = MapLibreTextDemand.PrepareSourceLayerDistanceAtlas(Layer, "tiles", layers, [0, 1], ["Font"], Prepare, options);
            Assert.Equal(1, atlas.TextCount);
            Assert.True(atlas.FieldCount > 0);
        }

        Assert.Equal(2, calls);
    }

    /// <summary>Eligibility is lazy, half-open and shares bounded demand work accounting.</summary>
    [Fact]
    public void EligibleLayerTextDemand()
    {
        const string Layer = """{"type":"symbol","minzoom":2,"maxzoom":4,"filter":["==",["get","kind"],"road"],"layout":{"text-field":"{name}","text-transform":"uppercase"}}""";
        var road = new MapTileFeature(1, MapGeometryType.Point, [], [new("kind", "road"), new("name", "Main")]);
        var other = new MapTileFeature(2, MapGeometryType.Point, [], [new("kind", "park"), new("name", "Park")]);
        MapStyleExpression selector = MapLibreStyle.CompileEligibleTextLayerField(Layer);
        var demand = MapLibreTextDemand.Collect(selector, [road, other], [1, 2, 3, 4]);
        Assert.Equal("MAIN", Assert.Single(demand.Texts));
        Assert.Equal(8, demand.Evaluations);
        Assert.True(demand.NodeEvaluations > 8);
        Assert.Empty(MapLibreTextDemand.Collect(selector, [road], [1, 4]).Texts);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.Collect(selector, [road], [2], maxNodeEvaluations: 1));
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.CompileEligibleTextLayerField(Layer.Replace("\"minzoom\":2", "\"minzoom\":5", StringComparison.Ordinal)));
    }

    /// <summary>Hidden layers do not evaluate invalid text fields, and legacy filters reject explicitly.</summary>
    [Fact]
    public void EligibleLayerTextVisibility()
    {
        const string Layer = """{"type":"symbol","layout":{"visibility":"none","text-field":["get","missing"]}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], []);
        Assert.Empty(MapLibreTextDemand.Collect(MapLibreStyle.CompileEligibleTextLayerField(Layer), [feature], [0]).Texts);
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.CompileEligibleTextLayerField("""{"type":"symbol","filter":["==","kind","road"],"layout":{"text-field":"x"}}"""));
    }

    /// <summary>Camera visibility and eligibility feed preparation without shaping rejected features.</summary>
    [Fact]
    public void EligibleLayerPreparationPipeline()
    {
        const string Layer = """{"type":"symbol","filter":["==",["get","name"],"x"],"layout":{"visibility":["step",["zoom"],"none",2,"visible"],"text-field":"{name}"}}""";
        var selected = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "x")]);
        var rejected = new MapTileFeature(2, MapGeometryType.Point, [], [new("name", "y")]);
        Assert.Empty(MapLibreTextDemand.CollectLayer(Layer, [selected], [0], applyLayerEligibility: true).Texts);
        Assert.Equal(2, MapLibreTextDemand.CollectLayer(Layer, [selected, rejected], [0]).Texts.Count);
        Assert.Equal("x", Assert.Single(MapLibreTextDemand.CollectLayer(Layer, [selected, rejected], [0, 2], applyLayerEligibility: true).Texts));
        int calls = 0;
        MapLibreTextCatalog catalog = MapLibreTextDemand.PrepareLayerCatalog(
            Layer,
            [rejected, selected],
            [0, 2],
            ["Font"],
            (text, fonts, size, options, token) =>
            {
                calls++;
                Assert.Equal("x", text);
                return Layout(text);
            },
            applyLayerEligibility: true);
        Assert.Equal(1, calls);
        Assert.Single(catalog.Layouts);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreTextDemand.CollectLayer("invalid", [], [], cancellationToken: stop.Token, applyLayerEligibility: true));
    }

    /// <summary>Camera visibility rejects invalid results and feature dependencies before shaping.</summary>
    [Fact]
    public void EligibleLayerVisibilityFailures()
    {
        const string Layer = """{"type":"symbol","layout":{"visibility":["step",["zoom"],"visible",2,"invalid"],"text-field":"x"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], []);
        Assert.Equal("x", Assert.Single(MapLibreTextDemand.CollectLayer(Layer, [feature], [0], applyLayerEligibility: true).Texts));
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.CollectLayer(Layer, [feature], [2], applyLayerEligibility: true));
        Assert.Throws<NotSupportedException>(() => MapLibreStyle.CompileEligibleTextLayerField("""{"type":"symbol","layout":{"visibility":["get","state"],"text-field":"x"}}"""));
    }

    /// <summary>Legacy existence demand preserves null, missing, identifier and geometry semantics under logical composition.</summary>
    [Fact]
    public void LegacyExistenceDemand()
    {
        var present = new MapTileFeature(1, MapGeometryType.Point, [], [new("flag", false)]);
        var absent = new MapTileFeature(2, MapGeometryType.Point, [], []);
        foreach (string key in new[] { "flag", "$id", "$type" })
        {
            foreach (string op in new[] { "has", "!has" })
            {
                string layer = """{"type":"symbol","filter":["all",FILTER,true],"layout":{"text-field":"x"}}"""
                    .Replace("FILTER", System.Text.Json.JsonSerializer.Serialize(new[] { op, key }), StringComparison.Ordinal);
                foreach (MapTileFeature feature in new[] { present, absent })
                {
                    bool exists = key != "flag" || feature == present;
                    bool expected = op == "has" ? exists : !exists;
                    Assert.Equal(expected, MapLibreTextDemand.CollectLayer(layer, [feature], [0], applyLayerEligibility: true).Texts.Count == 1);
                }
            }
        }

        foreach (string filter in new[] { """["has","$unknown"]""", """["!has","flag",1]""", """["has"]""" })
        {
            string layer = """{"type":"symbol","filter":FILTER,"layout":{"text-field":"x"}}""".Replace("FILTER", filter, StringComparison.Ordinal);
            Assert.Throws<NotSupportedException>(() => MapLibreStyle.CompileEligibleTextLayerField(layer));
        }
    }
}
