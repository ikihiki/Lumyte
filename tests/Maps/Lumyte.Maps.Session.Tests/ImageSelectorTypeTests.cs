using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Known image-selector branch types reject at preparation; conditionals coerce names in resolved-image context.</summary>
public sealed class ImageSelectorTypeTests
{
    private static readonly MapTileFeature _feature = new(1, MapGeometryType.Point, [], [new("name", "Other")]);

    /// <summary>Conditional string outputs become unavailable images so an outer coalesce can select a prepared fallback.</summary>
    /// <param name="json">Explicit resolved-image selector with conditional name branches.</param>
    [Theory]
    [InlineData("[\"coalesce\",[\"case\",false,[\"image\",\"Road\"],\"Other\"],[\"image\",\"Road\"]]")]
    [InlineData("[\"coalesce\",[\"step\",[\"zoom\"],[\"image\",\"Road\"],1,\"Other\"],[\"image\",\"Road\"]]")]
    [InlineData("[\"coalesce\",[\"match\",[\"get\",\"name\"],\"Road\",[\"image\",\"Road\"],\"Other\"],[\"image\",\"Road\"]]")]
    [InlineData("[\"coalesce\",[\"case\",false,[\"image\",\"Road\"],[\"get\",\"name\"]],[\"image\",\"Road\"]]")]
    [InlineData("[\"let\",\"fallback\",\"Other\",[\"coalesce\",[\"case\",false,[\"image\",\"Road\"],[\"var\",\"fallback\"]],[\"image\",\"Road\"]]]")]
    public void ImageContextCoercion(string json)
    {
        MapStyleResolvedImage image = Assert.IsType<MapStyleResolvedImage>(MapStyleExpression.ParseImageSelector(json).WithAvailableImages(["Road"]).Evaluate(_feature, 2));
        Assert.True(image.Available);
        Assert.Equal("Road", image.Name);
    }

    /// <summary>Coalesce itself preserves its distinct bare-string fallback rule instead of wrapping every name in image.</summary>
    [Fact]
    public void ImageCoalesceStringAndKnownBranch()
    {
        Assert.Equal("Other", MapStyleExpression.ParseImageSelector("[\"coalesce\",[\"image\",\"missing\"],\"Other\"]").WithAvailableImages(["Road"]).Evaluate(_feature, 0));
        MapStyleResolvedImage image = Assert.IsType<MapStyleResolvedImage>(MapStyleExpression.ParseImageSelector("[\"case\",false,[\"image\",\"Road\"],\"Other\"]").WithAvailableImages(["Other"]).Evaluate(_feature, 0));
        Assert.Equal("Other", image.Name);
        Assert.True(image.Available);
    }

    /// <summary>Known malformed argument/branch types cannot hide behind an available or unreachable image branch.</summary>
    /// <param name="json">Statically incompatible selector.</param>
    [Theory]
    [InlineData("[\"image\",2]")]
    [InlineData("[\"image\",false]")]
    [InlineData("[\"image\",null]")]
    [InlineData("[\"image\",[\"literal\",[\"Road\"]]]")]
    [InlineData("[\"image\",[\"case\",true,\"Road\",2]]")]
    [InlineData("[\"let\",\"name\",2,[\"image\",[\"var\",\"name\"]]]")]
    [InlineData("[\"coalesce\",[\"image\",\"Road\"],[\"image\",2]]")]
    [InlineData("[\"coalesce\",[\"image\",\"missing\"],null]")]
    [InlineData("[\"coalesce\",null,[\"image\",\"Road\"]]")]
    [InlineData("[\"coalesce\",\"Other\",[\"image\",\"Road\"]]")]
    [InlineData("[\"case\",true,\"Other\",[\"image\",\"Road\"]]")]
    [InlineData("[\"case\",true,[\"image\",\"Road\"],false]")]
    [InlineData("[\"case\",1,[\"image\",\"Road\"],[\"image\",\"Other\"]]")]
    [InlineData("[\"step\",false,[\"image\",\"Road\"],1,\"Other\"]")]
    [InlineData("[\"step\",[\"zoom\"],[\"image\",\"Road\"],1,2]")]
    [InlineData("[\"interpolate\",[\"linear\"],[\"zoom\"],0,[\"image\",\"Road\"],1,[\"image\",\"Other\"]]")]
    public void ImageKnownTypeRejection(string json)
        => Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseImageSelector(json));

    /// <summary>Unknown feature values remain runtime checked and literal data containing operator-like strings is not traversed.</summary>
    [Fact]
    public void ImageDynamicAndLiteralBoundaries()
    {
        var expression = MapStyleExpression.ParseImageSelector("[\"image\",[\"get\",\"name\"]]");
        Assert.Equal("Other", Assert.IsType<MapStyleResolvedImage>(expression.Evaluate(_feature, 0)).Name);
        Assert.Throws<InvalidOperationException>(() => expression.Evaluate(_feature with { Attributes = [new("name", 2)] }, 0));
        string literal = "[\"literal\",[\"image\",2]]";
        Assert.False(MapStyleExpression.ParseImageSelector(literal).HasImageExpressions);
        Assert.Equal("image", Assert.IsAssignableFrom<IReadOnlyList<object?>>(MapStyleExpression.ParseImageSelector(literal).Evaluate(_feature, 0))[0]);
    }
}
