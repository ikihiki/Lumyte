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
}
