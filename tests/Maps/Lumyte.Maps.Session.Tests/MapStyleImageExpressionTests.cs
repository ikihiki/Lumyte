using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Explicit bounded image-name availability without fetching or owning any image resource.</summary>
public sealed class MapStyleImageExpressionTests
{
    private static readonly MapTileFeature _feature = new(1, MapGeometryType.Point, [], [new("name", "Road")]);

    /// <summary>Available image results preserve their distinct type, name and immutable catalog context.</summary>
    [Fact]
    public void BoundImageSnapshots()
    {
        var names = new List<string> { "Road" };
        var expression = MapStyleExpression.ParseImageSelector("[\"image\",[\"get\",\"name\"]]");
        MapStyleExpression bound = expression.WithAvailableImages(names);
        names.Clear();
        MapStyleResolvedImage image = Assert.IsType<MapStyleResolvedImage>(bound.Evaluate(_feature, 0));
        Assert.Equal("Road", image.Name);
        Assert.True(image.Available);
        Assert.False(Assert.IsType<MapStyleResolvedImage>(expression.Evaluate(_feature, 0)).Available);
        Assert.True(bound.HasImageExpressions);
        Assert.False(bound.IsFeatureConstant);
        Assert.False(bound.IsLineProgressOnly);
    }

    /// <summary>Coalesce skips unavailable images lazily and preserves the pinned all-missing/empty-image cases.</summary>
    /// <param name="json">Image selection expression.</param>
    /// <param name="expected">Expected selected name or null.</param>
    /// <param name="typed">Whether the result is a resolved image rather than a string fallback.</param>
    [Theory]
    [InlineData("[\"coalesce\",[\"image\",\"missing\"],[\"image\",\"Road\"]]", "Road", true)]
    [InlineData("[\"coalesce\",[\"image\",\"Road\"],[\"image\",[\"/\",1,0]]]", "Road", true)]
    [InlineData("[\"coalesce\",[\"image\",\"first\"],[\"image\",\"last\"]]", "first", false)]
    [InlineData("[\"coalesce\",[\"image\",\"first\"],null]", null, false)]
    [InlineData("[\"image\",\"\"]", null, false)]
    [InlineData("[\"to-string\",[\"image\",\"Road\"]]", "Road", false)]
    [InlineData("[\"typeof\",[\"image\",\"Road\"]]", "resolvedImage", false)]
    [InlineData("[\"typeof\",[\"image\",\"missing\"]]", "resolvedImage", false)]
    public void ImageCoalesceSemantics(string json, string? expected, bool typed)
    {
        object? result = MapStyleExpression.ParseImageSelector(json).WithAvailableImages(["Road"]).Evaluate(_feature, 0);
        if (typed)
        {
            MapStyleResolvedImage image = Assert.IsType<MapStyleResolvedImage>(result);
            Assert.Equal(expected, image.Name);
            Assert.True(image.Available);
        }
        else
        {
            Assert.Equal(expected, result);
        }
    }

    /// <summary>Explicit contexts, typed names, snapshot capacity and per-evaluation image allocations remain bounded.</summary>
    [Fact]
    public void ImageContextAndExecutionBounds()
    {
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("[\"image\",\"Road\"]"));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseLineGradient("[\"image\",\"Road\"]"));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseImageSelector("[\"line-progress\"]"));
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.ParseImageSelector("[\"image\",2]").Evaluate(_feature, 0));
        var expression = MapStyleExpression.ParseImageSelector("[\"image\",\"Road\"]");
        Assert.Throws<ArgumentException>(() => expression.WithAvailableImages(Enumerable.Repeat("Road", 4097)));
        Assert.Throws<ArgumentException>(() => expression.WithAvailableImages([new string('x', 514)]));
        string requests = "[\"coalesce\"," + string.Join(",", Enumerable.Range(0, 65).Select(index => "[\"image\",\"absent" + index + "\"]")) + "]";
        Assert.Throws<InvalidOperationException>(() => MapStyleExpression.ParseImageSelector(requests).Evaluate(_feature, 0));
        string literal = "[\"literal\",[\"image\",\"Road\"]]";
        Assert.False(MapStyleExpression.Parse(literal).HasImageExpressions);
    }
}
