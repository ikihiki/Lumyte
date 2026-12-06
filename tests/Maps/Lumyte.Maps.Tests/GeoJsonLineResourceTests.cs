using System.Security.Cryptography;
using System.Text;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Immutable portable lineMetrics registration and actual resource pipeline admission.</summary>
public sealed partial class GeoJsonLineResourceTests
{
    /// <summary>Private bytes, observed revision, manifest and decoded source fractions agree after caller mutation.</summary>
    /// <returns>Actual shared-resource preparation and independent stream ownership checks.</returns>
    [Fact]
    public async Task ImmutableSnapshotAndPipelineAsync()
    {
        byte[] input = Input();
        string revision = Convert.ToHexString(SHA256.HashData(input));
        var registration = new GeoJsonLineRegistration("geo", "v1", new("geo"), "roads", input, true);
        var tiles = new GeoJsonLineTileSet(registration, "synthetic source");
        var source = new GeoJsonLineSource(registration);
        input.AsSpan().Clear();
        ResourceKey<MapTileContent> key = tiles.GetKey(new(0, 1, 0));
        Assert.Equal(revision, tiles.GetExpectedSourceRevision(new(0, 0, 0)));
        Assert.Equal(key, registration.GetKey(new(0, 0, 0)));
        Assert.True(tiles.CoversTile(new(0, -1, 0)));
        Assert.False(tiles.CoversTile(new(1, 0, 0)));
        await using ResourceSourceSnapshot snapshot = await source.OpenSnapshotAsync(key.Address.Id);
        Assert.Equal(revision, snapshot.Revision);
        Assert.Equal(revision, await source.GetRevisionAsync(key.Address.Id));
        await using Stream stream = await snapshot.OpenReadAsync();
        Assert.False(stream.CanWrite);
        Assert.False(((MemoryStream)stream).TryGetBuffer(out _));
        await snapshot.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await snapshot.OpenReadAsync());
        using var copied = new MemoryStream();
        await stream.CopyToAsync(copied);
        Assert.Equal(revision, Convert.ToHexString(SHA256.HashData(copied.ToArray())));

        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("geo-source", source, [new GeoJsonLineResourceStage(registration)], memory, new InlineRuntime());
        using ResourceReference<MapTileContent> reference = await manager.RetainAsync(key);
        using ResourceLease<MapTileContent> lease = reference.Pin();
        Assert.Equal(revision, lease.Value.SourceRevision);
        Assert.True(lease.Value.Layers[0].Features[0].Paths[0].LineMetrics!.CoversCompleteComponent);
        Assert.Equal("Road", lease.Value.Layers[0].Features[0].Attributes[0].Value);
    }

    /// <summary>Equal bytes do not authorize a different registration's stage or a modified decoder address.</summary>
    /// <returns>Actual manager rejection without adopting foreign content.</returns>
    [Fact]
    public async Task ExactStageAndAddressAsync()
    {
        var profile = new MapTileLoadProfile("shared");
        var first = new GeoJsonLineRegistration("geo", "v1", profile, "roads", Input(), true);
        var other = new GeoJsonLineRegistration("geo", "v1", profile, "roads", Input(), true);
        ResourceKey<MapTileContent> key = first.GetKey(new(0, 0, 0));
        Assert.Equal(key, other.GetKey(new(0, 0, 0)));
        var source = new GeoJsonLineSource(first);
        await using var memory = new MemoryManager();
        await using var mismatch = new ResourceManager("geo-mismatch", source, [new GeoJsonLineResourceStage(other)], memory, new InlineRuntime());
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await mismatch.RetainAsync(key));
        var wrong = new ResourceKey<MapTileContent>(key.Address.Id, variant: "wrong-policy");
        await using var wrongPolicy = new ResourceManager("geo-wrong-policy", source, [new GeoJsonLineResourceStage(first)], memory, new InlineRuntime());
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await wrongPolicy.RetainAsync(wrong));
    }

    /// <summary>Dataset/content, exact bytes, layer and profile all partition cache identity.</summary>
    [Fact]
    public void IdentityAndWorldCoverage()
    {
        ResourceKey<MapTileContent> Key(string data = "geo", string version = "v1", string layer = "roads", string profile = "p", byte[]? input = null) =>
            new GeoJsonLineRegistration(data, version, new(profile), layer, input ?? Input(), true).GetKey(new(0, 0, 0));
        ResourceKey<MapTileContent> baseline = Key();
        Assert.NotEqual(baseline, Key(data: "other"));
        Assert.NotEqual(baseline, Key(version: "v2"));
        Assert.NotEqual(baseline, Key(layer: "water"));
        Assert.NotEqual(baseline, Key(profile: "other"));
        Assert.NotEqual(baseline, Key(input: Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Input()) + " ")));
        var registration = new GeoJsonLineRegistration("geo", "v1", new("geo"), "roads", Input(), true);
        Assert.Throws<ArgumentOutOfRangeException>(() => registration.GetKey(new(1, 0, 0)));
        Assert.Throws<ArgumentException>(() => new GeoJsonLineTileSet(registration, new string('a', 4097)));
        Assert.Throws<ArgumentException>(() => new GeoJsonLineTileSet(registration, string.Empty));
    }

    /// <summary>Policy/capacity/stop rejection happens before reading a prohibited caller buffer.</summary>
    [Fact]
    public void PreflightBeforeCopy()
    {
        using var unreadable = new UnreadableMemory();
        Assert.Throws<NotSupportedException>(() => new GeoJsonLineRegistration("geo", "v1", new("geo"), "roads", unreadable.Memory, false));
        Assert.Throws<InvalidDataException>(() => new GeoJsonLineRegistration("geo", "v1", new("input", maxInputBytes: 15), "roads", unreadable.Memory, true));
        Assert.Throws<InvalidDataException>(() => new GeoJsonLineRegistration("geo", "v1", new("dom", maxDecodedBytes: 767), "roads", unreadable.Memory, true));
        Assert.Throws<InvalidDataException>(() => new GeoJsonLineRegistration("geo", "v1", new("peak", maxReservationBytesPerTile: 799), "roads", unreadable.Memory, true));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => new GeoJsonLineRegistration("geo", "v1", new("geo"), "roads", unreadable.Memory, true, cancelled.Token));
    }

    /// <summary>Unknown source IDs, range reads, cancelled reads and malformed content are explicit failures.</summary>
    /// <returns>Actual manager and snapshot failure checks.</returns>
    [Fact]
    public async Task MissingCancelledAndMalformedAsync()
    {
        var registration = new GeoJsonLineRegistration("geo", "v1", new("geo"), "roads", Input(), true);
        var source = new GeoJsonLineSource(registration);
        Assert.Null(await source.GetRevisionAsync(new("missing")));
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await source.OpenSnapshotAsync(new("missing")));
        await using ResourceSourceSnapshot snapshot = await source.OpenSnapshotAsync(registration.GetKey(new(0, 0, 0)).Address.Id);
        await Assert.ThrowsAsync<NotSupportedException>(async () => await snapshot.OpenReadAsync(1));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await source.OpenSnapshotAsync(snapshot.Id, cancelled.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await source.GetRevisionAsync(snapshot.Id, cancelled.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await snapshot.OpenReadAsync(cancellationToken: cancelled.Token));
        var invalid = new GeoJsonLineRegistration("bad", "v1", new("bad"), "roads", Encoding.UTF8.GetBytes("{}"), true);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("geo-invalid", new GeoJsonLineSource(invalid), [new GeoJsonLineResourceStage(invalid)], memory, new InlineRuntime());
        await Assert.ThrowsAsync<InvalidDataException>(async () => await manager.RetainAsync(invalid.GetKey(new(0, 0, 0))));
    }

    private static byte[] Input() => Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}""");

    private sealed class InlineRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class UnreadableMemory : System.Buffers.MemoryManager<byte>
    {
        public override Memory<byte> Memory => CreateMemory(16);

        public override Span<byte> GetSpan() => throw new InvalidOperationException("Payload read before admission.");

        public override System.Buffers.MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        public override void Unpin()
        {
        }

        protected override void Dispose(bool disposing)
        {
        }
    }
}
