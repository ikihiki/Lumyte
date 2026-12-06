using System.Net;
using System.Net.Sockets;
using System.Text;
using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Counted manifest transport, trusted-client boundaries and drained loader shutdown.</summary>
public sealed class TileJsonLoaderTests
{
    private const string Json = """{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}.pbf"]}""";
    private static readonly Uri _scope = new("https://example.test/maps/");

    /// <summary>Borrowed transport returns copied manifest metadata and remains usable after loader shutdown.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task LoadAndBorrowedLifetimeAsync()
    {
        using var handler = new Script((_, _) => Task.FromResult(Ok(Encoding.UTF8.GetBytes(Json))));
        using var client = new HttpClient(handler);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(new(_scope, "public"), client, true, 256);
        var source = MapLibreVectorSource.Parse("""{"version":8,"sources":{"base":{"type":"vector","url":"source.json"}}}""", new(_scope, "style.json"), "base", new(_scope, "public"));
        MapLibreTileJson manifest = await source.ResolveAsync(loader);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(new Uri("https://outside.test/source.json")));
        Assert.Equal(1, handler.Count);
        await loader.DisposeAsync();
        Assert.Equal(new Uri(_scope, "0/0/0.pbf"), manifest.GetTileUri(new(0, 0, 0)));
        using HttpResponseMessage response = await client.GetAsync(new Uri(_scope, "still-owned"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => loader.LoadAsync(new(_scope, "source.json")));
        Assert.Throws<ArgumentException>(() => HttpTileJsonLoader.BorrowTrustedClient(new(_scope, "public"), client, false));
    }

    /// <summary>Declared/counted/compressed/invalid-UTF8 bodies reject without publishing metadata.</summary>
    /// <param name="mode">Invalid representation.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData("counted")]
    [InlineData("declared")]
    [InlineData("compressed")]
    [InlineData("utf8")]
    [InlineData("redirect")]
    public async Task InvalidTransportAsync(string mode)
    {
        using var handler = new Script((_, _) =>
        {
            HttpResponseMessage response = mode == "redirect" ? new(HttpStatusCode.Found) : Ok(mode == "utf8" ? [255] : mode == "counted" ? new byte[257] : Encoding.UTF8.GetBytes(Json));
            if (mode == "counted")
            {
                response.Content = new StreamContent(new UnknownLength(new byte[257]));
                Assert.Null(response.Content.Headers.ContentLength);
            }

            if (mode == "declared")
            {
                response.Content.Headers.ContentLength = 257;
            }

            if (mode == "compressed")
            {
                response.Content.Headers.ContentEncoding.Add("gzip");
            }

            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(new(_scope, "public"), client, true, 256);
        Exception? error = await Record.ExceptionAsync(() => loader.LoadAsync(new(_scope, "source.json")));
        Assert.True(error is InvalidDataException or DecoderFallbackException or HttpRequestException);
        Assert.Equal(1, handler.Count);
    }

    /// <summary>Admission is nonqueuing and shutdown cancels/drains the admitted request.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task AdmissionAndStopAsync()
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new Script(async (_, token) =>
        {
            arrived.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Ok([]);
        });
        using var client = new HttpClient(handler);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(new(_scope, "public", maxInFlight: 1), client, true, 256);
        Task<MapLibreTileJson> pending = loader.LoadAsync(new(_scope, "source.json"));
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(new(_scope, "source.json")));
        Task stop = loader.DisposeAsync().AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await stop.WaitAsync(TimeSpan.FromSeconds(5));
        await loader.DisposeAsync();
        Assert.Equal(1, handler.Count);
    }

    /// <summary>Caller cancellation and total deadlines release admission for a subsequent manifest.</summary>
    /// <param name="callerStops">Cancel explicitly instead of reaching the deadline.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeadlineAndCallerStopAsync(bool callerStops)
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        using var handler = new Script(async (_, token) =>
        {
            if (++calls == 1)
            {
                arrived.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return Ok(Encoding.UTF8.GetBytes(Json));
        });
        using var client = new HttpClient(handler);
        var policy = new HttpMvtPolicy(_scope, "public", maxInFlight: 1, deadline: TimeSpan.FromMilliseconds(100), maxRetryAfter: TimeSpan.Zero);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(policy, client, true, 256);
        using var stop = new CancellationTokenSource();
        Task<MapLibreTileJson> pending = loader.LoadAsync(new(_scope, "source.json"), stop.Token);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (callerStops)
        {
            stop.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        MapLibreTileJson manifest = await loader.LoadAsync(new(_scope, "source.json"));
        Assert.Single(manifest.Templates);
        Assert.Equal(2, calls);
    }

    /// <summary>The strict native handler acquires a real loopback response without a borrowed-client contract.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task NativeLoopbackAsync()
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
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(deadline.Token)))
            {
            }

            byte[] body = Encoding.UTF8.GetBytes(Json);
            byte[] header = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(header, deadline.Token);
            await stream.WriteAsync(body, deadline.Token);
        }

        var server = Task.Run(ServeAsync, deadline.Token);
        await using var loader = new HttpTileJsonLoader(new(scope, "public"), 256);
        MapLibreTileJson manifest = await loader.LoadAsync(new(scope, "source.json"), deadline.Token);
        Assert.Single(manifest.Templates);
        await server;
    }

    private static HttpResponseMessage Ok(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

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
