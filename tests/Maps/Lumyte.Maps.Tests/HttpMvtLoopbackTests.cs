using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Lumyte.Maps.Http;
using Lumyte.Maps.Images.Stb;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Lumyte.Maps.Tests;

/// <summary>Real native sockets, framing, compression and cancellation, using only loopback HTTP.</summary>
/// <param name="output">Functional fixture counters.</param>
public sealed class HttpMvtLoopbackTests(ITestOutputHelper output)
{
    /// <summary>A scoped style URL prepares finite routes, decodes all required sources and bootstraps the own map session.</summary>
    /// <param name="missing">Fail a required source tile instead of publishing a partial composite.</param>
    /// <returns>Real style/MVT requests, exact prepared graph use and drained session/manager/source shutdown.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativePreparedStylePipelineAsync(bool missing)
    {
        const string Json = "{\"version\":8,\"sources\":{\"a\":{\"type\":\"vector\",\"tiles\":[\"a/{z}/{x}/{y}.pbf\"],\"maxzoom\":0},\"b\":{\"type\":\"vector\",\"tiles\":[\"b/{z}/{x}/{y}.pbf\"],\"maxzoom\":0}},\"layers\":[{\"id\":\"a\",\"type\":\"line\",\"source\":\"a\",\"source-layer\":\"roads\",\"paint\":{\"line-color\":\"red\"}},{\"id\":\"b\",\"type\":\"line\",\"source\":\"b\",\"source-layer\":\"roads\",\"paint\":{\"line-color\":\"blue\"}}]}";
        byte[] payload = MvtDecoderTests.Tile("roads", 4096, [9, 4096, 4096, 10, 200, 0]);
        await using var server = new Loopback((_, request) => Task.FromResult(request.Contains("style.json", StringComparison.Ordinal) ? Response(200, Encoding.UTF8.GetBytes(Json)) : missing && request.Contains("/b/", StringComparison.Ordinal) ? Response(404, []) : Response(200, payload, "ETag: \"one\"")));
        var policy = new HttpMvtPolicy(server.Scope, "public");
        await using var styles = new HttpMapLibreStyleLoader(policy, 4096);
        MapLibreStyleDocument document = await styles.LoadAsync(new(server.Scope, "style.json"));
        await using var manifests = new HttpTileJsonLoader(policy, 256);
        MapLibreResolvedVectorSources resolved = await document.ResolveVectorSourcesAsync(manifests, ["a", "b"], 1024 * 1024);
        var leaf = new MapTileLoadProfile("prepared-leaf", maxDecodedBytes: 1024 * 1024, maxFeatures: 10, maxVertices: 100, maxReservationBytesPerTile: 8 * 1024 * 1024);
        var bindings = new Dictionary<string, MapLibreVectorSourceBinding> { ["a"] = new("prepared-a", "v1", leaf, "credit-a"), ["b"] = new("prepared-b", "v1", leaf, "credit-b") };
        MapLibrePreparedVectorSources prepared = resolved.Prepare(bindings, [new(0, 0, 0)]);
        bindings.Clear();
        var aggregate = new MapTileLoadProfile("prepared-composite", maxDecodedBytes: 16 * 1024 * 1024, maxFeatures: 20, maxVertices: 200, maxReservationBytesPerTile: 32 * 1024 * 1024);
        MapCompositeTileSet tiles = prepared.CreateCompositeTileSet("prepared", "v1", "prepared", aggregate, "credits");
        MapStyle style = tiles.Composition.ParseStyle(document.Json, tiles.SchemaId, "v1");
        Assert.Equal(1, server.Count);
        await using HttpMvtSourceGroup group = prepared.CreateSourceGroup(prepared.TransportResidentBytes, prepared.TransportMaxInFlight);
        Assert.Equal(1, server.Count);
        await using MemoryManager memory = new();
        await using ResourceManager manager = new("prepared-pipeline", group, [tiles.CreateStage(group.Stage)], memory, new GroupRuntime());
        if (missing)
        {
            await Assert.ThrowsAsync<FileNotFoundException>(async () => await manager.RetainAsync(tiles.GetKey(new(0, 0, 0))));
            await manager.DisposeAsync();
            return;
        }

        using (ResourceReference<MapTileContent> reference = await manager.RetainAsync(tiles.GetKey(new(0, 0, 0))))
        using (ResourceLease<MapTileContent> lease = reference.Pin())
        {
            Assert.Equal(2, lease.Value.Layers.Length);
            Assert.NotEqual(lease.Value.Layers[0].Name, lease.Value.Layers[1].Name);
        }

        Assert.Equal(3, server.Count);
        await using var session = new MapSession(manager, tiles, style, new(), prepared.Candidates);
        session.SetViewport(new(100, 100));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (session.PublishedTiles == 0)
        {
            session.Advance();
            await Task.Delay(1, deadline.Token);
        }

        var canvas = new Lumyte.Graphics.Drawing2D.Canvas2D();
        canvas.Begin();
        session.Record(canvas);
        Assert.True(canvas.End().Count >= 2);
        Assert.Equal(3, server.Count);
        session.BeginStop();
        await session.DisposeAsync();
        Assert.True(session.IsStopped);
        Assert.Equal(0, session.ResidentCpuBytes);
        await manager.DisposeAsync();
    }

