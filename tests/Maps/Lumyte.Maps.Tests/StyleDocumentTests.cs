using System.Text.Json;
using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Bounded style identity parsing without claiming unsupported rendering semantics.</summary>
public sealed class StyleDocumentTests
{
    private static readonly Uri _uri = new("https://example.test/maps/style.json");
    private static readonly HttpMvtPolicy _policy = new(new Uri("https://example.test/maps/"), "public");

    /// <summary>Duplicate ids/keys and invalid collection shapes never become ambiguous snapshots.</summary>
    /// <param name="json">Malformed bounded document.</param>
    [Theory]
    [InlineData("{\"version\":8,\"version\":8,\"sources\":{},\"layers\":[]}")]
    [InlineData("{\"version\":8,\"sources\":[],\"layers\":[]}")]
    [InlineData("{\"version\":8,\"sources\":{},\"layers\":{}}")]
    [InlineData("{\"version\":8,\"sources\":{\"x\":{\"type\":\"vector\"},\"x\":{\"type\":\"vector\"}},\"layers\":[]}")]
    [InlineData("{\"version\":8,\"sources\":{\"x\":{\"type\":\"vector\",\"type\":\"vector\"}},\"layers\":[]}")]
    [InlineData("{\"version\":8,\"sources\":{},\"layers\":[{\"id\":\"x\"},{\"id\":\"x\"}]}")]
    [InlineData("{\"version\":8,\"sources\":{},\"layers\":[{\"id\":\"x\",\"id\":\"y\"}]}")]
    [InlineData("{\"version\":8,\"sources\":{},\"layers\":[{\"id\":3}]}")]
    public void RejectsAmbiguousStructure(string json)
        => Assert.Throws<ArgumentException>(() => MapLibreStyleDocument.Parse(json, _uri, _policy));

    /// <summary>Structural snapshots do not pretend raster source rendering is implemented or fetch unselected resources.</summary>
    [Fact]
    public void ScopedSelectionAndLimits()
    {
        const string Json = "{\"version\":8,\"sources\":{\"r\":{\"type\":\"raster\"},\"v\":{\"type\":\"vector\",\"url\":\"https://outside.test/source.json\"}},\"sprite\":\"https://outside.test/sprites\",\"layers\":[]}";
        var document = MapLibreStyleDocument.Parse(Json, _uri, _policy);
        Assert.Equal(new[] { "v" }, document.VectorSourceIds);
        Assert.Throws<NotSupportedException>(() => document.SelectVectorSource("r"));
        Assert.Throws<InvalidOperationException>(() => document.SelectVectorSource("v"));
        Assert.Throws<InvalidOperationException>(() => document.SelectSprites());
        Assert.Throws<NotSupportedException>(() => MapLibreStyleDocument.Parse("{\"version\":7}", _uri, _policy));
        Assert.Throws<ArgumentException>(() => MapLibreStyleDocument.Parse(new string(' ', (4 * 1024 * 1024) + 1), _uri, _policy));
        string sources = string.Join(',', Enumerable.Range(0, 257).Select(index => "\"v" + index + "\":{\"type\":\"vector\"}"));
        Assert.Throws<ArgumentException>(() => MapLibreStyleDocument.Parse("{\"version\":8,\"sources\":{" + sources + "},\"layers\":[]}", _uri, _policy));
        string layers = string.Join(',', Enumerable.Range(0, 4097).Select(index => "{\"id\":\"l" + index + "\"}"));
        Assert.Throws<ArgumentException>(() => MapLibreStyleDocument.Parse("{\"version\":8,\"sources\":{},\"layers\":[" + layers + "]}", _uri, _policy));
        string deep = string.Concat(Enumerable.Repeat("{\"x\":", 33)) + "0" + new string('}', 33);
        Assert.ThrowsAny<JsonException>(() => MapLibreStyleDocument.Parse(deep, _uri, _policy));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreStyleDocument.Parse("{}", _uri, _policy, stop.Token));
    }
}
