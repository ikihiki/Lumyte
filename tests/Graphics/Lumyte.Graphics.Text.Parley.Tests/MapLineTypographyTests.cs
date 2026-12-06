using Lumyte.Maps;
using Xunit;

namespace Lumyte.Graphics.Text.Parley.Tests;

/// <summary>Prepared map typography drives real-font paragraph geometry, not only metadata.</summary>
public sealed class MapLineTypographyTests
{
    /// <summary>Tangent labels center real unequal lines while viewport labels retain paragraph preference.</summary>
    /// <param name="placement">Line placement mode.</param>
    /// <param name="alignment">Rotation plane.</param>
    /// <param name="justify">Requested paragraph preference.</param>
    /// <param name="expected">Effective real-font paragraph preference.</param>
    [Theory]
    [InlineData("line", "map", "left", "center")]
    [InlineData("line-center", "map", "right", "center")]
    [InlineData("line", "auto", "right", "center")]
    [InlineData("line-center", "viewport", "left", "left")]
    [InlineData("line", "viewport", "right", "right")]
    [InlineData("line-center", "viewport", "auto", "center")]
    public void RealFontParagraphUsesResolvedOrientation(string placement, string alignment, string justify, string expected)
    {
        using var engine = new ParleyTextEngine2D();
        string family = TestFonts.Add(engine, "DejaVuSans.ttf");
        string layer = $$$"""
            {"id":"labels","type":"symbol","layout":{"text-field":"ABCD\nA",
            "symbol-placement":"{{{placement}}}","text-rotation-alignment":"{{{alignment}}}",
            "text-justify":"{{{justify}}}","text-max-width":8,"text-line-height":1.5,"text-letter-spacing":-0.05}}
            """;
        const string Text = "ABCD\nA";
        ParleyTextLayout2D? actual = null;
        MapLibreTextCatalog catalog = MapLibreTextDemand.PrepareLayerCatalog(
            layer,
            [new(1, MapGeometryType.LineString, [], [])],
            [0],
            [family],
            (text, _, size, options, token) =>
            {
                token.ThrowIfCancellationRequested();
                Assert.Equal(Text, text);
                Assert.Equal(expected, options.Justify);
                actual = engine.CreateDetailedLayout(text, new()
                {
                    FontFamily = family,
                    FontSize = size,
                    WrappingLength = options.MaxWidth * size,
                    LineHeight = options.LineHeight,
                    LetterSpacing = options.LetterSpacing * size,
                    Alignment = Resolve(options.Justify),
                });
                return actual.Layout;
            });
        Assert.NotNull(catalog);
        Assert.NotNull(actual);
        Assert.Equal(2, actual.Layout.LineCount);
        var referenceOptions = new ParleyTextOptions2D
        {
            FontFamily = family,
            FontSize = 16,
            WrappingLength = 128,
            LineHeight = 1.5f,
            LetterSpacing = -0.8f,
            Alignment = Resolve(expected),
        };
        ParleyTextLayout2D reference = engine.CreateDetailedLayout(Text, referenceOptions);
        Assert.Equal(reference.Glyphs.Select(glyph => glyph.Origin), actual.Glyphs.Select(glyph => glyph.Origin));
        Assert.Equal(reference.Layout.Bounds, actual.Layout.Bounds);
        ParleyTextLayout2D other = engine.CreateDetailedLayout(Text, referenceOptions with
        {
            Alignment = expected == "left" ? ParleyTextAlignment2D.End : ParleyTextAlignment2D.Start,
        });
        Assert.NotEqual(other.Glyphs.Last().Origin.X, actual.Glyphs.Last().Origin.X);
    }

    private static ParleyTextAlignment2D Resolve(string justify) => justify switch
    {
        "left" => ParleyTextAlignment2D.Start,
        "right" => ParleyTextAlignment2D.End,
        _ => ParleyTextAlignment2D.Center,
    };
}
