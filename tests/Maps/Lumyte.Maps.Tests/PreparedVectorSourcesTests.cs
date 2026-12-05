using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Finite route preparation, explicit ancestor projection and owner budget handoffs.</summary>
public sealed class PreparedVectorSourcesTests
{
    private static readonly Uri _scope = new("https://example.test/maps/");
    private static readonly HttpMvtPolicy _policy = new(_scope, "public", maxWireBytes: 1024, maxExpandedBytes: 1024, maxEntries: 256, maxInFlight: 1);
    private static readonly MapTileLoadProfile _leaf = new("leaf", maxInputBytes: 1024, maxDecodedBytes: 4096, maxAttributeBytes: 512, maxFeatures: 8, maxVertices: 64, maxReservationBytesPerTile: 8192);
    private static readonly MapTileLoadProfile _aggregate = new("aggregate", maxDecodedBytes: 32 * 1024 * 1024, maxFeatures: 32, maxVertices: 256, maxReservationBytesPerTile: 64 * 1024 * 1024);

    /// <summary>Bindings and wrapped duplicate candidates copy to exact matching source/decoder keys and budgets.</summary>
    /// <returns>Immutable prepared metadata and explicit owner creation without requests.</returns>
    [Fact]
    public async Task BindingSnapshotsAndBudgetsAsync()
    {
        MapLibreResolvedVectorSources resolved = await ResolveAsync(0, 0);
        Dictionary<string, MapLibreVectorSourceBinding> bindings = Bindings();
        MapTileId[] candidates = [new(0, 1, 0), new(0, 0, 0)];
        MapLibrePreparedVectorSources prepared = resolved.Prepare(bindings, candidates);
        bindings.Clear();
        candidates[0] = new(1, 0, 0);
        Assert.Equal(new MapTileId(0, 0, 0), Assert.Single(prepared.Candidates));
        Assert.Equal(new[] { "a", "b" }, prepared.SourceIds);
        Assert.Equal(2, prepared.Registrations.Count);
        Assert.Equal(2 * _policy.MaxResidentBytes, prepared.TransportResidentBytes);
        Assert.Equal(2, prepared.TransportMaxInFlight);
        Assert.Equal("credit-a", prepared.Sources["a"].Attribution);
        Assert.Equal(prepared.Sources["a"].GetKey(new(0, 0, 0)), prepared.Registrations[0].GetKey(new(0, 0, 0)));
        Assert.NotEqual(prepared.Sources["a"].GetKey(new(0, 0, 0)), prepared.Sources["b"].GetKey(new(0, 0, 0)));
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, MapLibreHttpTileSet>)prepared.Sources).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<MapTileId>)prepared.Candidates).Clear());
        Assert.Throws<ArgumentException>(() => prepared.CreateSourceGroup(prepared.TransportResidentBytes - 1, prepared.TransportMaxInFlight));
        Assert.Throws<ArgumentException>(() => prepared.CreateSourceGroup(prepared.TransportResidentBytes, prepared.TransportMaxInFlight - 1));
        Assert.Throws<ArgumentException>(() => prepared.CreateCompositeTileSet("c", "v1", "c", new("too-small", maxDecodedBytes: 1, maxReservationBytesPerTile: 1), "credits"));
        MapCompositeTileSet composite = prepared.CreateCompositeTileSet("c", "v1", "c", _aggregate, "credits");
        Assert.Equal(prepared.Candidates, composite.TileIds);
        Assert.Equal(prepared.SourceIds, composite.Composition.SourceIds);
        await using HttpMvtSourceGroup owner = prepared.CreateSourceGroup(prepared.TransportResidentBytes, prepared.TransportMaxInFlight);
    }

    /// <summary>Preparation registers shared nearest ancestors only when explicitly enabled, not fictitious child endpoints.</summary>
    /// <returns>Ready composite projection keys and per-source finite routes.</returns>
    [Fact]
    public async Task OverzoomRoutesAsync()
    {
        MapLibreResolvedVectorSources resolved = await ResolveAsync(0, 1);
        MapTileId[] children = [new(1, 1, 0), new(1, 0, 0)];
        MapLibrePreparedVectorSources prepared = resolved.Prepare(Bindings(), children, maxOverzoom: 1);
        Assert.Equal(1, prepared.MaxOverzoom);
        Assert.Equal(new MapTileId(0, 0, 0), Assert.Single(prepared.Sources["a"].TileIds));
        Assert.Equal(2, prepared.Sources["b"].TileIds.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => prepared.Sources["a"].GetKey(new(1, 0, 0)));
        MapCompositeTileSet composite = prepared.CreateCompositeTileSet("c", "v1", "c", _aggregate, "credits");
        Assert.NotEqual(composite.GetKey(children[0]), composite.GetKey(children[1]));
        MapLibrePreparedVectorSources disabled = resolved.Prepare(Bindings(), children);
        Assert.Empty(disabled.Sources["a"].TileIds);
        Assert.Equal(0, disabled.MaxOverzoom);
    }

    /// <summary>Late invalid bindings and excessive examined candidates fail without native owner side effects.</summary>
    /// <returns>All-required selection, candidate and binding identity guards.</returns>
    [Fact]
    public async Task InvalidPreparationAsync()
    {
        MapLibreResolvedVectorSources resolved = await ResolveAsync(0, 0);
        Dictionary<string, MapLibreVectorSourceBinding> bindings = Bindings();
        bindings["b"] = new("data-a", "v1", _leaf, "credit");
        Assert.Throws<ArgumentException>(() => resolved.Prepare(bindings, [new(0, 0, 0)]));
        bindings = Bindings();
        bindings.Remove("b");
        Assert.Throws<ArgumentException>(() => resolved.Prepare(bindings, [new(0, 0, 0)]));
        bindings = Bindings();
        bindings["other"] = bindings["b"];
        bindings.Remove("b");
        Assert.Throws<ArgumentException>(() => resolved.Prepare(bindings, [new(0, 0, 0)]));
        Assert.Throws<ArgumentException>(() => resolved.Prepare(Bindings(), []));
        Assert.Throws<ArgumentException>(() => resolved.Prepare(Bindings(), Enumerable.Repeat(new MapTileId(0, 0, 0), 257)));
        Assert.Throws<ArgumentOutOfRangeException>(() => resolved.Prepare(Bindings(), [new(1, 0, 0)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => resolved.Prepare(Bindings(), [new(0, 0, 1)]));
        Assert.Throws<ArgumentException>(() => resolved.Prepare(Bindings(), [new(0, 0, 0)], maxOverzoom: 9));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => resolved.Prepare(Bindings(), [new(0, 0, 0)], cancellationToken: stop.Token));
        Assert.Throws<ArgumentException>(() => new MapLibreVectorSourceBinding(new string('x', 257), "v1", _leaf, "credit"));
    }

    private static Dictionary<string, MapLibreVectorSourceBinding> Bindings() => new(StringComparer.Ordinal)
    {
        ["a"] = new("data-a", "v1", _leaf, "credit-a"),
        ["b"] = new("data-b", "v1", _leaf, "credit-b"),
    };

    private static async Task<MapLibreResolvedVectorSources> ResolveAsync(int aZoom, int bZoom)
    {
        string Source(int zoom) => "{\"type\":\"vector\",\"tiles\":[\"{z}/{x}/{y}.pbf\"],\"maxzoom\":" + zoom + "}";
        string json = "{\"version\":8,\"sources\":{\"a\":" + Source(aZoom) + ",\"b\":" + Source(bZoom) + "},\"layers\":[]}";
        var document = MapLibreStyleDocument.Parse(json, new(_scope, "style.json"), _policy);
        await using var loader = new HttpTileJsonLoader(_policy, 256);
        return await document.ResolveVectorSourcesAsync(loader, ["a", "b"], 1024 * 1024);
    }
}
