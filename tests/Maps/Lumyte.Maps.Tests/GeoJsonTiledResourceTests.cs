using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Finite clipped source keys, exact snapshots and real manager adoption preserve original source fractions.</summary>
public sealed partial class GeoJsonLineResourceTests
{
    /// <summary>Finite policies snapshot/canonicalize wrapped IDs and partition address identity by coverage and buffer.</summary>
    [Fact]
    public void FinitePolicyAndKeys()
    {
        MapTileId[] input = [new(1, -1, 1), new(1, 0, 1)];
        var policy = new GeoJsonLineTilePolicy(input, 32);
        input[0] = new(0, 0, 0);
        var reordered = new GeoJsonLineTilePolicy([new(1, 0, 1), new(1, 1, 1)], 32);
        Assert.Equal(policy.Fingerprint, reordered.Fingerprint);
        Assert.Equal(1, policy.Zoom);
        GeoJsonLineRegistration Make(GeoJsonLineTilePolicy? selected) => new("finite", "v1", new("finite"), "roads", Input(), true, tilePolicy: selected);
        GeoJsonLineRegistration registration = Make(policy);
        ResourceKey<MapTileContent> west = registration.GetKey(new(1, 0, 1));
        Assert.Equal(west, Make(reordered).GetKey(new(1, 0, 1)));
        Assert.NotEqual(west, registration.GetKey(new(1, 1, 1)));
        Assert.NotEqual(west, Make(new([new(1, 0, 1)], 32)).GetKey(new(1, 0, 1)));
        Assert.NotEqual(west, Make(new([new(1, 0, 1), new(1, 1, 1)], 64)).GetKey(new(1, 0, 1)));
        Assert.NotEqual(west, Make(null).GetKey(new(0, 0, 0)));
        Assert.True(registration.RetainedAddressBytes > 0);
        var tiles = new GeoJsonLineTileSet(registration, "synthetic");
        Assert.Equal(1, tiles.MinZoom);
        Assert.Equal(1, tiles.MaxZoom);
        Assert.True(tiles.CoversTile(new(1, -1, 1)));
        Assert.False(tiles.CoversTile(new(1, 0, 0)));
        Assert.False(tiles.CoversTile(new(0, 0, 0)));
        Assert.Throws<FileNotFoundException>(() => tiles.GetKey(new(1, 0, 0)));
        Assert.Equal(registration.SourceRevision, tiles.GetExpectedSourceRevision(new(1, 1, 1)));
    }

    /// <summary>Duplicate/empty/mixed/out-of-range policies and buffers reject; metadata limits apply before reading input.</summary>
    [Fact]
    public void FiniteAdmissionAndStop()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeoJsonLineTilePolicy([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeoJsonLineTilePolicy(new MapTileId[257]));
        Assert.Throws<ArgumentException>(() => new GeoJsonLineTilePolicy([new(1, 0, 1), new(1, 2, 1)]));
        Assert.Throws<ArgumentException>(() => new GeoJsonLineTilePolicy([new(1, 0, 1), new(2, 0, 1)]));
        Assert.Throws<ArgumentException>(() => new GeoJsonLineTilePolicy([new(17, 0, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeoJsonLineTilePolicy([new(1, 0, 1)], -1));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => new GeoJsonLineTilePolicy([new(1, 0, 1)], cancellationToken: stop.Token));
        using var unreadable = new UnreadableMemory();
        var policy = new GeoJsonLineTilePolicy([new(1, 0, 1)]);
        Assert.Throws<InvalidDataException>(() => new GeoJsonLineRegistration("geo", "v1", new("small", maxDecodedBytes: 4096), "roads", unreadable.Memory, true, tilePolicy: policy));
    }

    /// <summary>One immutable source copy serves distinct tile addresses with buffered source ranges and exact stage authorization.</summary>
    /// <returns>Actual shared manager decode and foreign snapshot rejection.</returns>
    [Fact]
    public async Task FinitePipelineAsync()
    {
        var policy = new GeoJsonLineTilePolicy([new(1, 0, 1), new(1, 1, 1)], (int)(GeoJsonLinePreparation.WorldExtent / 32));
        byte[] input = Input();
        var registration = new GeoJsonLineRegistration("finite", "v1", new("finite"), "roads", input, true, tilePolicy: policy);
        Array.Fill(input, (byte)0);
        var source = new GeoJsonLineSource(registration);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("finite", source, [new GeoJsonLineResourceStage(registration)], memory, new InlineRuntime());
        using ResourceReference<MapTileContent> west = await manager.RetainAsync(registration.GetKey(new(1, 0, 1)));
        using ResourceReference<MapTileContent> east = await manager.RetainAsync(registration.GetKey(new(1, 1, 1)));
        using ResourceLease<MapTileContent> a = west.Pin();
        using ResourceLease<MapTileContent> b = east.Pin();
        Assert.Equal(registration.SourceRevision, a.Value.SourceRevision);
        Assert.Equal(registration.SourceRevision, b.Value.SourceRevision);
        Assert.True(a.Value.Layers[0].Features[0].Paths[0].LineMetrics!.Progress[^1] > 0.5);
        Assert.True(b.Value.Layers[0].Features[0].Paths[0].LineMetrics!.Progress[0] < 0.5);
        Assert.Equal(GeoJsonLinePreparation.WorldExtent / 2, a.Value.Layers[0].Extent);
        Assert.Equal("Road", b.Value.Layers[0].Features[0].Attributes[0].Value);
        var foreign = new GeoJsonLineRegistration("finite", "v1", new("finite"), "roads", Input(), true, tilePolicy: policy);
        await using var mismatch = new ResourceManager("finite-foreign", source, [new GeoJsonLineResourceStage(foreign)], memory, new InlineRuntime());
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await mismatch.RetainAsync(registration.GetKey(new(1, 0, 1))));
    }

    /// <summary>Atomic style binding includes finite address metadata and every tile validation in its shared capacity.</summary>
    [Fact]
    public void FiniteStyleCapacity()
    {
        string data = System.Text.Encoding.UTF8.GetString(Input());
        string json = "{\"version\":8,\"sources\":{\"route\":{\"type\":\"geojson\",\"lineMetrics\":true,\"data\":" + data + "}},\"layers\":[{\"id\":\"road\",\"type\":\"line\",\"source\":\"route\",\"paint\":{\"line-color\":\"blue\"}}]}";
        var policy = new GeoJsonLineTilePolicy([new(1, 0, 1), new(1, 1, 1)], 32);
        GeoJsonLineStylePreparation Make(MapTileLoadProfile profile) => GeoJsonLineStylePreparation.Create(json, "route", "finite", "v1", profile, "synthetic", tilePolicy: policy);
        GeoJsonLineStylePreparation prepared = Make(new("finite"));
        Assert.Same(policy, prepared.Registration.TilePolicy);
        Assert.Equal(1, prepared.Tiles.MinZoom);
        int inputBytes = System.Text.Encoding.UTF8.GetByteCount(json);
        int decoded = checked((int)(prepared.PeakPreparationBytes - inputBytes));
        Assert.Equal(prepared.PeakPreparationBytes, Make(new("finite", maxDecodedBytes: decoded, maxReservationBytesPerTile: prepared.PeakPreparationBytes)).PeakPreparationBytes);
        Assert.Throws<InvalidDataException>(() => Make(new("finite", maxDecodedBytes: decoded - 1)));
    }
}
