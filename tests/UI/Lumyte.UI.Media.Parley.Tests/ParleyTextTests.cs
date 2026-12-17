using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Xunit;
using TextWidget = Lumyte.UI.Media.Compose.Definitions.Text;

namespace Lumyte.UI.Media.Parley.Tests;

/// <summary>Exercises real registered fonts through the display-only adapter and UI layout.</summary>
[Trait("Execution", "Integration")]
public sealed class ParleyTextTests
{
    private const string Paragraph = "office AV wrapping words across several lines of real outlined text";

    /// <summary>Checks wrapping, zero width and completed snapshot independence from native owners.</summary>
    [Fact]
    public void RealFontWrapsAndSnapshotRendersAfterEngineDisposal()
    {
        TextLayout2D snapshot;
        using (var engine = new ParleyTextEngine2D())
        {
            string family = RegisterFont(engine);
            var provider = new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 20 });
            TextLayout2D wide = provider.CreateLayout(Paragraph, float.PositiveInfinity);
            snapshot = provider.CreateLayout(Paragraph, 110);
            Assert.True(snapshot.LineCount > wide.LineCount);
            Assert.True(snapshot.AdvanceBounds.Height > wide.AdvanceBounds.Height);
            Assert.NotEmpty(snapshot.Geometry);
            TextLayout2D empty = provider.CreateLayout(Paragraph, 0);
            Assert.Equal(Paragraph, empty.Text);
            Assert.Equal(0, empty.AdvanceBounds.Width);
            Assert.Equal(0, empty.AdvanceBounds.Height);
            Assert.Empty(empty.Drawings);
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.DrawText(snapshot);
        Assert.True(canvas.End().Count > 0);
    }

    /// <summary>Theme foreground is carried into actual shaped glyph paints.</summary>
    [Fact]
    public void ForegroundReachesNativeTextPaint()
    {
        using var engine = new ParleyTextEngine2D();
        string family = RegisterFont(engine);
        var provider = new ParleyTextLayoutProvider(engine, new() { FontFamily = family });
        var color = new Lumyte.Mathematics.Colors.SRgba<float>(0.8f, 0.1f, 0.3f, 1);
        TextLayout2D layout = provider.CreateLayout("Theme", 200, new() { Foreground = color });
        TextGeometry2D[] glyphs = layout.Drawings.OfType<TextGeometry2D>().ToArray();
        Assert.NotEmpty(glyphs);
        Assert.All(glyphs, glyph => Assert.Equal(color, Assert.IsType<SolidPaintNode2D>(glyph.Paint.Root).Color));
    }

    /// <summary>Checks invalid widths before native shaping.</summary>
    /// <param name="width">The invalid maximum width.</param>
    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.NegativeInfinity)]
    public void InvalidWidthsAreRejected(float width)
    {
        using var engine = new ParleyTextEngine2D();
        var provider = new ParleyTextLayoutProvider(engine);
        Assert.Throws<ArgumentOutOfRangeException>(() => provider.CreateLayout("text", width));
        Assert.Throws<ArgumentNullException>(() => provider.CreateLayout(null!, 20));
    }

    /// <summary>Checks all supplied mutable options lists are captured at construction.</summary>
    [Fact]
    public void SuppliedOptionsListsAreCopied()
    {
        using var engine = new ParleyTextEngine2D();
        string family = RegisterFont(engine);
        var fallback = new List<string> { family };
        var features = new List<ParleyFontFeature2D> { new("liga", 0) };
        var variations = new List<ParleyFontVariation2D> { new("wght", 400) };
        var runs = new List<ParleyTextRun2D> { new() { Start = 0, End = 6, FontSize = 30 } };
        var options = new ParleyTextOptions2D
        {
            FontFamily = family,
            FontSize = 20,
            WrappingLength = 1,
            FallbackFontFamilies = fallback,
            FontFeatures = features,
            FontVariations = variations,
            TextRuns = runs,
        };
        var provider = new ParleyTextLayoutProvider(engine, options);
        TextLayout2D before = provider.CreateLayout(Paragraph, 180);
        fallback[0] = "unregistered family";
        features[0] = new("bad", 1);
        variations[0] = new("bad", float.NaN);
        runs[0] = new() { Start = -1, End = -2 };
        TextLayout2D after = provider.CreateLayout(Paragraph, 180);
        Assert.Equal(before.AdvanceBounds, after.AdvanceBounds);
        Assert.Equal(before.LineCount, after.LineCount);
        Assert.Equal(before.Geometry.Count, after.Geometry.Count);
        Assert.True(before.LineCount < Paragraph.Length);
    }

    /// <summary>Checks failed font registration and missing-font layout can be retried with explicit fonts.</summary>
    [Fact]
    public void FontFailureCanRetryAndBorrowedEngineRemainsUsable()
    {
        var engine = new ParleyTextEngine2D();
        try
        {
            var provider = new ParleyTextLayoutProvider(engine);
            Assert.ThrowsAny<Exception>(() => engine.AddFont(new byte[] { 1, 2, 3 }));
            Assert.ThrowsAny<Exception>(() => provider.CreateLayout(Paragraph, 100));
            RegisterFont(engine);
            TextLayout2D layout = provider.CreateLayout(Paragraph, 100);
            Assert.NotEmpty(layout.Geometry);
            using (var surface = new UiSurface(Lumyte.UI.Media.UiTextContext.Provide(provider, new TextWidget { Value = Paragraph })))
            {
                surface.SetViewport(new(120, 200));
                surface.UpdateLayout();
            }

            Assert.NotEmpty(provider.CreateLayout("still borrowed", 200).Geometry);
            engine.Dispose();
            Assert.Throws<ObjectDisposedException>(() => provider.CreateLayout("disposed", 100));
            Assert.Empty(provider.CreateLayout("zero", 0).Drawings);
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.DrawText(layout);
            Assert.True(canvas.End().Count > 0);
        }
        finally
        {
            engine.Dispose();
        }
    }

    /// <summary>Checks one layout call per effective width and no shaping from getters or drawing.</summary>
    [Fact]
    public void FinalWidthDeterminesHeightInOnePassAndDrawingDoesNotShape()
    {
        using var engine = new ParleyTextEngine2D();
        string family = RegisterFont(engine);
        var provider = new CountingProvider(new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 20 }));
        TextWidget text = Lumyte.UI.Media.UiTextContext.Provide(provider, Lumyte.UI.Media.Compose.Text(value: Paragraph, width: 100));
        using var surface = new UiSurface(Lumyte.UI.CoreCompose.Stack()[text]);
        surface.SetViewport(new(300, 500));
        surface.UpdateLayout();
        TextElement element = Assert.IsType<TextElement>(Assert.Single(surface.RootElement.Children));
        Assert.Equal(1, provider.Calls);
        Assert.Equal(100, provider.Width);
        Assert.Equal(element.CurrentLayout!.AdvanceBounds.Height, element.ContentSize.Y);
        Assert.True(element.CurrentLayout.LineCount > 1);
        surface.UpdateLayout();
        for (int i = 0; i < 2; i++)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            surface.Record(canvas);
            Assert.True(canvas.End().Count > 0);
            Assert.NotNull(element.CurrentLayout);
        }

        Assert.Equal(1, provider.Calls);
        UiAutomationNode node = Assert.Single(surface.CaptureAutomationSnapshot().Nodes, node => node.Role == UiRole.Text);
        Assert.Equal(UiAutomationActions.None, node.Actions);
    }

    /// <summary>Checks a failed provider call never replaces the last successful snapshot and retries cleanly.</summary>
    [Fact]
    public void ProviderFailurePreservesSnapshotAndRetries()
    {
        using var engine = new ParleyTextEngine2D();
        RegisterFont(engine);
        var provider = new CountingProvider(new ParleyTextLayoutProvider(engine));
        using var surface = new UiSurface(Lumyte.UI.CoreCompose.Stack()[Lumyte.UI.Media.UiTextContext.Provide(provider, Lumyte.UI.Media.Compose.Text(value: Paragraph))]);
        surface.SetViewport(new(200, 500));
        surface.UpdateLayout();
        TextElement element = Assert.IsType<TextElement>(Assert.Single(surface.RootElement.Children));
        TextLayout2D? previous = element.CurrentLayout;
        provider.Fail = true;
        surface.SetViewport(new(90, 500));
        Assert.ThrowsAny<Exception>(() => surface.UpdateLayout());
        Assert.Same(previous, element.CurrentLayout);
        provider.Fail = false;
        surface.UpdateLayout();
        Assert.NotSame(previous, element.CurrentLayout);
        Assert.Equal(3, provider.Calls);
        Assert.True(element.CurrentLayout!.AdvanceBounds.Height > previous!.AdvanceBounds.Height);
    }

    /// <summary>Checks provider and value validation occurs before mounting.</summary>
    [Fact]
    public void MissingProviderAndNullValueAreRejected()
    {
        Assert.Throws<InvalidOperationException>(() => new UiSurface(new TextWidget()));
        using var engine = new ParleyTextEngine2D();
        Assert.Throws<ArgumentNullException>(() => new UiSurface(Lumyte.UI.Media.UiTextContext.Provide(new ParleyTextLayoutProvider(engine), new TextWidget { Value = null! })));
    }

    /// <summary>Font scopes inherit, override locally and update retained text without a wrapper node.</summary>
    [Fact]
    public void ScopedFontsInheritOverrideAndReflowRetainedText()
    {
        using var engine = new ParleyTextEngine2D();
        string family = RegisterFont(engine);
        var small = new CountingProvider(new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 12 }));
        var large = new CountingProvider(new ParleyTextLayoutProvider(engine, new() { FontFamily = family, FontSize = 30 }));
        Widget Build(ITextLayoutProvider font) => UiTextContext.Provide(font, CoreCompose.Stack()[Compose.Text(value: "Inherited"), UiTextContext.Provide(small, Compose.Text(value: "Override"))]);
        using var surface = new UiSurface(Build(large));
        surface.SetViewport(new(300, 200));
        surface.UpdateLayout();
        UiElement root = surface.RootElement;
        TextElement first = Assert.IsType<TextElement>(root.Children[0]);
        TextElement second = Assert.IsType<TextElement>(root.Children[1]);
        Assert.Equal(first.CurrentLayout!.AdvanceBounds.Height, second.CurrentLayout!.AdvanceBounds.Height);
        Assert.Equal(1, large.Calls);
        Assert.Equal(1, small.Calls);
        surface.Rebuild(Build(small));
        surface.UpdateLayout();
        Assert.Same(root, surface.RootElement);
        Assert.Same(first, root.Children[0]);
        Assert.Same(second, root.Children[1]);
        Assert.Equal(first.CurrentLayout!.AdvanceBounds.Height, second.CurrentLayout!.AdvanceBounds.Height);
        Assert.Equal(2, root.Children.Count);
    }

    /// <summary>The public declaration no longer contains a per-node layout provider.</summary>
    [Fact]
    public void TextDeclarationHasNoLayoutProviderProperty() => Assert.Null(typeof(TextWidget).GetProperty("LayoutProvider"));

    /// <summary>One host service shapes theme typography and nested resource-free overrides.</summary>
    [Fact]
    public void ThemeTypographyReflowsRetainedTextAndMergesLocalOverrides()
    {
        using var engine = new ParleyTextEngine2D();
        string family = RegisterFont(engine);
        var service = new ParleyTextLayoutProvider(engine);
        Widget Build(float size)
        {
            Lumyte.UI.Styling.UiTheme theme = Lumyte.UI.Styling.StandardThemes.Light with
            {
                Typography = new() { Body = new() { FontFamily = family, FontSize = size } },
            };
            return UiTextContext.Provide(service, Lumyte.UI.Styling.Compose.Theme(theme)[CoreCompose.Stack()[Compose.Text(value: "Inherited"), Lumyte.UI.Styling.Compose.Style(new() { Text = new() { FontWeight = 600 } })[Lumyte.UI.Styling.Compose.Style(new() { Text = new() { FontSize = 12 } })[Compose.Text(value: "Local")]]]]);
        }

        using var surface = new UiSurface(Build(30));
        surface.SetViewport(new(300, 200));
        surface.UpdateLayout();
        TextElement first = Assert.IsType<TextElement>(surface.RootElement.Children[0]);
        TextElement second = Assert.IsType<TextElement>(surface.RootElement.Children[1]);
        Assert.True(first.CurrentLayout!.AdvanceBounds.Height > second.CurrentLayout!.AdvanceBounds.Height);
        Assert.Equal(600, second.TextStyle.FontWeight);
        Assert.Equal(family, second.TextStyle.FontFamily);
        Assert.Equal(12, second.TextStyle.FontSize);
        surface.Rebuild(Build(12));
        surface.UpdateLayout();
        Assert.Same(first, surface.RootElement.Children[0]);
        Assert.Equal(12, first.TextStyle.FontSize);
        Assert.Equal(first.CurrentLayout!.AdvanceBounds.Height, second.CurrentLayout!.AdvanceBounds.Height);
    }

    private static string RegisterFont(ParleyTextEngine2D engine)
    {
        using Stream font = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts/DejaVuSans.ttf"));
        return engine.AddFont(font);
    }

    private sealed class CountingProvider(ITextLayoutProvider inner) : ITextLayoutProvider
    {
        public int Calls { get; private set; }

        public float Width { get; private set; }

        public bool Fail { get; set; }

        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
        {
            Calls++;
            Width = maximumWidth;
            if (Fail)
            {
                throw new InvalidOperationException("Injected layout failure.");
            }

            return inner.CreateLayout(value, maximumWidth, style);
        }
    }
}
