using Lumyte.Maps.Http;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Finite session/source/stage identities and TileJSON coverage preparation.</summary>
public sealed class HttpTileSetTests
{
    private static readonly Uri _document = new("https://example.test/maps/source.json");
    private static readonly HttpMvtPolicy _policy = new(new("https://example.test/maps/"), "public", maxEntries: 4);

    /// <summary>Session keys match the exact decoder registration and retain immutable finite demand.</summary>
    [Fact]
    public void PreparedSessionIdentity()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"minzoom":2,"maxzoom":4,"bounds":[10,10,80,80],"attribution":"Manifest credit"}""", _document, _policy);
        MapTileId[] input = [new(2, 6, 1), new(2, 1, 1)];
        var profile = new MapTileLoadProfile("p");
        var tiles = MapLibreHttpTileSet.Create(manifest, "dataset", "v1", profile, input, "fallback");
        input[0] = new(2, 0, 0);
        Assert.Equal(new MapTileId(2, 2, 1), Assert.Single(tiles.TileIds));
        Assert.Equal("dataset", tiles.Id);
        Assert.Equal("Manifest credit", tiles.Attribution);
        Assert.Equal(MvtDecoder.SchemaId, tiles.SchemaId);
        Assert.Same(profile, tiles.LoadProfile);
        Assert.Equal(2, tiles.MinZoom);
        Assert.Equal(4, tiles.MaxZoom);
        Assert.Equal(tiles.Registration.ContentVersion, tiles.ContentVersion);
        Assert.Equal(tiles.Registration.GetKey(new(2, 2, 1)), tiles.GetKey(new(2, 6, 1)));
        Assert.Throws<FileNotFoundException>(() => tiles.GetKey(new(2, 1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => tiles.GetKey(new(0, 0, 0)));
        Assert.Throws<NotSupportedException>(() => ((IList<MapTileId>)tiles.TileIds).Add(new(2, 2, 1)));
        var revised = MapLibreHttpTileSet.Create(manifest, "dataset", "v2", profile, [new(2, 2, 1)], "fallback");
        Assert.NotEqual(tiles.ContentVersion, revised.ContentVersion);
    }

    /// <summary>Groups reserve aggregate budgets and reject duplicate identities before creating transports.</summary>
    [Fact]
    public void GroupBudgetsAndIdentities()
    {
        var registration = new HttpMvtRegistration("a", "v1", new("p"), _policy, new Dictionary<MapTileId, Uri> { [new(0, 0, 0)] = new(_document, "0.pbf") });
        Assert.Throws<ArgumentException>(() => new HttpMvtSourceGroup([registration], _policy.MaxResidentBytes - 1, _policy.MaxInFlight));
        Assert.Throws<ArgumentException>(() => new HttpMvtSourceGroup([registration], _policy.MaxResidentBytes, _policy.MaxInFlight - 1));
        Assert.Throws<ArgumentException>(() => new HttpMvtSourceGroup([registration, registration], 2 * _policy.MaxResidentBytes, 2 * _policy.MaxInFlight));
        Assert.Throws<ArgumentException>(() => new HttpMvtSourceGroup([], long.MaxValue, int.MaxValue));
        Assert.Throws<ArgumentException>(() => new HttpMvtSourceGroup(Enumerable.Repeat(registration, 17), long.MaxValue, int.MaxValue));
        Assert.Throws<ArgumentException>(() => MvtResourceStage.FromRegistrations([registration.Mvt, registration.Mvt]));
        Assert.Equal(new MapTileId(0, 0, 0), Assert.Single(registration.Mvt.TileIds));
    }

    /// <summary>Composite preparation reserves source peaks and rejects incomplete or excessive finite demand.</summary>
    [Fact]
    public void CompositePreparationContracts()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"maxzoom":0,"attribution":"Fixture"}""", _document, _policy);
        var a = MapLibreHttpTileSet.Create(manifest, "a", "v1", new("p"), [new(0, 0, 0)], "fallback");
        var sources = new Dictionary<string, MapTileSet> { ["a"] = a };
        var adequate = new MapTileLoadProfile("composite", maxDecodedBytes: 32 * 1024 * 1024, maxReservationBytesPerTile: 48 * 1024 * 1024);
        Assert.Throws<ArgumentException>(() => MapCompositeTileSet.Create("c", "v1", "s", sources, [new(0, 0, 0)], new("small"), "credit"));
        var tiles = MapCompositeTileSet.Create("c", "v1", "s", sources, [new(0, 0, 0)], adequate, "credit");
        sources.Clear();
        Assert.Single(tiles.Composition.SourceIds);
        Assert.Single(tiles.TileIds);
        Assert.Throws<FileNotFoundException>(() => tiles.GetKey(new(1, 0, 0)));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapCompositeTileSet.Create("c", "v1", "s", sources, [], adequate, "credit", stop.Token));
        Assert.Throws<ArgumentException>(() => MapCompositeTileSet.Create("c", "v1", "s", new Dictionary<string, MapTileSet> { ["a"] = a }, [new(0, 0, 0), new(0, 0, 0)], adequate, "credit"));
    }

    /// <summary>Known geographic exclusions differ from in-coverage missing registrations.</summary>
    [Fact]
    public void CompositeGeographicCoverage()
    {
        var east = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"bounds":[10,10,80,80],"attribution":"Fixture"}""", _document, _policy);
        var west = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"bounds":[-80,10,-10,80],"attribution":"Fixture"}""", _document, _policy);
        var a = MapLibreHttpTileSet.Create(east, "a", "v1", new("p"), [new(2, 2, 1)], "credit");
        var b = MapLibreHttpTileSet.Create(west, "b", "v1", new("p"), [new(2, 1, 1)], "credit");
        Assert.True(a.CoversTile(new(2, 2, 1)));
        Assert.False(a.CoversTile(new(2, 1, 1)));
        var profile = new MapTileLoadProfile("composite", maxDecodedBytes: 48 * 1024 * 1024, maxFeatures: 200000, maxVertices: 2000000, maxReservationBytesPerTile: 80 * 1024 * 1024);
        var sources = new Dictionary<string, MapTileSet> { ["east"] = a, ["west"] = b };
        var tiles = MapCompositeTileSet.Create("c", "v1", "s", sources, [new(2, 2, 1), new(2, 1, 1), new(2, 0, 0)], profile, "credit");
        Assert.Equal(3, tiles.TileIds.Count);
        Assert.NotEqual(tiles.GetKey(new(2, 2, 1)), tiles.GetKey(new(2, 1, 1)));
        var incomplete = MapLibreHttpTileSet.Create(east, "empty", "v1", new("p"), [], "credit");
        Assert.Throws<FileNotFoundException>(() => MapCompositeTileSet.Create("c", "v1", "s", new Dictionary<string, MapTileSet> { ["east"] = incomplete }, [new(2, 2, 1)], profile, "credit"));
    }

    /// <summary>Empty coverage remains valid; attribution, cancellation and candidate limits remain enforced.</summary>
    [Fact]
    public void PreparationLimits()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"bounds":[10,10,80,80]}""", _document, _policy);
        var tiles = MapLibreHttpTileSet.Create(manifest, "dataset", "v1", new("p"), [new(2, 0, 0)], "Fallback credit");
        Assert.Empty(tiles.TileIds);
        Assert.Equal("Fallback credit", tiles.Attribution);
        Assert.Throws<ArgumentException>(() => MapLibreHttpTileSet.Create(manifest, "dataset", "v1", new("p"), [], string.Empty));
        Assert.Throws<ArgumentException>(() => MapLibreHttpTileSet.Create(manifest, "dataset", "v1", new("p"), [], new string('a', 4097)));
        Assert.Throws<InvalidOperationException>(() => MapLibreHttpTileSet.Create(manifest, "dataset", "v1", new("p"), Enumerable.Repeat(new MapTileId(2, 0, 0), 5), "credit"));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapLibreHttpTileSet.Create(manifest, "dataset", "v1", new("p"), [], "credit", stop.Token));
    }
}
