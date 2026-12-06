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
    [InlineData("[\"get\",\"transform\"]")]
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
}
