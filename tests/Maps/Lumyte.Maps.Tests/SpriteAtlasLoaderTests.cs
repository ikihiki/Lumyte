using System.Net;
using System.Text;
using Lumyte.Maps.Http;
using Lumyte.Maps.Images.Stb;
using StbImageNext;
using StbImageNext.Encoders;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Combined atlas acquisition, capacity, scoped transport and drained owner lifecycle.</summary>
public sealed class SpriteAtlasLoaderTests
{
    private static readonly Uri _scope = new("https://example.test/maps/");
    private static readonly HttpMvtPolicy _policy = new(_scope, "public");

    /// <summary>Both resources decode into an independent owner; borrowed client and pixels survive loader shutdown.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task AcquireAndLifetimeAsync()
    {
        int requests = 0;
        byte[] rgba = [1, 2, 3, 128];
        byte[] png = PngEncoder.EncodeToByteArray(rgba, 1, 1, ColorComponents.RedGreenBlueAlpha);
        using var client = new HttpClient(new Script((request, _) =>
        {
            requests++;
            return Task.FromResult(Ok(request.RequestUri!.AbsolutePath.EndsWith(".json", StringComparison.Ordinal) ? Encoding.UTF8.GetBytes("""{"icon":{"x":0,"y":0,"width":1,"height":1}}""") : png));
        }));
        await using var loader = HttpSpriteAtlasLoader.BorrowTrustedClient(_policy, client, true, 256, 1024, 4);
        using MapLibreSpritePixels pixels = await loader.LoadAsync(new(_scope, "atlas.json"), new(_scope, "atlas.png"));
        Assert.Equal(2, requests);
        await loader.DisposeAsync();
        await loader.DisposeAsync();
        byte[] actual = new byte[4];
        pixels.CopySpriteTo("icon", actual);
        Assert.Equal(rgba, actual);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => loader.LoadAsync(new(_scope, "atlas.json"), new(_scope, "atlas.png")));
        using HttpResponseMessage response = await client.GetAsync(new Uri(_scope, "still-owned.json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Admission is nonqueued, and owner stop cancels/drains an active request before completion.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task AdmissionAndStopAsync()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = new HttpClient(new Script(async (_, stop) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, stop);
            return Ok([]);
        }));
        await using var loader = HttpSpriteAtlasLoader.BorrowTrustedClient(_policy, client, true, 256, 1024, 4);
        Task<MapLibreSpritePixels> pending = loader.LoadAsync(new(_scope, "atlas.json"), new(_scope, "atlas.png"));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(new(_scope, "atlas.json"), new(_scope, "atlas.png")));
        await loader.DisposeAsync();
        Assert.True(pending.IsCompleted);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    /// <summary>Unsafe scopes, unsupported representations and resource excess never publish an atlas.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task ScopeAndCapacityAsync()
    {
        using var client = new HttpClient(new Script((_, _) => Task.FromResult(Ok(new byte[257]))));
        await using var loader = HttpSpriteAtlasLoader.BorrowTrustedClient(_policy, client, true, 256, 1024, 4);
        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(new("https://evil.test/a.json"), new(_scope, "a.png")));
        await Assert.ThrowsAsync<InvalidDataException>(() => loader.LoadAsync(new(_scope, "a.json"), new(_scope, "a.png")));
        Assert.Throws<ArgumentException>(() => HttpSpriteAtlasLoader.BorrowTrustedClient(_policy, client, false));
        Assert.Throws<ArgumentException>(() => new HttpSpriteAtlasLoader(_policy, maxOperations: 2));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync(new(_scope, "a.json"), new(_scope, "a.png"), stop.Token));
    }

    /// <summary>Total deadline covers the PNG request and returns admission for a subsequent complete preparation.</summary>
    /// <returns>Completion.</returns>
    [Fact]
    public async Task DeadlineAndReuseAsync()
    {
        int requests = 0;
        byte[] png = PngEncoder.EncodeToByteArray(new byte[4], 1, 1, ColorComponents.RedGreenBlueAlpha);
        using var client = new HttpClient(new Script(async (request, stop) =>
        {
            if (++requests == 2)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, stop);
            }

            return Ok(request.RequestUri!.AbsolutePath.EndsWith(".json", StringComparison.Ordinal) ? Encoding.UTF8.GetBytes("{}") : png);
        }));
        var policy = new HttpMvtPolicy(_scope, "public", deadline: TimeSpan.FromMilliseconds(500), maxRetryAfter: TimeSpan.Zero);
        await using var loader = HttpSpriteAtlasLoader.BorrowTrustedClient(policy, client, true, 256, 1024, 4);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync(new(_scope, "atlas.json"), new(_scope, "atlas.png")));
        using MapLibreSpritePixels pixels = await loader.LoadAsync(new(_scope, "atlas.json"), new(_scope, "atlas.png"));
        Assert.Equal(4, requests);
        Assert.Equal(4, pixels.ResidentPixelBytes);
    }

    /// <summary>Unknown-length responses are counted; compression, wrong media and redirects reject without decoding.</summary>
    /// <param name="mode">Invalid response kind.</param>
    /// <returns>Completion.</returns>
    [Theory]
    [InlineData("unknown")]
    [InlineData("compressed")]
    [InlineData("media")]
    [InlineData("redirect")]
    public async Task InvalidResponsesAsync(string mode)
    {
        using var client = new HttpClient(new Script((_, _) =>
        {
            HttpResponseMessage response = mode == "redirect" ? new(HttpStatusCode.Found) : Ok([]);
            if (mode == "unknown")
            {
                response.Content = new StreamContent(new UnknownLength(new byte[257]));
                Assert.Null(response.Content.Headers.ContentLength);
            }

            if (mode == "compressed")
            {
                response.Content.Headers.ContentEncoding.Add("gzip");
            }

            if (mode == "media")
            {
                response.Content.Headers.ContentType = new("image/jpeg");
            }

            return Task.FromResult(response);
        }));
        await using var loader = HttpSpriteAtlasLoader.BorrowTrustedClient(_policy, client, true, 256, 1024, 4);
        Exception? error = await Record.ExceptionAsync(() => loader.LoadAsync(new(_scope, "atlas.json"), new(_scope, "atlas.png")));
        Assert.True(error is InvalidDataException or HttpRequestException);
    }

    private static HttpResponseMessage Ok(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private sealed class UnknownLength(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class Script(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => handler(request, cancellationToken);
    }
}