    /// <summary>Two independent finite sources decode through one manager without registration or cache aliasing.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeGroupedSourcesAsync()
    {
        byte[] roads = MvtDecoderTests.Tile("roads", 4096, [9, 0, 0, 10, 2, 2]);
        byte[] water = MvtDecoderTests.Tile("roads", 4096, [9, 0, 0, 10, 4, 4]);
        await using var server = new Loopback((_, request) => Task.FromResult(Response(200, request.Contains("a.pbf", StringComparison.Ordinal) ? roads : water, "ETag: \"one\"")));
        var policy = new HttpMvtPolicy(server.Scope, "public");
        MapTileId tile = new(0, 0, 0);
        var first = new HttpMvtRegistration("a", "v1", new("p"), policy, new Dictionary<MapTileId, Uri> { [tile] = new(server.Scope, "a.pbf") });
        var second = new HttpMvtRegistration("b", "v1", new("p"), policy, new Dictionary<MapTileId, Uri> { [tile] = new(server.Scope, "b.pbf") });
        await using var group = new HttpMvtSourceGroup([first, second], 2 * policy.MaxResidentBytes, 2 * policy.MaxInFlight);
        await using MemoryManager memory = new();
        await using ResourceManager manager = new("grouped", group, [group.Stage], memory, new GroupRuntime());
        using (ResourceReference<MapTileContent> a = await manager.RetainAsync(first.GetKey(tile)))
        using (ResourceReference<MapTileContent> b = await manager.RetainAsync(second.GetKey(tile)))
        using (ResourceLease<MapTileContent> left = a.Pin())
        using (ResourceLease<MapTileContent> right = b.Pin())
        {
            Assert.Equal("roads", Assert.Single(left.Value.Layers).Name);
            Assert.Equal("roads", Assert.Single(right.Value.Layers).Name);
            Assert.NotEqual(left.Value.SourceRevision, right.Value.SourceRevision);
            Assert.Equal(2, server.Count);
        }

        await manager.DisposeAsync();
        await group.DisposeAsync();
        await group.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => { _ = group.GetRevisionAsync(first.GetKey(tile).Address.Id); });
    }

    /// <summary>HTTP dependencies are acquired atomically and adopted by one session, or fail without partial output.</summary>
    /// <param name="missing">Whether the second required source is missing.</param>
    /// <param name="outside">Whether the second source is known to exclude the requested zoom.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task NativeCompositeSessionAsync(bool missing, bool outside)
    {
        byte[] payload = MvtDecoderTests.Tile("roads", 4096, [9, 0, 0, 10, 2, 2]);
        await using var server = new Loopback((count, _) => Task.FromResult(missing && count == 2 ? Response(404, []) : Response(200, payload, "ETag: \"one\"")));
        var policy = new HttpMvtPolicy(server.Scope, "public");
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}.pbf"],"maxzoom":0,"attribution":"Fixture"}""", new(server.Scope, "source.json"), policy);
        var a = MapLibreHttpTileSet.Create(manifest, "a", "v1", new("p"), [new(0, 0, 0)], "fallback");
        MapLibreTileJson otherManifest = outside ? MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}.pbf"],"minzoom":1,"maxzoom":1,"attribution":"Fixture"}""", new(server.Scope, "source.json"), policy) : manifest;
        var b = MapLibreHttpTileSet.Create(otherManifest, "b", "v1", new("p"), [outside ? new(1, 0, 0) : new(0, 0, 0)], "fallback");
        var profile = new MapTileLoadProfile("composite", maxDecodedBytes: 48 * 1024 * 1024, maxFeatures: 200000, maxVertices: 2000000, maxReservationBytesPerTile: 80 * 1024 * 1024);
        var tiles = MapCompositeTileSet.Create("combined", "v1", "combined", new Dictionary<string, MapTileSet> { ["a"] = a, ["b"] = b }, [new(0, 0, 0)], profile, "Fixture");
        await using var group = new HttpMvtSourceGroup([a.Registration, b.Registration], 2 * policy.MaxResidentBytes, 2 * policy.MaxInFlight);
        await using MemoryManager memory = new();
        await using ResourceManager manager = new("composite-session", group, [tiles.CreateStage(group.Stage)], memory, new GroupRuntime());
        if (missing)
        {
            await Assert.ThrowsAsync<FileNotFoundException>(async () => await manager.RetainAsync(tiles.GetKey(new(0, 0, 0))));
            Assert.Equal(outside ? 1 : 2, server.Count);
            await manager.DisposeAsync();
            return;
        }

        using (ResourceReference<MapTileContent> reference = await manager.RetainAsync(tiles.GetKey(new(0, 0, 0))))
        using (ResourceLease<MapTileContent> lease = reference.Pin())
        {
            Assert.Equal(outside ? 1 : 2, lease.Value.Layers.Length);
            if (!outside)
            {
                Assert.NotEqual(lease.Value.Layers[0].Name, lease.Value.Layers[1].Name);
            }

            Assert.True(lease.Value.RetainedBytes > 0);
        }

        Assert.Equal(outside ? 1 : 2, server.Count);
        MapStyle style = tiles.Composition.ParseStyle("""{"version":8,"sources":{"a":{"type":"vector"},"b":{"type":"vector"}},"layers":[{"id":"a","type":"line","source":"a","source-layer":"roads"},{"id":"b","type":"line","source":"b","source-layer":"roads"}]}""", tiles.SchemaId, "v1");
        await using var session = new MapSession(manager, tiles, style, new(), tiles.TileIds);
        session.SetViewport(new(100, 100));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (session.PublishedTiles == 0)
        {
            session.Advance();
            await Task.Delay(1, deadline.Token);
        }

        Assert.Equal(1, session.PublishedTiles);
        Assert.Equal(outside ? 1 : 2, server.Count);
        session.BeginStop();
        await session.DisposeAsync();
        Assert.True(session.IsStopped);
        Assert.Equal(0, session.ResidentCpuBytes);
        await manager.DisposeAsync();
    }

    /// <summary>Different source maximum zooms use one shared ancestor dependency across two child composites.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeCompositeOverzoomAsync()
    {
        byte[] payload = MvtDecoderTests.Tile("roads", 4096, [9, 0, 0, 10, 2, 2]);
        await using var server = new Loopback((_, _) => Task.FromResult(Response(200, payload, "ETag: \"one\"")));
        var policy = new HttpMvtPolicy(server.Scope, "public");
        var low = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}.pbf"],"maxzoom":0,"attribution":"Fixture"}""", new(server.Scope, "source.json"), policy);
        var high = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}.pbf"],"minzoom":1,"maxzoom":1,"attribution":"Fixture"}""", new(server.Scope, "source.json"), policy);
        var leafProfile = new MapTileLoadProfile("small", maxDecodedBytes: 1024 * 1024, maxFeatures: 10, maxVertices: 100, maxReservationBytesPerTile: 8 * 1024 * 1024);
        MapTileId[] children = [new(1, 0, 0), new(1, 1, 0)];
        var a = MapLibreHttpTileSet.Create(low, "a", "v1", leafProfile, [new(0, 0, 0)], "credit");
        var b = MapLibreHttpTileSet.Create(high, "b", "v1", leafProfile, children, "credit");
        var profile = new MapTileLoadProfile("combined", maxDecodedBytes: 16 * 1024 * 1024, maxFeatures: 20, maxVertices: 200, maxReservationBytesPerTile: 32 * 1024 * 1024);
        var sources = new Dictionary<string, MapTileSet> { ["a"] = a, ["b"] = b };
        var tiles = MapCompositeTileSet.Create("overzoom", "v1", "combined", sources, children, profile, "credit", maxOverzoom: 1);
        Assert.Throws<ArgumentException>(() => MapCompositeTileSet.Create("overzoom", "v1", "combined", sources, children, profile, "credit", maxOverzoom: 9));
        Assert.Throws<ArgumentException>(() => MapCompositeTileSet.Create("overzoom", "v1", "combined", sources, children, new("small", maxReservationBytesPerTile: 1), "credit", maxOverzoom: 1));
        await using var group = new HttpMvtSourceGroup([a.Registration, b.Registration], 2 * policy.MaxResidentBytes, 2 * policy.MaxInFlight);
        await using MemoryManager memory = new();
        await using ResourceManager manager = new("composite-overzoom", group, [tiles.CreateStage(group.Stage)], memory, new GroupRuntime());
        foreach (MapTileId child in children)
        {
            using ResourceReference<MapTileContent> reference = await manager.RetainAsync(tiles.GetKey(child));
            using ResourceLease<MapTileContent> lease = reference.Pin();
            Assert.Equal(2, lease.Value.Layers.Length);
            MapPoint projected = lease.Value.Layers[0].Features[0].Paths[0].Points[0];
            Assert.Equal(new MapPoint(-child.X * 4096, 0), projected);
            Assert.Equal(new MapPoint(0, 0), lease.Value.Layers[1].Features[0].Paths[0].Points[0]);
        }

        Assert.Equal(3, server.Count);
        var style = new MapStyle(tiles.SchemaId, "v1", default, []);
        await using var session = new MapSession(manager, tiles, style, new(), tiles.TileIds);
        session.SetViewport(new(256, 256));
        session.SetCamera(new(0, 0, 1));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (session.PublishedTiles < 2)
        {
            session.Advance();
            await Task.Delay(1, deadline.Token);
        }

        Assert.Equal(3, server.Count);
        session.BeginStop();
        await session.DisposeAsync();
        Assert.True(session.IsStopped);
        Assert.Equal(0, session.ResidentCpuBytes);
        await manager.DisposeAsync();
    }

    /// <summary>Native atlas transport acquires exact JSON/PNG media and returns pixels independent of loader shutdown.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeSpriteAtlasAsync()
    {
        byte[] png = StbImageNext.Encoders.PngEncoder.EncodeToByteArray(new byte[] { 10, 20, 30, 128 }, 1, 1, StbImageNext.ColorComponents.RedGreenBlueAlpha);
        await using var server = new Loopback((_, request) => Task.FromResult(request.Contains("atlas@2x.json", StringComparison.Ordinal)
            ? Response(200, Encoding.UTF8.GetBytes("""{"icon":{"x":0,"y":0,"width":1,"height":1,"pixelRatio":2}}"""), mediaType: "application/json")
            : Response(200, png, mediaType: "image/png")));
        await using var loader = new HttpSpriteAtlasLoader(new(server.Scope, "public"), 256, 1024, 4);
        MapLibreSpriteSource declaration = Assert.Single(MapLibreSpriteSource.Parse("""{"version":8,"sprite":[{"id":"custom","url":"atlas"}]}""", new(server.Scope, "style.json"), new(server.Scope, "public"), 2));
        using MapLibreSpritePixels pixels = await loader.LoadSourceAsync(declaration);
        Assert.Equal("custom:icon", declaration.QualifyImageName("icon"));
        Assert.Equal(2, pixels.Manifest.Entries["icon"].PixelRatio);
        await loader.DisposeAsync();
        byte[] rgba = new byte[4];
        pixels.CopySpriteTo("icon", rgba);
        Assert.Equal(new byte[] { 10, 20, 30, 128 }, rgba);
        Assert.Equal(2, server.Count);
    }

    /// <summary>Native source handles conditional 304, 404, 401 and selected 429/5xx retries.</summary>
    /// <param name="status">Initial server status.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData(200)]
    [InlineData(304)]
    [InlineData(404)]
    [InlineData(401)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(504)]
    public async Task NativeStatusAndRetryAsync(int status)
    {
        byte[] payload = [1, 2, 3];
        await using var server = new Loopback((count, _) => Task.FromResult(count == 1 && status != 200
            ? Response(status, [], status is 429 or 500 or 502 or 503 or 504 ? "Retry-After: 0" : null)
            : Response(200, payload, "ETag: \"one\"")));
        HttpMvtRegistration registration = Registration(server.Scope);
        await using var source = new HttpMvtSource(registration);
        ResourceId id = registration.GetKey(new(0, 0, 0)).Address.Id;
        switch (status)
        {
            case 304:
                await Assert.ThrowsAsync<InvalidDataException>(async () => await source.GetRevisionAsync(id));
                break;
            case 404:
                Assert.Null(await source.GetRevisionAsync(id));
                Assert.Null(await source.GetRevisionAsync(id));
                Assert.Equal(1, server.Count);
                break;
            case 401:
                await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await source.GetRevisionAsync(id));
                Assert.Equal(1, server.Count);
                break;
            default:
                Assert.Equal(Convert.ToHexString(SHA256.HashData(payload)), await source.GetRevisionAsync(id));
                Assert.Equal(status == 200 ? 1 : 2, server.Count);
                break;
        }
    }

    /// <summary>Conditional requests carry the validator and a 304 retains the exact accepted content hash.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeConditional304Async()
    {
        await using var server = new Loopback((count, request) =>
        {
            if (count == 1)
            {
                return Task.FromResult(Response(200, [1], "ETag: \"one\""));
            }

            Assert.Contains("If-None-Match: \"one\"", request, StringComparison.OrdinalIgnoreCase);
            return Task.FromResult(Response(304, [], "ETag: \"one\""));
        });
        var clock = new OffsetClock();
        HttpMvtRegistration registration = Registration(server.Scope);
        await using var source = new HttpMvtSource(registration, timeProvider: clock);
        ResourceId id = registration.GetKey(new(0, 0, 0)).Address.Id;
        string? revision = await source.GetRevisionAsync(id);
        clock.Offset = TimeSpan.FromSeconds(31);
        Assert.Equal(revision, await source.GetRevisionAsync(id));
        Assert.Equal(2, server.Count);
    }

    /// <summary>Real HTTP framing rejects truncation and the counted source rejects unknown-length overflows.</summary>
    /// <param name="mode">Invalid framing or capacity mode.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData("truncated")]
    [InlineData("unknown")]
    [InlineData("wire")]
    [InlineData("gzip")]
    [InlineData("br")]
    public async Task NativeFramingAndCapacityAsync(string mode)
    {
        byte[] body = new byte[1025];
        string? extra = null;
        if (mode is "gzip" or "br")
        {
            using var output = new MemoryStream();
            using (Stream compressor = mode == "gzip" ? new GZipStream(output, CompressionLevel.SmallestSize, true) : new BrotliStream(output, CompressionLevel.SmallestSize, true))
            {
                compressor.Write(body);
            }

            body = output.ToArray();
            extra = $"Content-Encoding: {mode}";
        }

        byte[] response = mode == "truncated" ? Response(200, [1], length: 99) : Response(200, body, extra, length: mode is "unknown" or "wire" ? -1 : null);
        await using var server = new Loopback((_, _) => Task.FromResult(response));
        HttpMvtRegistration registration = Registration(server.Scope, maxWire: mode == "wire" ? 16 : 4096, maxExpanded: 1024);
        await using var source = new HttpMvtSource(registration);
        if (mode == "truncated")
        {
            await Assert.ThrowsAnyAsync<IOException>(async () => await source.GetRevisionAsync(registration.GetKey(new(0, 0, 0)).Address.Id));
        }
        else
        {
            await Assert.ThrowsAsync<InvalidDataException>(async () => await source.GetRevisionAsync(registration.GetKey(new(0, 0, 0)).Address.Id));
        }
    }

    /// <summary>Actual native response reads terminate on source stop even after headers have arrived.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeStoppingCancelsBodyReadAsync()
    {
        await using var server = new Loopback((_, _) => Task.FromResult(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: 100\r\nConnection: close\r\n\r\n")), holdOpen: true);
        HttpMvtRegistration registration = Registration(server.Scope);
        await using var source = new HttpMvtSource(registration);
        Task<string?> read = source.GetRevisionAsync(registration.GetKey(new(0, 0, 0)).Address.Id).AsTask();
        await server.RequestArrived.Task;
        await source.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await read);
    }

    /// <summary>Manual native redirect follows a scoped relative path but never cross-origin.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeRedirectRejectsDifferentPortAsync()
    {
        await using var server = new Loopback((_, _) => Task.FromResult(Response(302, [], "Location: http://127.0.0.1:1/tiles/no.pbf")));
        HttpMvtRegistration registration = Registration(server.Scope);
        await using var source = new HttpMvtSource(registration, new("Bearer", "local-fixture"));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await source.GetRevisionAsync(registration.GetKey(new(0, 0, 0)).Address.Id));
        Assert.Equal(1, server.Count);
    }

    /// <summary>A total deadline cancels a native response using injected deterministic timers.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeDeadlineUsesInjectedTimerAsync()
    {
        await using var server = new Loopback((_, _) => Task.FromResult(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: 100\r\nConnection: close\r\n\r\n")), holdOpen: true);
        var clock = new HttpMvtTests.ManualTime();
        HttpMvtRegistration registration = Registration(server.Scope);
        await using var source = new HttpMvtSource(registration, timeProvider: clock);
        Task<string?> pending = source.GetRevisionAsync(registration.GetKey(new(0, 0, 0)).Address.Id).AsTask();
        await server.RequestArrived.Task;
        clock.Advance(TimeSpan.FromSeconds(20));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
    }

    /// <summary>Actual native HTTP accepts case-insensitive representation tokens.</summary>
    /// <param name="coding">Mixed-case coding.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData("GZip")]
    [InlineData("BR")]
    public async Task NativeMixedCaseTokensAsync(string coding)
    {
        byte[] payload = [1, 2, 3];
        using var output = new MemoryStream();
        using (Stream encoder = coding == "GZip" ? new GZipStream(output, CompressionLevel.SmallestSize, true) : new BrotliStream(output, CompressionLevel.SmallestSize, true))
        {
            encoder.Write(payload);
        }

        byte[] response = Response(200, output.ToArray(), $"Content-Encoding: {coding}");
        string header = Encoding.Latin1.GetString(response).Replace("application/vnd.mapbox-vector-tile", "Application/Vnd.Mapbox-Vector-Tile", StringComparison.Ordinal);
        await using var server = new Loopback((_, _) => Task.FromResult(Encoding.Latin1.GetBytes(header)));
        HttpMvtRegistration registration = Registration(server.Scope);
        await using var source = new HttpMvtSource(registration);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(payload)), await source.GetRevisionAsync(registration.GetKey(new(0, 0, 0)).Address.Id));
        Assert.Equal(1, server.Count);
    }

    /// <summary>Unread keep-alive bodies must close within the operation cleanup budget, not drain after terminal admission.</summary>
    /// <param name="status">Redirect, retry or content rejection.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData(302)]
    [InlineData(503)]
    [InlineData(200)]
    public async Task NativeUnreadKeepAliveDoesNotDrainAsync(int status)
    {
        await using var server = new UnreadKeepAlive(status);
        HttpMvtRegistration registration = Registration(server.Scope);
        await using var source = new HttpMvtSource(registration);
        Task<string?> operation = source.GetRevisionAsync(registration.GetKey(new(0, 0, 0)).Address.Id).AsTask();
        if (status == 200)
        {
            await Assert.ThrowsAsync<InvalidDataException>(async () => await operation);
        }
        else
        {
            Assert.NotNull(await operation);
        }

        // The body is withheld behind a barrier. No wall-clock throughput assertion:
        // one second is the fixture's functional terminal socket-cleanup deadline.
        await server.FirstClosed.Task.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(status == 200 ? 1 : 2, server.Accepted);
        Assert.Equal(1, server.ClosedUnread);
        await source.DisposeAsync();
        server.ReleaseBody.TrySetResult();
        await server.DelayedBodyFinished.Task;
        Assert.Equal(0, server.DelayedBodyWrites);
        Assert.Equal(0, server.UnreadConnections);
        output.WriteLine($"keep-alive status={status}: accepted={server.Accepted}; closed-unread={server.ClosedUnread}; delayed-body-writes={server.DelayedBodyWrites}; unread-after-stop={server.UnreadConnections}");
    }

    /// <summary>Accept shutdown errors are ignored only after cancellation, not during normal operation.</summary>
    /// <param name="disposed">Whether accept reports a disposed socket rather than an aborted socket.</param>
    /// <param name="stopping">Whether the error occurs after shutdown begins.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task NativeLoopbackAcceptShutdownAsync(bool disposed, bool stopping)
    {
        Exception failure = disposed ? new ObjectDisposedException(nameof(Socket)) : new SocketException((int)SocketError.OperationAborted);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new Loopback((_, _) => Task.FromResult(Response(200, [])), accept: async (_, token) =>
        {
            entered.TrySetResult();
            if (stopping)
            {
                using CancellationTokenRegistration registration = token.Register(() => release.TrySetResult());
                await release.Task;
            }

            throw failure;
        });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if (stopping)
        {
            await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        }
        else
        {
            // The synchronous accept failure is already recorded before DisposeAsync cancels.
            Exception? actual = await Record.ExceptionAsync(() => server.DisposeAsync().AsTask());
            Assert.Same(failure, actual);
        }
    }

    /// <summary>Shutdown must not hide response-handler failures with the same exception types.</summary>
    /// <param name="disposed">Whether the handler fails with a disposed socket.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeLoopbackResponseFailureDuringStopAsync(bool disposed)
    {
        Exception failure = disposed ? new ObjectDisposedException(nameof(Socket)) : new SocketException((int)SocketError.OperationAborted);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new Loopback(async (_, _) =>
        {
            entered.TrySetResult();
            await release.Task;
            throw failure;
        });
        using var client = new TcpClient();
        await client.ConnectAsync(server.Scope.Host, server.Scope.Port);
        await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes("GET /tiles/0.pbf HTTP/1.1\r\nHost: localhost\r\n\r\n"));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Task stopping = server.DisposeAsync().AsTask();
        release.TrySetResult();
        Exception? actual = await Record.ExceptionAsync(() => stopping.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Same(failure, actual);
    }

    /// <summary>A listener with a real pending accept can be shut down without a client.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeLoopbackPendingAcceptStopsAsync()
    {
        var server = new Loopback((_, _) => Task.FromResult(Response(200, [])));
        await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(0, server.Count);
    }

    private static HttpMvtRegistration Registration(Uri scope, int maxWire = 4096, int maxExpanded = 4096) => new("native-local", "1", new("native"), new(scope, "fixture", maxWireBytes: maxWire, maxExpandedBytes: maxExpanded), new Dictionary<MapTileId, Uri> { [new(0, 0, 0)] = new(scope, "0.pbf") });

    private static byte[] Response(int status, byte[] body, string? extra = null, int? length = null, string mediaType = "application/vnd.mapbox-vector-tile")
    {
        string headers = $"HTTP/1.1 {status} fixture\r\nContent-Type: {mediaType}\r\nConnection: close\r\n";
        if (length != -1)
        {
            headers += $"Content-Length: {length ?? body.Length}\r\n";
        }

        if (extra is not null)
        {
            headers += extra + "\r\n";
        }

        return [.. Encoding.ASCII.GetBytes(headers + "\r\n"), .. body];
    }

    private sealed class GroupRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class UnreadKeepAlive : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _run;
        private int _accepted;
        private int _closed;
        private int _writes;

        internal UnreadKeepAlive(int status)
        {
            _listener.Start();
            Scope = new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/tiles/");
            _run = RunAsync(status);
        }

        internal Uri Scope { get; }

        internal int Accepted => Volatile.Read(ref _accepted);

        internal int ClosedUnread => Volatile.Read(ref _closed);

        internal int DelayedBodyWrites => Volatile.Read(ref _writes);

        internal int UnreadConnections => 1 - ClosedUnread;

        internal TaskCompletionSource FirstClosed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource ReleaseBody { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource DelayedBodyFinished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask DisposeAsync()
        {
            ReleaseBody.TrySetResult();
            await _stop.CancelAsync();
            _listener.Stop();
            try
            {
                await _run;
            }
            catch (OperationCanceledException)
            {
            }

            _stop.Dispose();
        }

        private static async Task ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(cancellationToken)))
            {
            }
        }

        private async Task RunAsync(int status)
        {
            using TcpClient first = await _listener.AcceptTcpClientAsync(_stop.Token);
            Interlocked.Increment(ref _accepted);
            await using NetworkStream stream = first.GetStream();
            await ReadRequestAsync(stream, _stop.Token);
            string extra = status == 302 ? "Location: next.pbf\r\n" : status == 503 ? "Retry-After: 0\r\n" : string.Empty;
            byte[] headers = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} fixture\r\nContent-Type: text/plain\r\nContent-Length: 64\r\nConnection: keep-alive\r\n{extra}\r\n");
            await stream.WriteAsync(headers, _stop.Token);
            Task closed = MonitorClosedAsync(stream);
            if (status != 200)
            {
                using TcpClient next = await _listener.AcceptTcpClientAsync(_stop.Token);
                Interlocked.Increment(ref _accepted);
                await using NetworkStream nextStream = next.GetStream();
                await ReadRequestAsync(nextStream, _stop.Token);
                await nextStream.WriteAsync(Response(200, [1]), _stop.Token);
            }

            await closed;
            await ReleaseBody.Task.WaitAsync(_stop.Token);
            if (ClosedUnread == 0)
            {
                Interlocked.Increment(ref _writes);
                await stream.WriteAsync(new byte[64], _stop.Token);
            }

            DelayedBodyFinished.TrySetResult();
        }

        private async Task MonitorClosedAsync(NetworkStream stream)
        {
            byte[] one = new byte[1];
            try
            {
                int read = await stream.ReadAsync(one, _stop.Token);
                if (read != 0)
                {
                    throw new InvalidOperationException("Unexpected request bytes on withheld response connection.");
                }
            }
            catch (IOException)
            {
                // A reset also proves the handler cannot retain a draining connection.
            }

            Interlocked.Increment(ref _closed);
            FirstClosed.TrySetResult();
        }
    }

    private sealed class OffsetClock : TimeProvider
    {
        internal TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
    }

    private sealed class Loopback : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _run;
        private int _count;

        internal Loopback(Func<int, string, Task<byte[]>> respond, bool holdOpen = false, Func<TcpListener, CancellationToken, ValueTask<TcpClient>>? accept = null)
        {
            _listener.Start();
            Scope = new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/tiles/");
            _run = RunAsync(respond, holdOpen, accept ?? ((listener, token) => listener.AcceptTcpClientAsync(token)));
        }

        internal Uri Scope { get; }

        internal int Count => Volatile.Read(ref _count);

        internal TaskCompletionSource RequestArrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            try
            {
                await _run;
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
            }
            finally
            {
                _stop.Dispose();
            }
        }

        private async Task RunAsync(Func<int, string, Task<byte[]>> respond, bool holdOpen, Func<TcpListener, CancellationToken, ValueTask<TcpClient>> accept)
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient accepted;
                try
                {
                    accepted = await accept(_listener, _stop.Token);
                }
                catch (ObjectDisposedException) when (_stop.IsCancellationRequested)
                {
                    // Stop can dispose the listener socket before accept observes cancellation.
                    break;
                }
                catch (SocketException) when (_stop.IsCancellationRequested)
                {
                    // Some socket implementations report an aborted accept instead.
                    break;
                }

                using TcpClient client = accepted;
                await using NetworkStream stream = client.GetStream();
                var request = new StringBuilder();
                byte[] one = new byte[1];
                while (request.Length < 16384 && await stream.ReadAsync(one, _stop.Token) != 0)
                {
                    request.Append((char)one[0]);
                    if (request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                    {
                        break;
                    }
                }

                byte[] response = await respond(Interlocked.Increment(ref _count), request.ToString());
                await stream.WriteAsync(response, _stop.Token);
                RequestArrived.TrySetResult();
                if (holdOpen)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, _stop.Token);
                }
            }
        }
    }
}
