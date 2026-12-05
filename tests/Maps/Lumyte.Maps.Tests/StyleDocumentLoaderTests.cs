using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Counted style acquisition, scoped resource preparation and shared drained transport.</summary>
public sealed class StyleDocumentLoaderTests
{
    private const string EmptyStyle = "{\"version\":8,\"sources\":{},\"layers\":[]}";
    private const string FullStyle = "{\"version\":8,\"sources\":{\"inline\":{\"type\":\"vector\",\"tiles\":[\"tiles/{z}/{x}/{y}.pbf\"]},\"remote\":{\"type\":\"vector\",\"url\":\"source.json\"}},\"sprite\":\"sprites\",\"layers\":[]}";
    private static readonly Uri _scope = new("https://example.test/maps/");

    /// <summary>Stop retains admission until an uncooperative body releases its stream.</summary>
    /// <returns>Drain completion only after owned response/body cleanup.</returns>
    [Fact]
    public async Task StopWaitsForBodyAsync()
    {
        using var body = new GatedBody();
        using var handler = new Script((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) }));
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreStyleLoader.BorrowTrustedClient(new(_scope, "public", maxInFlight: 1), client, true, 128);
        Task<MapLibreStyleDocument> pending = loader.LoadAsync(new(_scope, "style.json"));
        await body.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task stop = loader.DisposeAsync().AsTask();
        try
        {
            Assert.False(stop.IsCompleted);
        }
        finally
        {
            body.Release.TrySetResult();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await stop.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(body.Disposed);
    }

    /// <summary>Copied document metadata remains usable after loader shutdown; resource selection performs no requests.</summary>
    /// <param name="bom">Whether the wire style includes a UTF8 byte-order marker.</param>
    /// <returns>Style-to-TileJSON bridge and independent client lifetime checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SnapshotResourceBridgeAsync(bool bom)
    {
        using var handler = new Script((request, _) =>
        {
            bool manifest = request.RequestUri!.AbsolutePath.EndsWith("source.json", StringComparison.Ordinal);
            byte[] bytes = Encoding.UTF8.GetBytes(manifest ? "{\"tilejson\":\"3.0.0\",\"tiles\":[\"remote/{z}/{x}/{y}.pbf\"]}" : FullStyle);
            return Task.FromResult(Ok(bom && !manifest ? [239, 187, 191, .. bytes] : bytes));
        });
        using var client = new HttpClient(handler);
        var policy = new HttpMvtPolicy(_scope, "public");
        await using var loader = HttpMapLibreStyleLoader.BorrowTrustedClient(policy, client, true, 4096);
        MapLibreStyleDocument document = await loader.LoadAsync(new(_scope, "style.json"));
        await loader.DisposeAsync();
        Assert.Equal(FullStyle, document.Json);
        Assert.Equal(new Uri(_scope, "style.json"), document.Uri);
        Assert.Equal(new[] { "inline", "remote" }, document.VectorSourceIds);
        Assert.Equal(new Uri(_scope, "tiles/0/0/0.pbf"), document.SelectVectorSource("inline").InlineManifest!.GetTileUri(new(0, 0, 0)));
        MapLibreVectorSource remote = document.SelectVectorSource("remote");
        Assert.Equal(new Uri(_scope, "source.json"), remote.ManifestUri);
        MapLibreSpriteSource sprite = Assert.Single(document.SelectSprites(2));
        Assert.Equal(new Uri(_scope, "sprites@2x.png"), sprite.PngUri);
        Assert.Equal(1, handler.Count);
        var composition = new MapLibreSourceComposition(document.VectorSourceIds);
        Assert.Empty(composition.ParseStyle(document.Json, "copied-style", "v1").Layers);
        await using var tileLoader = HttpTileJsonLoader.BorrowTrustedClient(policy, client, true, 256);
        MapLibreTileJson manifest = await remote.ResolveAsync(tileLoader);
        Assert.Equal(new Uri(_scope, "remote/0/0/0.pbf"), manifest.GetTileUri(new(0, 0, 0)));
        Assert.Equal(2, handler.Count);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => loader.LoadAsync(new(_scope, "style.json")));
    }

    /// <summary>Invalid transport never returns a style and releases admission for the next operation.</summary>
    /// <param name="mode">Invalid representation.</param>
    /// <returns>Counted/declared size, encoding, HTTP and JSON failure recovery.</returns>
    [Theory]
    [InlineData("counted")]
    [InlineData("declared")]
    [InlineData("compressed")]
    [InlineData("utf8")]
    [InlineData("redirect")]
    [InlineData("json")]
    public async Task InvalidTransportAsync(string mode)
    {
        int attempts = 0;
        using var handler = new Script((_, _) =>
        {
            if (++attempts > 1)
            {
                return Task.FromResult(Ok(Encoding.UTF8.GetBytes(EmptyStyle)));
            }

            HttpResponseMessage response = mode == "redirect" ? new(HttpStatusCode.Found) : Ok(mode == "utf8" ? [255] : mode == "json" ? Encoding.UTF8.GetBytes("not json") : Encoding.UTF8.GetBytes(EmptyStyle));
            if (mode == "counted")
            {
                response.Content = new StreamContent(new UnknownLength(new byte[129]));
                Assert.Null(response.Content.Headers.ContentLength);
            }

            if (mode == "declared")
            {
                response.Content.Headers.ContentLength = 129;
            }

            if (mode == "compressed")
            {
                response.Content.Headers.ContentEncoding.Add("gzip");
            }

            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreStyleLoader.BorrowTrustedClient(new(_scope, "public", maxInFlight: 1), client, true, 128);
        Exception? error = await Record.ExceptionAsync(() => loader.LoadAsync(new(_scope, "style.json")));
        Assert.True(error is InvalidDataException or DecoderFallbackException or HttpRequestException or JsonException);
        Assert.Empty((await loader.LoadAsync(new(_scope, "style.json"))).VectorSourceIds);
        Assert.Equal(2, handler.Count);
    }

    /// <summary>Admission is nonqueuing, disposal drains cancelled work and borrowed clients survive.</summary>
    /// <returns>Shared idempotent shutdown completion.</returns>
    [Fact]
    public async Task AdmissionAndDrainAsync()
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        using var handler = new Script(async (_, token) =>
        {
            if (++attempts == 1)
            {
                arrived.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return Ok(Encoding.UTF8.GetBytes(EmptyStyle));
        });
        using var client = new HttpClient(handler);
        await using var loader = HttpMapLibreStyleLoader.BorrowTrustedClient(new(_scope, "public", maxInFlight: 1), client, true, 128);
        Task<MapLibreStyleDocument> pending = loader.LoadAsync(new(_scope, "style.json"));
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(new(_scope, "style.json")));
        Task stop = loader.DisposeAsync().AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await stop.WaitAsync(TimeSpan.FromSeconds(5));
        await loader.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => loader.LoadAsync(new(_scope, "style.json")));
        using HttpResponseMessage response = await client.GetAsync(new Uri(_scope, "borrowed"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Total deadline and explicit caller stop release finite admission.</summary>
    /// <param name="caller">Use caller cancellation instead of total deadline.</param>
    /// <returns>Successful retry as a separate explicit operation, not an automatic retry.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeadlineAndCallerAsync(bool caller)
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        using var handler = new Script(async (_, token) =>
        {
            if (++attempts == 1)
            {
                arrived.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return Ok(Encoding.UTF8.GetBytes(EmptyStyle));
        });
        using var client = new HttpClient(handler);
        var policy = new HttpMvtPolicy(_scope, "public", maxInFlight: 1, deadline: TimeSpan.FromMilliseconds(100), maxRetryAfter: TimeSpan.Zero);
        await using var loader = HttpMapLibreStyleLoader.BorrowTrustedClient(policy, client, true, 128);
        using var stop = new CancellationTokenSource();
        Task<MapLibreStyleDocument> pending = loader.LoadAsync(new(_scope, "style.json"), stop.Token);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (caller)
        {
            stop.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(EmptyStyle, (await loader.LoadAsync(new(_scope, "style.json"))).Json);
        Assert.Equal(2, handler.Count);
    }

    /// <summary>Scope, constructor budgets, client trust and default headers remain explicit.</summary>
    /// <returns>No request on an invalid source URI.</returns>
    [Fact]
    public async Task ScopeAndBudgetAsync()
    {
        using var handler = new Script((_, _) => Task.FromResult(Ok(Encoding.UTF8.GetBytes(EmptyStyle))));
        using var client = new HttpClient(handler);
        var policy = new HttpMvtPolicy(_scope, "public");
        await using var defaults = new HttpMapLibreStyleLoader(policy);
        await using var loader = HttpMapLibreStyleLoader.BorrowTrustedClient(policy, client, true, 128);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(new("https://outside.test/style.json")));
        Assert.Equal(0, handler.Count);
        Assert.Throws<ArgumentException>(() => HttpMapLibreStyleLoader.BorrowTrustedClient(policy, client, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HttpMapLibreStyleLoader(policy, (4 * 1024 * 1024) + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HttpMapLibreStyleLoader(policy, 4 * 1024 * 1024));
        client.DefaultRequestHeaders.Add("X-Example", "untrusted");
        Assert.Throws<ArgumentException>(() => HttpMapLibreStyleLoader.BorrowTrustedClient(policy, client, true));
    }

    /// <summary>Strict native handler reads a real scoped loopback style with no hidden resource requests.</summary>
    /// <returns>Real HTTP response and independent resource metadata.</returns>
    [Fact]
    public async Task NativeStyleLoopbackAsync()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var scope = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/maps/");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        async Task ServeAsync()
        {
            using TcpClient peer = await listener.AcceptTcpClientAsync(deadline.Token);
            using NetworkStream stream = peer.GetStream();
            using var reader = new StreamReader(stream, leaveOpen: true);
            Assert.StartsWith("GET /maps/style.json ", await reader.ReadLineAsync(deadline.Token));
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(deadline.Token)))
            {
            }

            byte[] body = Encoding.UTF8.GetBytes(FullStyle);
            byte[] header = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(header, deadline.Token);
            await stream.WriteAsync(body, deadline.Token);
        }

        var server = Task.Run(ServeAsync, deadline.Token);
        await using var loader = new HttpMapLibreStyleLoader(new(scope, "public"), 4096);
        MapLibreStyleDocument document = await loader.LoadAsync(new(scope, "style.json"), deadline.Token);
        Assert.Equal(new Uri(scope, "source.json"), document.SelectVectorSource("remote").ManifestUri);
        Assert.Single(document.SelectSprites());
        await server;
    }

    private static HttpResponseMessage Ok(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private sealed class GatedBody : Stream
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Disposed { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult();
            await Release.Task;
            return 0;
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class UnknownLength(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class Script(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            return send(request, cancellationToken);
        }
    }
}
