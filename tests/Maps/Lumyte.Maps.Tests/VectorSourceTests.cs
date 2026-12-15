using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Style source selection prepares explicit acquisition without recording IO.</summary>
public sealed class VectorSourceTests
{
    private static readonly Uri _style = new("https://example.test/maps/style.json");
    private static readonly HttpMvtPolicy _policy = new(new("https://example.test/maps/"), "public");

    /// <summary>Inline sources retain exact relative routes and coverage metadata.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task InlineSourceAsync()
    {
        var source = MapLibreVectorSource.Parse("""{"version":8,"sources":{"base":{"type":"vector","tiles":["tiles/{z}/{x}/{y}"],"scheme":"tms","minzoom":2,"maxzoom":12,"bounds":[10,10,80,80],"attribution":"Data"}}}""", _style, "base", _policy);
        Assert.Equal("base", source.Id);
        Assert.Null(source.ManifestUri);
        Assert.NotNull(source.InlineManifest);
        await using var loader = new HttpTileJsonLoader(_policy);
        MapLibreTileJson manifest = await source.ResolveAsync(loader);
        Assert.Same(source.InlineManifest, manifest);
        Assert.Equal("Data", manifest.Attribution);
        Assert.Equal(new Uri("https://example.test/maps/tiles/2/2/2"), manifest.GetTileUri(new(2, 2, 1)));
        Assert.False(manifest.CoversTile(new(2, 1, 1)));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => source.ResolveAsync(loader, stop.Token));
    }

    /// <summary>URL preparation is ordinal, relative and scope checked without fetching.</summary>
    [Fact]
    public void UrlSource()
    {
        var source = MapLibreVectorSource.Parse("""{"version":8,"sources":{"base":{"type":"vector","url":"source.json"},"Base":{"type":"raster"}}}""", _style, "base", _policy);
        Assert.Equal(new Uri("https://example.test/maps/source.json"), source.ManifestUri);
        Assert.Null(source.InlineManifest);
    }

    /// <summary>Ambiguous or unsupported source semantics reject rather than silently ignoring overrides.</summary>
    /// <param name="value">Invalid source declaration.</param>
    [Theory]
    [InlineData("""{"type":"raster","url":"source.json"}""")]
    [InlineData("""{"type":"vector","url":"source.json","tiles":["{z}/{x}/{y}"]}""")]
    [InlineData("""{"type":"vector","url":""}""")]
    [InlineData("""{"type":"vector","url":"source.json","url":"other.json"}""")]
    [InlineData("""{"type":"vector","tiles":["{z}/{x}/{y}"],"promoteId":"id"}""")]
    public void InvalidDeclarations(string value)
    {
        string json = "{\"version\":8,\"sources\":{\"base\":" + value + "}}";
        Assert.NotNull(Record.Exception(() => MapLibreVectorSource.Parse(json, _style, "base", _policy)));
    }

    /// <summary>Style parsing remains finite and rejects duplicate source selection.</summary>
    [Fact]
    public void SourceLimits()
    {
        const string Json = """{"version":8,"sources":{"base":{"type":"vector","url":"source.json"}}}""";
        Assert.Throws<ArgumentException>(() => MapLibreVectorSource.Parse(Json, _style, new string('x', 257), _policy));
        Assert.Throws<NotSupportedException>(() => MapLibreVectorSource.Parse(Json.Replace(":8", ":7", StringComparison.Ordinal), _style, "base", _policy));
        Assert.Throws<NotSupportedException>(() => MapLibreVectorSource.Parse(Json, _style, "missing", _policy));
        string sources = string.Join(",", Enumerable.Range(0, 257).Select(i => "\"s" + i + "\":{\"type\":\"vector\",\"url\":\"source.json\"}"));
        Assert.Throws<ArgumentException>(() => MapLibreVectorSource.Parse("{\"version\":8,\"sources\":{" + sources + "}}", _style, "s0", _policy));
        Assert.Throws<ArgumentException>(() => MapLibreVectorSource.Parse("""{"version":8,"sources":{"base":{},"base":{}}}""", _style, "base", _policy));
    }

    /// <summary>Resolved URLs cannot escape registered transport scope.</summary>
    /// <param name="url">Unsafe URL.</param>
    [Theory]
    [InlineData("../outside.json")]
    [InlineData("https://evil.test/maps/source.json")]
    [InlineData("source.json?token=secret")]
    public void UnsafeUrls(string url)
    {
        string json = "{\"version\":8,\"sources\":{\"base\":{\"type\":\"vector\",\"url\":\"" + url + "\"}}}";
        Assert.Throws<InvalidOperationException>(() => MapLibreVectorSource.Parse(json, _style, "base", _policy));
    }
}
