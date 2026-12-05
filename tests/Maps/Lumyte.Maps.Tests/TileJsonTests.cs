using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Finite TileJSON expansion and existing transport-policy boundaries.</summary>
public sealed class TileJsonTests
{
    private static readonly Uri _document = new("https://example.test/maps/source.json");
    private static readonly HttpMvtPolicy _policy = new(new("https://example.test/maps/"), "public", maxEntries: 2);

    /// <summary>Relative templates preserve attribution, wrapped XYZ identities, TMS rows and content versions.</summary>
    [Fact]
    public void MetadataAndRegistration()
    {
        const string Json = """{"tilejson":"3.0.0","tiles":["data/{z}/{x}/{y}.pbf"],"minzoom":1,"maxzoom":14,"scheme":"tms","attribution":"Map data"}""";
        var manifest = MapLibreTileJson.Parse(Json, _document, _policy);
        Assert.Equal("Map data", manifest.Attribution);
        Assert.Equal(new Uri("https://example.test/maps/data/2/3/2.pbf"), manifest.GetTileUri(new(2, -1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => manifest.GetTileUri(new(0, 0, 0)));
        HttpMvtRegistration first = manifest.CreateRegistration("map", "v1", new("p"), [new(2, -1, 1)]);
        HttpMvtRegistration same = manifest.CreateRegistration("map", "v1", new("p"), [new(2, 3, 1)]);
        Assert.Equal(first.GetKey(new(2, 3, 1)), same.GetKey(new(2, 3, 1)));
        var changed = MapLibreTileJson.Parse(Json.Replace("Map data", "Updated", StringComparison.Ordinal), _document, _policy);
        HttpMvtRegistration revised = changed.CreateRegistration("map", "v1", new("p"), [new(2, 3, 1)]);
        Assert.NotEqual(first.GetKey(new(2, 3, 1)), revised.GetKey(new(2, 3, 1)));
    }

    /// <summary>Unsafe templates reject before requests or registration.</summary>
    /// <param name="template">Unsafe URL template.</param>
    [Theory]
    [InlineData("https://evil.test/maps/{z}/{x}/{y}.pbf")]
    [InlineData("../outside/{z}/{x}/{y}.pbf")]
    [InlineData("data/{z}/{x}/{y}.pbf?token=secret")]
    [InlineData("https://user:pass@example.test/maps/{z}/{x}/{y}.pbf")]
    [InlineData("data/{z}/{x}/{y}/{quadkey}.pbf")]
    public void RejectsUnsafeTemplates(string template)
    {
        string json = "{\"tilejson\":\"3.0.0\",\"tiles\":[\"" + template + "\"]}";
        Exception? error = Record.Exception(() => MapLibreTileJson.Parse(json, _document, _policy));
        Assert.True(error is InvalidOperationException or NotSupportedException);
    }

    /// <summary>Resolved URI capacity includes the base scope, not just the raw template text.</summary>
    [Fact]
    public void ResolvedUriLimits()
    {
        string template = new string('a', 2025) + "/{z}/{x}/{y}";
        string json = "{\"tilejson\":\"3.0.0\",\"tiles\":[\"" + template + "\"]}";
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse(json, _document, _policy));
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"]}""", new Uri("https://example.test/maps/" + new string('a', 2048)), _policy));
    }

    /// <summary>Enumeration is finite, normalized and cancellable.</summary>
    [Fact]
    public void LimitsAndCancellation()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"2.2.0","tiles":["{z}/{x}/{y}.pbf"]}""", _document, _policy);
        Assert.Throws<InvalidOperationException>(() => manifest.CreateRegistration("map", "v1", new("p"), [new(2, 0, 0), new(2, 1, 0), new(2, 2, 0)]));
        Assert.Throws<ArgumentException>(() => manifest.CreateRegistration("map", "v1", new("p"), [new(2, -1, 0), new(2, 3, 0)]));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => manifest.CreateRegistration("map", "v1", new("p"), [new(0, 0, 0)], stop.Token));
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse(new string(' ', 262145), _document, _policy));
    }
}
