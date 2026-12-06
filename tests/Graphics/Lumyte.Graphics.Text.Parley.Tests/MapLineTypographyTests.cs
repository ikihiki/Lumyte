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

    /// <summary>Map em measurements reach native wrapping, line height and signed glyph spacing.</summary>
    /// <param name="width">Wrapping width in em, with zero disabling wrapping.</param>
    /// <param name="height">Line height multiplier.</param>
    /// <param name="spacing">Signed glyph spacing in em.</param>
    [Theory]
    [InlineData(0, 1, -0.05f)]
    [InlineData(0, 2, 0.1f)]
    [InlineData(4, 1, -0.05f)]
    [InlineData(4, 2, 0.1f)]
    [InlineData(8, 1.5f, -0.05f)]
    [InlineData(8, 2, 0.1f)]
    public void RealFontMapMeasurements(float width, float height, float spacing)
    {
        using var engine = new ParleyTextEngine2D();
        string family = TestFonts.Add(engine, "DejaVuSans.ttf");
        string layer = FormattableString.Invariant($$$"""
            {"id":"labels","type":"symbol","layout":{"text-field":"alpha beta gamma delta",
            "text-size":20,"text-max-width":{{{width}}},"text-line-height":{{{height}}},
            "text-letter-spacing":{{{spacing}}},"text-justify":"left"}}
            """);
        ParleyTextLayout2D? actual = null;
        _ = MapLibreTextDemand.PrepareLayerCatalog(
            layer,
            [new(1, MapGeometryType.Point, [], [])],
            [0],
            [family],
            (text, _, size, options, token) =>
            {
                token.ThrowIfCancellationRequested();
                actual = engine.CreateDetailedLayout(text, new()
                {
                    FontFamily = family,
                    FontSize = size,
                    WrappingLength = options.MaxWidth == 0 ? float.PositiveInfinity : options.MaxWidth * size,
                    LineHeight = options.LineHeight,
                    LetterSpacing = options.LetterSpacing * size,
                    Alignment = Resolve(options.Justify),
                });
                return actual.Layout;
            },
            size: 20);
        Assert.NotNull(actual);
        var referenceOptions = new ParleyTextOptions2D
        {
            FontFamily = family,
            FontSize = 20,
            WrappingLength = width == 0 ? float.PositiveInfinity : width * 20,
            LineHeight = height,
            LetterSpacing = spacing * 20,
            Alignment = ParleyTextAlignment2D.Start,
        };
        ParleyTextLayout2D reference = engine.CreateDetailedLayout("alpha beta gamma delta", referenceOptions);
        Assert.Equal(reference.Glyphs.Select(glyph => glyph.Origin), actual.Glyphs.Select(glyph => glyph.Origin));
        Assert.Equal(reference.Layout.Bounds, actual.Layout.Bounds);
        if (width == 0)
        {
            Assert.Equal(1, actual.Layout.LineCount);
        }
        else
        {
            Assert.True(actual.Layout.LineCount > 1);
            ParleyTextLayout2D otherHeight = engine.CreateDetailedLayout("alpha beta gamma delta", referenceOptions with { LineHeight = height + 1 });
            Assert.NotEqual(otherHeight.Glyphs.Last().Origin.Y, actual.Glyphs.Last().Origin.Y);
        }

        ParleyTextLayout2D otherSpacing = engine.CreateDetailedLayout("alpha beta gamma delta", referenceOptions with { LetterSpacing = 0 });
        Assert.NotEqual(otherSpacing.Glyphs[1].Origin.X, actual.Glyphs[1].Origin.X);
    }

    /// <summary>Dynamic case selection shapes distinct real glyphs before recording.</summary>
    /// <param name="input">Feature text before case mapping.</param>
    /// <param name="upper">Expected uppercase demand.</param>
    /// <param name="lower">Expected lowercase demand.</param>
    [Theory]
    [InlineData("Alpha Beta", "ALPHA BETA", "alpha beta")]
    [InlineData("École Café", "ÉCOLE CAFÉ", "école café")]
    [InlineData("Αλφα", "ΑΛΦΑ", "αλφα")]
    [InlineData("Москва", "МОСКВА", "москва")]
    [InlineData("Ångström", "ÅNGSTRÖM", "ångström")]
    [InlineData("Ñandú", "ÑANDÚ", "ñandú")]
    public void DynamicCaseShapesRealGlyphs(string input, string upper, string lower)
    {
        using var engine = new ParleyTextEngine2D();
        string family = TestFonts.Add(engine, "DejaVuSans.ttf");
        const string Layer = """
            {"id":"labels","type":"symbol","layout":{"text-field":"{name}",
            "text-transform":["step",["zoom"],"uppercase",1,"lowercase"],
            "text-max-width":0,"text-justify":"left"}}
            """;
        var shaped = new Dictionary<string, ParleyTextLayout2D>(StringComparer.Ordinal);
        _ = MapLibreTextDemand.PrepareLayerCatalog(
            Layer,
            [new(1, MapGeometryType.Point, [], [new("name", input)])],
            [0, 1, 2],
            [family],
            (text, _, size, options, token) =>
            {
                token.ThrowIfCancellationRequested();
                Assert.True(text == upper || text == lower);
                Assert.False(shaped.ContainsKey(text));
                ParleyTextLayout2D layout = engine.CreateDetailedLayout(text, new()
                {
                    FontFamily = family,
                    FontSize = size,
                    WrappingLength = float.PositiveInfinity,
                    Alignment = Resolve(options.Justify),
                    LineHeight = options.LineHeight,
                    LetterSpacing = options.LetterSpacing * size,
                });
                shaped.Add(text, layout);
                return layout.Layout;
            });
        Assert.Equal(2, shaped.Count);
        foreach (string text in new[] { upper, lower })
        {
            ParleyTextLayout2D reference = engine.CreateDetailedLayout(text, new()
            {
                FontFamily = family,
                FontSize = 16,
                WrappingLength = float.PositiveInfinity,
                Alignment = ParleyTextAlignment2D.Start,
                LineHeight = 1.2f,
            });
            Assert.Equal(reference.Glyphs, shaped[text].Glyphs);
            Assert.Equal(reference.Layout.Bounds, shaped[text].Layout.Bounds);
            Assert.All(shaped[text].Glyphs, glyph => Assert.NotEqual(0u, glyph.GlyphId));
        }

        Assert.False(shaped[upper].Glyphs.Select(glyph => glyph.GlyphId)
            .SequenceEqual(shaped[lower].Glyphs.Select(glyph => glyph.GlyphId)));
    }

    private static ParleyTextAlignment2D Resolve(string justify) => justify switch
    {
        "left" => ParleyTextAlignment2D.Start,
        "right" => ParleyTextAlignment2D.End,
        _ => ParleyTextAlignment2D.Center,
    };
}
