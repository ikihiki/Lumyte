using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Style sprite declaration namespaces, explicit density and scoped URL preparation.</summary>
public sealed class SpriteSourceTests
{
    private static readonly Uri _style = new("https://example.test/maps/style.json");
    private static readonly HttpMvtPolicy _policy = new(new("https://example.test/maps/"), "public");

    /// <summary>Legacy and named sources resolve relative resources without changing namespace semantics.</summary>
    [Fact]
    public void DensityAndNamespaces()
    {
        MapLibreSpriteSource legacy = Assert.Single(MapLibreSpriteSource.Parse("""{"version":8,"sprite":"sprites/icons"}""", _style, _policy, 2));
        Assert.Equal("default", legacy.Id);
        Assert.Equal(new Uri("https://example.test/maps/sprites/icons@2x.json"), legacy.JsonUri);
        Assert.Equal(new Uri("https://example.test/maps/sprites/icons@2x.png"), legacy.PngUri);
        Assert.Equal("cafe", legacy.QualifyImageName("cafe"));
        Assert.Equal(2, legacy.PixelRatio);
        IReadOnlyList<MapLibreSpriteSource> named = MapLibreSpriteSource.Parse("""{"version":8,"sprite":[{"id":"default","url":"icons"},{"id":"custom","url":"other"},{"id":"Custom","url":"third"}]}""", _style, _policy);
        Assert.Equal("cafe", named[0].QualifyImageName("cafe"));
        Assert.Equal("custom:cafe", named[1].QualifyImageName("cafe"));
        Assert.Equal("Custom:cafe", named[2].QualifyImageName("cafe"));
        Assert.Equal(new Uri("https://example.test/maps/other.png"), named[1].PngUri);
        Assert.Throws<NotSupportedException>(() => ((IList<MapLibreSpriteSource>)named).Clear());
        Assert.Empty(MapLibreSpriteSource.Parse("""{"version":8}""", _style, _policy));
    }

    /// <summary>Unscoped URLs cannot gain permission through suffix expansion.</summary>
    /// <param name="url">Unsafe sprite URL.</param>
    [Theory]
    [InlineData("../outside")]
    [InlineData("https://evil.test/maps/icons")]
    [InlineData("icons?token=secret")]
    [InlineData("icons#fragment")]
    [InlineData("https://user:pass@example.test/maps/icons")]
    public void RejectsUnsafeUrls(string url)
        => Assert.Throws<InvalidOperationException>(() => MapLibreSpriteSource.Parse("{\"version\":8,\"sprite\":\"" + url + "\"}", _style, _policy));

    /// <summary>Ambiguous declarations, excessive source counts, density and cancellation reject before fetching.</summary>
    [Fact]
    public void DeclarationLimits()
    {
        Assert.Throws<ArgumentException>(() => MapLibreSpriteSource.Parse("""{"version":8,"sprite":"a","sprite":"b"}""", _style, _policy));
        Assert.Throws<ArgumentException>(() => MapLibreSpriteSource.Parse("""{"version":8,"sprite":[{"id":"a","url":"a"},{"id":"a","url":"b"}]}""", _style, _policy));
        Assert.Throws<NotSupportedException>(() => MapLibreSpriteSource.Parse("""{"version":8,"sprite":[{"id":"a","url":"a","unknown":true}]}""", _style, _policy));
        Assert.Throws<ArgumentException>(() => MapLibreSpriteSource.Parse("""{"version":8,"sprite":"icons"}""", _style, _policy, 3));
        string many = string.Join(",", Enumerable.Range(0, 17).Select(i => "{\"id\":\"s" + i + "\",\"url\":\"icons\"}"));
        Assert.Throws<ArgumentException>(() => MapLibreSpriteSource.Parse("{\"version\":8,\"sprite\":[" + many + "]}", _style, _policy));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreSpriteSource.Parse("""{"version":8,"sprite":"icons"}""", _style, _policy, cancellationToken: stop.Token));
    }
}
