using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Original-scope glyph URLs and finite Unicode demand preparation without acquisition.</summary>
public sealed class GlyphSourceTests
{
    private static readonly Uri _style = new("https://example.test/maps/style.json");
    private static readonly HttpMvtPolicy _policy = new(new("https://example.test/maps/"), "public");

    /// <summary>Source selection, eligibility and whole-plan reservations precede scoped glyph publication.</summary>
    [Fact]
    public void SourceBoundGlyphPlan()
    {
        const string Layer = """{"type":"symbol","source":"tiles","source-layer":"labels","filter":["==",["get","kind"],"road"],"layout":{"text-field":"{name}"}}""";
        MapLibreGlyphSource source = MapLibreGlyphSource.Parse("""{"version":8,"glyphs":"fonts/{fontstack}/{range}.pbf"}""", _style, _policy)!;
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("kind", "road"), new("name", "A😀")]);
        var excluded = new MapTileFeature(2, MapGeometryType.Point, [], [new("kind", "water"), new("name", "日本語")]);
        MapTileLayer[] layers = [new("Labels", 4096, default), new("labels", 4096, [feature, excluded]), new("labels", 4096, [feature])];
        MapLibreGlyphPlan plan = source.PlanSourceLayer(Layer, "tiles", layers, [0, 1], ["Font"]);
        Assert.Equal(new[] { 0, 0x1f600 }, plan.Requests.Select(request => request.Start));
        Assert.Equal(plan.RetainedMetadataBytes, source.PlanSourceLayer(Layer, "tiles", layers, [0, 1], ["Font"], maxCombinedMetadataBytes: plan.RetainedMetadataBytes).RetainedMetadataBytes);
        Assert.Throws<InvalidOperationException>(() => source.PlanSourceLayer(Layer, "tiles", layers, [0, 1], ["Font"], maxCombinedMetadataBytes: plan.RetainedMetadataBytes - 1));
        Assert.Throws<InvalidOperationException>(() => source.PlanSourceLayer(Layer, "tiles", layers, [0], ["Font"], maxLayers: 1));
        Assert.Throws<InvalidOperationException>(() => source.PlanSourceLayer(Layer, "tiles", layers, [0], ["Font"], maxEvaluations: 1));
        Assert.Throws<ArgumentException>(() => source.PlanSourceLayer(Layer, "tiles", layers, [0], ["Font"], maxRanges: 1));
        Assert.Throws<ArgumentException>(() => source.PlanSourceLayer(Layer, "wrong", layers, [0], ["Font"]));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => source.PlanSourceLayer(Layer, "tiles", layers, [0], ["Font"], cancellationToken: stop.Token));
        Assert.Equal(2, source.PlanSourceLayer(Layer, "tiles", layers, [0], ["Font"]).Requests.Count);
    }

    /// <summary>Font segment encoding, scalar ranges and copied metadata retain the original style scope.</summary>
    [Fact]
    public void UnicodeDemandAndSnapshots()
    {
        var document = MapLibreStyleDocument.Parse("{\"version\":8,\"sources\":{},\"layers\":[],\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", _style, _policy);
        MapLibreGlyphSource source = document.SelectGlyphs()!;
        var fonts = new List<string> { "Noto Sans", "日本語" };
        string[] texts = ["A", "日本語😀", "A"];
        MapLibreGlyphPlan plan = source.Plan(fonts, texts);
        Assert.Equal(new[] { 0, 0x6500, 0x6700, 0x8a00, 0x1f600 }, plan.Requests.Select(request => request.Start));
        Assert.All(plan.Requests, request => Assert.Equal("Noto Sans,日本語", request.FontStack));
        Assert.Equal("https://example.test/maps/fonts/Noto%20Sans%2C%E6%97%A5%E6%9C%AC%E8%AA%9E/0-255.pbf", plan.Requests[0].Uri.AbsoluteUri);
        Assert.Throws<InvalidOperationException>(() => _policy.Validate(plan.Requests[0].Uri));
        Assert.Equal(plan.RetainedMetadataBytes, source.Plan(fonts, texts, maxRetainedMetadataBytes: plan.RetainedMetadataBytes).RetainedMetadataBytes);
        Assert.Throws<InvalidOperationException>(() => source.Plan(fonts, texts, maxRetainedMetadataBytes: plan.RetainedMetadataBytes - 1));
        fonts.Clear();
        texts[1] = "changed";
        Assert.Equal("Noto Sans,日本語", plan.Requests[0].FontStack);
        Assert.Equal(5, plan.Requests.Count);
        Assert.Throws<NotSupportedException>(() => ((IList<MapLibreGlyphRequest>)plan.Requests).Clear());
        Assert.Empty(source.Plan(["Font"], []).Requests);
        Assert.Null(MapLibreGlyphSource.Parse("{\"version\":8}", _style, _policy));
        Assert.Equal(0x10ffff, source.CreateRequest(["Font"], 0x10ff00).End);
    }

    /// <summary>Glyph declarations cannot widen the original origin/directory or carry credentials.</summary>
    /// <param name="address">Unsafe URL with the supported placeholder suffix.</param>
    [Theory]
    [InlineData("../outside/{fontstack}/{range}.pbf")]
    [InlineData("https://evil.test/maps/{fontstack}/{range}.pbf")]
    [InlineData("https://user:pass@example.test/maps/{fontstack}/{range}.pbf")]
    public void RejectsScopeEscape(string address)
        => Assert.Throws<InvalidOperationException>(() => MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"" + address + "\"}", _style, _policy));

    /// <summary>Unknown template positions or suffixes never become encoded arbitrary request addresses.</summary>
    /// <param name="address">Unsupported glyph template.</param>
    [Theory]
    [InlineData("fonts/{range}/{fontstack}.pbf")]
    [InlineData("fonts/{fontstack}/{range}.pbf?token=x")]
    [InlineData("fonts/{fontstack}/{range}.pbf#x")]
    [InlineData("fonts/{fontstack}/{range}.json")]
    public void RejectsUnsupportedTemplates(string address)
        => Assert.Throws<NotSupportedException>(() => MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"" + address + "\"}", _style, _policy));

    /// <summary>Caller font names cannot introduce extra URL segments, stack separators or pre-encoded escapes.</summary>
    /// <param name="name">Invalid font identity.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" Font")]
    [InlineData("Font ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("A/B")]
    [InlineData("A\\B")]
    [InlineData("A,B")]
    [InlineData("A%2FB")]
    [InlineData("A?B")]
    [InlineData("A#B")]
    [InlineData("A{B}")]
    [InlineData("A\nB")]
    public void RejectsFontPathInjection(string name)
        => Assert.Throws<ArgumentException>(() => Source().CreateRequest([name], 0));

    /// <summary>Demand, Unicode, metadata and stop limits reject without exposing partial plans.</summary>
    [Fact]
    public void DemandLimitsAndCancellation()
    {
        MapLibreGlyphSource source = Source();
        Assert.Throws<ArgumentException>(() => source.Plan(["Font"], Enumerable.Repeat(string.Empty, 257)));
        Assert.Throws<ArgumentException>(() => source.Plan(["Font"], [new string('a', 65537)]));
        Assert.Throws<ArgumentException>(() => source.Plan(["Font"], ["A\u0100"], maxRanges: 1));
        Assert.Throws<ArgumentException>(() => source.Plan(["Font"], ["\ud800"]));
        Assert.Throws<ArgumentException>(() => source.CreateRequest(["\udc00"], 0));
        Assert.Throws<ArgumentException>(() => source.CreateRequest(["Font", "Font"], 0));
        Assert.Throws<ArgumentException>(() => source.CreateRequest(Enumerable.Range(0, 17).Select(index => "Font" + index), 0));
        Assert.Throws<ArgumentException>(() => source.CreateRequest([new string('A', 257)], 0));
        Assert.Throws<ArgumentException>(() => source.CreateRequest(Enumerable.Range(0, 16).Select(index => new string((char)('A' + index), 256)), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Plan(["Font"], ["A"], maxRanges: 129));
        Assert.Throws<InvalidOperationException>(() => source.Plan(["Font"], [], maxRetainedMetadataBytes: 1));
        foreach (int start in new[] { -256, 1, 0xd800, 0xdf00, 0x110000 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => source.CreateRequest(["Font"], start));
        }

        Assert.Throws<ArgumentException>(() => MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/{fontstack}/{range}.pbf\",\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", _style, _policy));
        Assert.Throws<ArgumentException>(() => MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/%2e/{fontstack}/{range}.pbf\"}", _style, _policy));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => source.Plan(["Font"], ["A"], cancellationToken: stop.Token));
        Assert.Throws<OperationCanceledException>(() => MapLibreGlyphSource.Parse("{}", _style, _policy, stop.Token));
    }

    private static MapLibreGlyphSource Source() => MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", _style, _policy)!;
}
