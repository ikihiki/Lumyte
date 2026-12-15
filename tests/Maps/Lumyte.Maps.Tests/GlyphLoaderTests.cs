using System.Net;
using System.Net.Sockets;
using System.Text;
using Lumyte.Maps.Http;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Counted native glyph acquisition, scoped font segments and drained transport/decode ownership.</summary>
public sealed class GlyphLoaderTests
{
    /// <summary>Actual native HTTP sends only the selected encoded font segment and decodes independent CPU data.</summary>
    /// <returns>Loopback request, bitmap and owner cleanup assertions.</returns>
    [Fact]
    public async Task NativeGlyphAcquisitionAsync()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var policy = new HttpMvtPolicy(new Uri("http://127.0.0.1:" + port + "/maps/"), "public", maxInFlight: 1);
        MapLibreGlyphRequest request = Request(policy, "Noto Sans");
        byte[] payload = Payload(request);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task<string?> server = Task.Run(async () =>
        {
            using TcpClient peer = await listener.AcceptTcpClientAsync(deadline.Token);
            using NetworkStream stream = peer.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
            string? first = await reader.ReadLineAsync(deadline.Token);
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(deadline.Token)))
            {
            }

            byte[] headers = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(headers, deadline.Token);
            await stream.WriteAsync(payload, deadline.Token);
            return first;
        });
        MapLibreGlyphRange result;
        await using (var loader = new HttpMapLibreGlyphLoader(policy, Profile(), 4096))
        {
            result = await loader.LoadAsync(request, deadline.Token);
        }

        Assert.Equal("GET /maps/fonts/Noto%20Sans/0-255.pbf HTTP/1.1", await server);
        Array.Fill(payload, (byte)0);
        Assert.Equal("Noto Sans", result.FontStack);
        Assert.Equal(56, Assert.Single(result.Glyphs).Bitmap.Length);
        Assert.All(result.Glyphs[0].Bitmap, value => Assert.Equal((byte)123, value));
    }

    /// <summary>Compression, counted/declared size, redirect and wrong PBF identities reject then release admission.</summary>
    /// <param name="failure">Failure response profile.</param>
    /// <returns>Failure and subsequent same-loader success.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task ResponseLimitsAndRecoveryAsync(int failure)
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphRequest request = Request(policy);
        var handler = new Handler(index =>
        {
            byte[] bytes = Payload(request, failure == 3 && index == 1 ? "Wrong" : null, failure == 5 && index == 1 ? "256-511" : null);
            var response = new HttpResponseMessage(index == 1 && failure == 4 ? HttpStatusCode.Redirect : HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            if (index == 1 && failure == 0)
            {
                response.Content.Headers.ContentEncoding.Add("gzip");
            }

            if (index == 1 && failure == 1)
            {
                response.Content.Headers.ContentLength = 4097;
            }

            if (index == 1 && failure == 2)
            {
                response.Content = new StreamContent(new NoLengthBody(new byte[4097]));
            }

            return response;
        });
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        if (failure == 4)
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => loader.LoadAsync(request));
        }
        else
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => loader.LoadAsync(request));
        }

        Assert.Single((await loader.LoadAsync(request)).Glyphs);
        Assert.Equal(2, handler.Count);
    }

    /// <summary>Original template proof cannot widen a loader's narrower scope or alter generic encoded-URI rules.</summary>
    /// <returns>No-request scope/ownership/aggregate-residency assertions.</returns>
    [Fact]
    public async Task PolicyAndReservationGuardsAsync()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphRequest request = Request(policy);
        var handler = new Handler(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Payload(request)) });
        using var client = new HttpClient(handler);
        Assert.Throws<ArgumentException>(() => HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, false, 4096));
        client.DefaultRequestHeaders.Add("X-Test", "unexpected");
        Assert.Throws<ArgumentException>(() => HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096));
        client.DefaultRequestHeaders.Clear();
        var narrow = new HttpMvtPolicy(new Uri("https://example.test/maps/other/"), "public", maxInFlight: 1);
        await using (var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(narrow, Profile(), client, true, 4096))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(request));
        }

        Assert.Equal(0, handler.Count);
        Assert.False(handler.Disposed);
        Assert.Throws<ArgumentOutOfRangeException>(() => new HttpMapLibreGlyphLoader(policy, new("too-large", maxReservationBytesPerTile: policy.MaxResidentBytes), 4096));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HttpMapLibreGlyphLoader(policy, new("small-input", maxInputBytes: 1), 4096));
    }

    /// <summary>Owner stop does not abandon an uncooperative admitted body or release its response early.</summary>
    /// <param name="pipeline">Single request, finite plan or combined atlas acquisition.</param>
    /// <returns>Nonqueued admission, pending drain, late cleanup and borrowed ownership checks.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task StopDrainsUncooperativeBodyAsync(int pipeline)
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphRequest request = Request(policy);
        var body = new SlowBody(Payload(request));
        var handler = new Handler(_ => new(HttpStatusCode.OK) { Content = new StreamContent(body) });
        using var client = new HttpClient(handler);
        var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        MapLibreGlyphSource source = MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!;
        MapLibreGlyphPlan plan = source.Plan(["Font"], ["A"]);
        Task active = pipeline switch
        {
            0 => loader.LoadAsync(request),
            1 => loader.LoadPlanAsync(plan, 1048576),
            _ => loader.LoadAtlasAsync(plan, 32, 32, new MapSpriteSdfEncoding(8, 0.75f, 2), 1048576, 65536),
        };
        await body.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(request));
        ValueTask stopped = loader.DisposeAsync();
        Assert.False(stopped.IsCompleted);
        Assert.False(body.Disposed);
        body.Release.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => active);
        await stopped;
        await loader.DisposeAsync();
        Assert.True(body.Disposed);
        Assert.False(handler.Disposed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => loader.LoadAsync(request));
    }

    /// <summary>Caller cancellation and the total loader deadline release admission without retrying or caching.</summary>
    /// <param name="deadline">Use the owner deadline instead of explicit caller cancellation.</param>
    /// <returns>Cancellation followed by successful new acquisition.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationAndDeadlineAsync(bool deadline)
    {
        var policy = new HttpMvtPolicy(new Uri("https://example.test/maps/"), "public", maxInFlight: 1, deadline: TimeSpan.FromMilliseconds(300), maxRetryAfter: TimeSpan.Zero);
        MapLibreGlyphRequest request = Request(policy);
        var handler = new CancellableHandler(Payload(request));
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        using var caller = new CancellationTokenSource();
        Task<MapLibreGlyphRange> active = loader.LoadAsync(request, caller.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if (!deadline)
        {
            caller.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => active);
        Assert.Single((await loader.LoadAsync(request)).Glyphs);
        Assert.Equal(2, handler.Count);
    }

    /// <summary>Finite plan acquisition preserves order, deduplicates demand and returns independent immutable results.</summary>
    /// <returns>Aggregate budget, cancellation, recovery and empty/stopped plan assertions.</returns>
    [Fact]
    public async Task PlanPreparationAsync()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphSource source = MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!;
        const string Layer = """{"type":"symbol","source":"tiles","source-layer":"labels","filter":["==",["get","kind"],"road"],"layout":{"text-field":"{name}"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("kind", "road"), new("name", "AĀ")]);
        var excluded = new MapTileFeature(2, MapGeometryType.Point, [], [new("kind", "water"), new("name", "日本語😀")]);
        MapTileLayer[] layers = [new("Labels", 4096, default), new("labels", 4096, [feature, excluded]), new("labels", 4096, [feature])];
        MapLibreGlyphPlan plan = source.PlanSourceLayer(Layer, "tiles", layers, [0, 1], ["Font"]);
        Assert.Equal(new[] { 0, 256 }, plan.Requests.Select(request => request.Start));
        Assert.True(plan.RetainedMetadataBytes > source.Plan(["Font"], ["AĀ"]).RetainedMetadataBytes);
        var handler = new Handler(index =>
        {
            MapLibreGlyphRequest request = plan.Requests[(index - 1) % 2];
            byte[] glyph = Join(Field(1, (uint)(request.Start + 65)), Field(2, Enumerable.Repeat((byte)123, 56).ToArray()), Field(3, 1), Field(4, 2), Field(5, 0), Field(6, 0), Field(7, 9));
            byte[] bytes = Field(1, Join(Field(1, Encoding.UTF8.GetBytes(request.FontStack)), Field(2, Encoding.UTF8.GetBytes(request.Start + "-" + request.End)), Field(3, glyph)));
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        });
        using var client = new HttpClient(handler);
        var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadPlanAsync(plan, 1));
        Assert.Equal(0, handler.Count);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadPlanAsync(plan, 1048576, cancelled.Token));
        Assert.Equal(0, handler.Count);
        MapLibreGlyphBatch batch = await loader.LoadPlanAsync(plan, 1048576);
        Assert.Equal(2, handler.Count);
        using var cache = new MapLibreGlyphCache(4, 1048576, TimeSpan.FromMinutes(1));
        for (int index = 0; index < plan.Requests.Count; index++)
        {
            Assert.True(cache.Store(plan.Requests[index], batch.Ranges[index]));
        }

        MapLibreGlyphBatch reused = await loader.LoadPlanAsync(plan, batch.RetainedBytes, cache);
        Assert.Equal(2, handler.Count);
        Assert.Equal(batch.RetainedBytes, reused.RetainedBytes);
        Assert.Same(batch.Ranges[0], reused.Ranges[0]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadPlanAsync(plan, batch.RetainedBytes - 1, cache));
        Assert.Equal(2, handler.Count);
        var encoding = new MapSpriteSdfEncoding(8, 0.75f, 2);
        MapLibreGlyphAtlas atlas = reused.PrepareAtlas(32, 32, encoding, 1048576);
        Assert.Equal(2, atlas.Glyphs.Count);
        Assert.Equal(atlas.Pixels.ToArray(), reused.PrepareAtlas(32, 32, encoding, reused.RetainedBytes + atlas.PreparationBytes).Pixels.ToArray());
        Assert.Throws<InvalidOperationException>(() => reused.PrepareAtlas(32, 32, encoding, reused.RetainedBytes + atlas.PreparationBytes - 1));
        Assert.Throws<OperationCanceledException>(() => reused.PrepareAtlas(32, 32, encoding, 1048576, cancellationToken: cancelled.Token));
        MapLibreGlyphAtlas combined = await loader.LoadAtlasAsync(plan, 32, 32, encoding, reused.RetainedBytes + atlas.PreparationBytes, atlas.PreparationBytes, cache);
        Assert.Equal(atlas.Pixels.ToArray(), combined.Pixels.ToArray());
        Assert.Equal(atlas.RetainedBytes, combined.RetainedBytes);
        long cacheBytes = cache.RetainedBytes;
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, reused.RetainedBytes + atlas.PreparationBytes - 1, atlas.PreparationBytes, cache));
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, atlas.PreparationBytes - 1, cache));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, atlas.PreparationBytes, cache, cancellationToken: cancelled.Token));
        Assert.Equal(cacheBytes, cache.RetainedBytes);
        Assert.Equal(2, handler.Count);
        MapLibreGlyphAtlas retry = await loader.LoadAtlasAsync(plan, 32, 32, encoding, reused.RetainedBytes + atlas.PreparationBytes, atlas.PreparationBytes, cache);
        Assert.Equal(atlas.Pixels.ToArray(), retry.Pixels.ToArray());
        var narrowPolicy = new HttpMvtPolicy(new Uri(policy.Scope, "restricted/"), "public", maxInFlight: 1);
        await using (var narrow = HttpMapLibreGlyphLoader.BorrowTrustedClient(narrowPolicy, Profile(), client, true, 4096))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => narrow.LoadPlanAsync(plan, 1048576, cache));
            await Assert.ThrowsAsync<InvalidOperationException>(() => narrow.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, atlas.PreparationBytes, cache));
        }

        Assert.Equal(2, handler.Count);
        Assert.Equal(new[] { 0, 256 }, batch.Ranges.Select(range => range.Start));
        Assert.True(batch.RetainedBytes >= batch.Ranges.Sum(range => range.RetainedBytes) + plan.RetainedMetadataBytes);
        Assert.Throws<NotSupportedException>(() => ((IList<MapLibreGlyphRange>)batch.Ranges).Clear());
        await loader.DisposeAsync();
        Assert.Equal(123, batch.Ranges[1].Glyphs[0].Bitmap[0]);
        Assert.Equal(atlas.Pixels.ToArray(), combined.Pixels.ToArray());
        MapLibreGlyphPlan empty = source.Plan(["Font"], []);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => loader.LoadPlanAsync(empty, 1048576));
        Assert.False(handler.Disposed);
    }

    /// <summary>One full next-range reservation must fit beside retained prior results; no partial batch is returned.</summary>
    /// <returns>Second acquisition never begins when aggregate scratch cannot fit.</returns>
    [Fact]
    public async Task PlanAggregateReservationAsync()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphSource source = MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!;
        MapLibreGlyphPlan plan = source.Plan(["Font"], ["A", "Ā"]);
        var handler = new Handler(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Payload(plan.Requests[0])) });
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        long budget = plan.RetainedMetadataBytes + 256 + (plan.Requests.Count * 8L) + Profile().MaxReservationBytesPerTile;
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadPlanAsync(plan, budget));
        Assert.Equal(1, handler.Count);
        Assert.Single((await loader.LoadAsync(plan.Requests[0])).Glyphs);
        Assert.Equal(2, handler.Count);
    }

    /// <summary>Explicit CPU caching preserves URL identity, LRU order, immutable borrowing and fixed expiration.</summary>
    [Fact]
    public void SnapshotCacheLifetimeAndEviction()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphRequest first = Request(policy);
        MapLibreGlyphRequest second = MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"other/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!.CreateRequest(["Font"], 0);
        MapLibreGlyphRequest third = MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"third/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!.CreateRequest(["Font"], 0);
        MapLibreGlyphRange range = MapLibreGlyphDecoder.Decode(Payload(first), first.FontStack, first.Start, Profile());
        var clock = new CacheClock();
        using var cache = new MapLibreGlyphCache(2, 1048576, TimeSpan.FromSeconds(10), clock);
        Assert.True(cache.Store(first, range));
        long one = cache.RetainedBytes;
        Assert.True(cache.Store(second, range));
        Assert.True(cache.TryGet(first, out MapLibreGlyphRange? borrowed));
        Assert.Same(range, borrowed);
        Assert.True(cache.Store(third, range));
        Assert.False(cache.TryGet(second, out _));
        Assert.True(cache.TryGet(first, out _));
        Assert.True(cache.RetainedBytes > one);
        clock.Timestamp = 9000;
        Assert.True(cache.TryGet(first, out _));
        clock.Timestamp = 10000;
        Assert.False(cache.TryGet(first, out _));
        Assert.Equal(0, cache.RetainedBytes);
        cache.Dispose();
        cache.Dispose();
        Assert.Equal(123, borrowed!.Glyphs[0].Bitmap[0]);
        Assert.Throws<ObjectDisposedException>(() => cache.TryGet(first, out _));
        Assert.Throws<ObjectDisposedException>(() => cache.Store(first, range));
    }

    /// <summary>Oversized entries do not evict prior snapshots; replacement charges and identity checks are exact.</summary>
    [Fact]
    public void SnapshotCacheCapacityAndIdentity()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphRequest request = Request(policy);
        MapLibreGlyphRequest wrong = Request(policy, "Other");
        MapLibreGlyphRange range = MapLibreGlyphDecoder.Decode(Payload(request), request.FontStack, request.Start, Profile());
        using var tiny = new MapLibreGlyphCache(1, 1, TimeSpan.FromMinutes(1));
        Assert.False(tiny.Store(request, range));
        Assert.Equal(0, tiny.RetainedBytes);
        using var cache = new MapLibreGlyphCache(1, 1048576, TimeSpan.FromMinutes(1));
        Assert.True(cache.Store(request, range));
        long charge = cache.RetainedBytes;
        Assert.True(cache.Store(request, range));
        Assert.Equal(charge, cache.RetainedBytes);
        using var exact = new MapLibreGlyphCache(1, charge, TimeSpan.FromMinutes(1));
        Assert.True(exact.Store(request, range));
        MapLibreGlyphRequest longer = MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"longer-path-for-capacity/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!.CreateRequest(["Font"], 0);
        Assert.False(exact.Store(longer, range));
        Assert.True(exact.TryGet(request, out _));
        Assert.Equal(charge, exact.RetainedBytes);
        Assert.Throws<ArgumentException>(() => cache.Store(wrong, range));
        Assert.True(cache.TryGet(request, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLibreGlyphCache(0, 1, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLibreGlyphCache(1, 0, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLibreGlyphCache(1, 1, TimeSpan.Zero));
    }

    /// <summary>Evaluated layer demand reaches the scoped loader with retained text charges included in every admission.</summary>
    /// <returns>Demand, plan, loader and independent CPU bitmap assertions.</returns>
    [Fact]
    public async Task EvaluatedLayerDemandAcquiresGlyphsAsync()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphSource source = MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!;
        var feature = new MapTileFeature(null, MapGeometryType.Point, [], []);
        var demand = MapLibreTextDemand.CollectLayer("""{"type":"symbol","layout":{"text-field":"a","text-transform":"uppercase"}}""", [feature, feature], [0, 1]);
        Assert.Equal("A", Assert.Single(demand.Texts));
        MapLibreGlyphPlan plan = source.PlanDemand(["Font"], demand);
        Assert.Equal(source.Plan(["Font"], ["A"]).RetainedMetadataBytes + demand.RetainedBytes, plan.RetainedMetadataBytes);
        Assert.Equal(plan.RetainedMetadataBytes, source.PlanDemand(["Font"], demand, maxCombinedMetadataBytes: plan.RetainedMetadataBytes).RetainedMetadataBytes);
        Assert.Throws<InvalidOperationException>(() => source.PlanDemand(["Font"], demand, maxCombinedMetadataBytes: plan.RetainedMetadataBytes - 1));
        var handler = new Handler(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Payload(Assert.Single(plan.Requests))) });
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadPlanAsync(plan, plan.RetainedMetadataBytes));
        Assert.Equal(0, handler.Count);
        MapLibreGlyphBatch batch = await loader.LoadPlanAsync(plan, 1048576);
        Assert.Equal(1, handler.Count);
        Assert.Single(Assert.Single(batch.Ranges).Glyphs);
        Assert.True(batch.RetainedBytes >= plan.RetainedMetadataBytes + batch.Ranges[0].RetainedBytes);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => source.PlanDemand(["Font"], demand, cancellationToken: stop.Token));
        Assert.Equal(1, handler.Count);
    }

    /// <summary>Source-bound acquisition failure publishes no batch or implicit cache entries and permits complete retry.</summary>
    /// <returns>Second-range failure, cache isolation, retry and atlas independence assertions.</returns>
    [Fact]
    public async Task SourceBoundAcquisitionRetryAsync()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphSource source = MapLibreGlyphSource.Parse("""{"version":8,"glyphs":"fonts/{fontstack}/{range}.pbf"}""", new Uri(policy.Scope, "style.json"), policy)!;
        const string Layer = """{"type":"symbol","source":"tiles","source-layer":"labels","layout":{"text-field":"AĀ"}}""";
        MapTileLayer[] layers = [new("labels", 4096, [new MapTileFeature(1, MapGeometryType.Point, [], [])])];
        MapLibreGlyphPlan plan = source.PlanSourceLayer(Layer, "tiles", layers, [0], ["Font"]);
        var handler = new Handler(index =>
        {
            if (index == 2)
            {
                return new(HttpStatusCode.ServiceUnavailable);
            }

            MapLibreGlyphRequest request = plan.Requests[(index - 1) % 2];
            byte[] glyph = Join(Field(1, (uint)(request.Start + 65)), Field(2, Enumerable.Repeat((byte)123, 56).ToArray()), Field(3, 1), Field(4, 2), Field(5, 0), Field(6, 0), Field(7, 9));
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Field(1, Join(Field(1, Encoding.UTF8.GetBytes(request.FontStack)), Field(2, Encoding.UTF8.GetBytes(request.Start + "-" + request.End)), Field(3, glyph)))) };
        });
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        using var cache = new MapLibreGlyphCache(4, 1048576, TimeSpan.FromMinutes(1));
        await Assert.ThrowsAnyAsync<Exception>(() => loader.LoadAtlasAsync(plan, 32, 32, new MapSpriteSdfEncoding(8, 0.75f, 2), 1048576, 65536, cache));
        Assert.Equal(2, handler.Count);
        Assert.Equal(0, cache.RetainedBytes);
        Assert.All(plan.Requests, request => Assert.False(cache.TryGet(request, out _)));
        MapLibreGlyphBatch batch = await loader.LoadPlanAsync(plan, 1048576, cache);
        Assert.Equal(4, handler.Count);
        Assert.Equal(0, cache.RetainedBytes);
        Assert.Equal(new[] { 0, 256 }, batch.Ranges.Select(range => range.Start));
        var encoding = new MapSpriteSdfEncoding(8, 0.75f, 2);
        MapLibreGlyphAtlas expected = batch.PrepareAtlas(32, 32, encoding, 1048576);
        MapLibreGlyphAtlas atlas = await loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, 65536, cache);
        Assert.Equal(6, handler.Count);
        Assert.Equal(0, cache.RetainedBytes);
        Assert.Equal(expected.Pixels.ToArray(), atlas.Pixels.ToArray());
        Assert.Equal(2, atlas.Glyphs.Count);
        await loader.DisposeAsync();
        Assert.Equal(123, batch.Ranges[1].Glyphs[0].Bitmap[0]);
        Assert.Equal(2, atlas.Glyphs.Count);
        Assert.False(handler.Disposed);
    }

    /// <summary>Combined atlas admission rejects invalid requests before HTTP and preserves retry and lifetime.</summary>
    /// <returns>Reservation, validation, cancellation and independent atlas assertions.</returns>
    [Fact]
    public async Task CombinedAtlasAdmissionAsync()
    {
        HttpMvtPolicy policy = Policy();
        MapLibreGlyphSource source = MapLibreGlyphSource.Parse("""{"version":8,"glyphs":"fonts/{fontstack}/{range}.pbf"}""", new Uri(policy.Scope, "style.json"), policy)!;
        MapLibreGlyphPlan plan = source.Plan(["Font"], ["A"]);
        var handler = new Handler(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Payload(plan.Requests[0])) });
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreGlyphLoader.BorrowTrustedClient(policy, Profile(), client, true, 4096);
        var encoding = new MapSpriteSdfEncoding(8, 0.75f, 2);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => loader.LoadAtlasAsync(plan, 0, 32, encoding, 1048576, 65536));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, 65537, 65536));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, 65536, cancellationToken: stopped.Token));
        await Assert.ThrowsAsync<ArgumentException>(() => loader.LoadAtlasAsync(source.Plan(["Font"], []), 32, 32, encoding, 1048576, 65536));
        string manyRanges = string.Concat(Enumerable.Range(0, 17).Select(index => char.ConvertFromUtf32(index * 256)));
        MapLibreGlyphPlan oversized = source.Plan(["Font"], [manyRanges]);
        await Assert.ThrowsAsync<ArgumentException>(() => loader.LoadAtlasAsync(oversized, 32, 32, encoding, 1048576, 65536));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, 65536, pixelRatio: float.NaN));
        Assert.Equal(0, handler.Count);
        MapLibreGlyphAtlas atlas = await loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, 65536);
        Assert.Equal(1, handler.Count);
        Assert.Single(atlas.Glyphs);
        await loader.DisposeAsync();
        Assert.Equal(4096, atlas.Pixels.Length);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => loader.LoadAtlasAsync(plan, 32, 32, encoding, 1048576, 65536));
    }

    private static HttpMvtPolicy Policy() => new(new Uri("https://example.test/maps/"), "public", maxInFlight: 1);

    private static MapTileLoadProfile Profile() => new("glyphs", maxInputBytes: 4096, maxDecodedBytes: 65536, maxAttributeBytes: 4096, maxFeatures: 256, maxVertices: 65536, maxReservationBytesPerTile: 131072);

    private static MapLibreGlyphRequest Request(HttpMvtPolicy policy, string font = "Font")
        => MapLibreGlyphSource.Parse("{\"version\":8,\"glyphs\":\"fonts/{fontstack}/{range}.pbf\"}", new Uri(policy.Scope, "style.json"), policy)!.CreateRequest([font], 0);

    private static byte[] Payload(MapLibreGlyphRequest request, string? font = null, string? range = null)
    {
        byte[] glyph = Join(Field(1, 65), Field(2, Enumerable.Repeat((byte)123, 56).ToArray()), Field(3, 1), Field(4, 2), Field(5, 0), Field(6, 0), Field(7, 9));
        return Field(1, Join(Field(1, Encoding.UTF8.GetBytes(font ?? request.FontStack)), Field(2, Encoding.UTF8.GetBytes(range ?? "0-255")), Field(3, glyph)));
    }

    private static byte[] Field(int field, byte[] value) => Join(Varint((uint)((field << 3) | 2)), Varint((uint)value.Length), value);

    private static byte[] Field(int field, uint value) => Join(Varint((uint)(field << 3)), Varint(value));

    private static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] Varint(uint value)
    {
        var bytes = new List<byte>();
        do
        {
            byte current = (byte)(value & 127);
            value >>= 7;
            bytes.Add(value == 0 ? current : (byte)(current | 128));
        }
        while (value != 0);
        return bytes.ToArray();
    }

    private sealed class CacheClock : TimeProvider
    {
        public override long TimestampFrequency => 1000;

        internal long Timestamp { get; set; }

        public override long GetTimestamp() => Timestamp;
    }

    private sealed class Handler(Func<int, HttpResponseMessage> response) : HttpMessageHandler
    {
        internal int Count { get; private set; }

        internal bool Disposed { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(response(++Count));

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class CancellableHandler(byte[] bytes) : HttpMessageHandler
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal int Count { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (++Count == 1)
            {
                Started.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }
    }

    private sealed class NoLengthBody(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class SlowBody(byte[] bytes) : MemoryStream(bytes)
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool Disposed { get; private set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await Release.Task;
            return await base.ReadAsync(buffer, CancellationToken.None);
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
