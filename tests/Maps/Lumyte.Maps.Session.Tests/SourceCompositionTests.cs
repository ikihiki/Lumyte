using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared source namespaces, revision identity and resource boundaries.</summary>
public sealed class SourceCompositionTests
{
    /// <summary>Raster composition preserves source validation and bounds without acquiring any resources.</summary>
    [Fact]
    public void RasterCompositionPreparationSafety()
    {
        var composition = new MapLibreSourceComposition(["a"]);
        var empty = new Dictionary<string, MapPreparedSprite>();
        Assert.Throws<ArgumentNullException>(() => composition.ParseStyleWithRasterIcons("{}", "schema", "v1", null!));
        Assert.Throws<NotSupportedException>(() => composition.ParseStyleWithRasterIcons("{\"version\":8,\"sources\":{\"a\":{\"type\":\"raster\"}},\"layers\":[]}", "schema", "v1", empty));
        Assert.Throws<ArgumentException>(() => composition.ParseStyleWithRasterIcons("{\"version\":8,\"sources\":{\"a\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"x\",\"type\":\"symbol\",\"source\":\"other\",\"source-layer\":\"poi\"}]}", "schema", "v1", empty));
        Assert.Throws<ArgumentException>(() => composition.ParseStyleWithRasterIcons(new string(' ', (4 * 1024 * 1024) + 1), "schema", "v1", empty));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => composition.ParseStyleWithRasterIcons("{}", "schema", "v1", empty, cancellationToken: stop.Token));
    }

    /// <summary>Ordered revisions are deterministic, source-qualified and independent of dictionary order.</summary>
    [Fact]
    public void CompositionIdentityAndLimits()
    {
        var composition = new MapLibreSourceComposition(["a", "ab"]);
        MapTileContent tile = new([new("bc", 1024, [])], "v1", 100, 200);
        var inputs = new Dictionary<string, MapTileContent> { ["a"] = tile, ["ab"] = tile with { Layers = [new("c", 1024, [])] } };
        MapTileContent result = composition.ComposeTile(inputs, 10000, 100000);
        Assert.NotEqual(result.Layers[0].Name, result.Layers[1].Name);
        var reversed = new Dictionary<string, MapTileContent> { ["ab"] = inputs["ab"], ["a"] = tile };
        Assert.Equal(result.SourceRevision, composition.ComposeTile(reversed, 10000, 100000).SourceRevision);
        inputs["a"] = tile with { SourceRevision = "v2" };
        Assert.NotEqual(result.SourceRevision, composition.ComposeTile(inputs, 10000, 100000).SourceRevision);
        Assert.Equal("1:abc", result.Layers[0].Name);
        Assert.Throws<InvalidOperationException>(() => composition.ComposeTile(inputs, 1, 100000));
        Assert.Throws<InvalidOperationException>(() => composition.ComposeTile(inputs, 10000, 1));
        Assert.Throws<ArgumentException>(() => composition.ComposeTile(new Dictionary<string, MapTileContent> { ["a"] = tile }, 10000, 100000));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => composition.ComposeTile(inputs, 10000, 100000, stop.Token));
        Assert.Throws<ArgumentException>(() => new MapLibreSourceComposition(["a", "a"]));
        Assert.Throws<ArgumentException>(() => new MapLibreSourceComposition(Enumerable.Range(0, 17).Select(i => "s" + i)));
    }

    /// <summary>Unknown sources and nonvector source definitions cannot silently enter the unified namespace.</summary>
    [Fact]
    public void InvalidStyleBindings()
    {
        var composition = new MapLibreSourceComposition(["a"]);
        Assert.Throws<NotSupportedException>(() => composition.ParseStyle("""{"version":8,"sources":{"a":{"type":"raster"}},"layers":[]}""", "schema", "v1"));
        Assert.Throws<ArgumentException>(() => composition.ParseStyle("""{"version":8,"sources":{"a":{"type":"vector"}},"layers":[{"id":"x","type":"line","source":"other","source-layer":"roads"}]}""", "schema", "v1"));
    }
}
