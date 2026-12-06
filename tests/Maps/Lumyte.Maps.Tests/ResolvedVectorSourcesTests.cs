using System.Net;
using System.Text;
using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Finite all-or-nothing source metadata preparation without hidden transport ownership.</summary>
public sealed class ResolvedVectorSourcesTests
{
    private const string Manifest = "{\"tilejson\":\"3.0.0\",\"tiles\":[\"tiles/{z}/{x}/{y}.pbf\"]}";
    private const string AliasStyle = "{\"version\":8,\"sources\":{\"a\":{\"type\":\"vector\",\"url\":\"source.json\"},\"b\":{\"type\":\"vector\",\"url\":\"source.json\"},\"inline\":{\"type\":\"vector\",\"tiles\":[\"local/{z}/{x}/{y}.pbf\"]}},\"layers\":[]}";
    private static readonly Uri _scope = new("https://example.test/maps/");
    private static readonly Uri _styleUri = new(_scope, "style.json");
    private static readonly HttpMvtPolicy _policy = new(_scope, "public", maxInFlight: 1);

    /// <summary>Remote aliases reuse one response while inline metadata makes no request and order remains explicit.</summary>
    /// <returns>Immutable prepared sources independent of loader and input list lifetimes.</returns>
    [Fact]
    public async Task AliasesInlineAndSnapshotAsync()
    {
        var document = MapLibreStyleDocument.Parse(AliasStyle, _styleUri, _policy);
        using var handler = new Script((_, _) => Task.FromResult(Ok(Manifest)));
        using var client = new HttpClient(handler);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(_policy, client, true, 4096);
        var input = new List<string> { "b", "inline", "a" };
        MapLibreResolvedVectorSources result = await document.ResolveVectorSourcesAsync(loader, input, 1024 * 1024);
        input.Clear();
        await loader.DisposeAsync();
        Assert.Equal(new[] { "b", "inline", "a" }, result.SourceIds);
        Assert.Equal(1, handler.Count);
        Assert.Same(result.Manifests["a"], result.Manifests["b"]);
        Assert.NotSame(result.Manifests["a"], result.Manifests["inline"]);
        Assert.Equal(new Uri(_scope, "local/0/0/0.pbf"), result.Manifests["inline"].GetTileUri(new(0, 0, 0)));
        Assert.Equal(new Uri(_scope, "tiles/0/0/0.pbf"), result.Manifests["b"].GetTileUri(new(0, 0, 0)));
        Assert.True(result.RetainedMetadataBytes > result.Manifests["a"].RetainedMetadataBytes);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, MapLibreTileJson>)result.Manifests).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<string>)result.SourceIds).Clear());
    }

    /// <summary>Invalid selection or a later scoped URI fails before the first HTTP operation.</summary>
    /// <param name="mode">Invalid selection or resource binding.</param>
    /// <returns>Zero side-effect prevalidation.</returns>
    [Theory]
    [InlineData("empty")]
    [InlineData("duplicate")]
    [InlineData("count")]
    [InlineData("unknown")]
    [InlineData("scope")]
    [InlineData("loader-scope")]
    [InlineData("budget")]
    public async Task PrevalidationAsync(string mode)
    {
        string json = mode == "scope" ? AliasStyle.Replace("\"b\":{\"type\":\"vector\",\"url\":\"source.json\"}", "\"b\":{\"type\":\"vector\",\"url\":\"https://outside.test/source.json\"}", StringComparison.Ordinal) : mode == "loader-scope" ? AliasStyle.Replace("\"url\":\"source.json\"", "\"url\":\"narrow/source.json\"", StringComparison.Ordinal).Replace("\"b\":{\"type\":\"vector\",\"url\":\"narrow/source.json\"}", "\"b\":{\"type\":\"vector\",\"url\":\"wide/source.json\"}", StringComparison.Ordinal) : AliasStyle;
        var document = MapLibreStyleDocument.Parse(json, _styleUri, _policy);
        using var handler = new Script((_, _) => Task.FromResult(Ok(Manifest)));
        using var client = new HttpClient(handler);
        HttpMvtPolicy policy = mode == "loader-scope" ? new(new Uri(_scope, "narrow/"), "public", maxInFlight: 1) : _policy;
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(policy, client, true, 4096);
        string[] ids = mode switch
        {
            "empty" => [],
            "duplicate" => ["a", "a"],
            "count" => Enumerable.Range(0, 17).Select(i => "id" + i).ToArray(),
            "unknown" => ["a", "missing"],
            _ => ["a", "b"],
        };
        Exception? error = await Record.ExceptionAsync(() => document.ResolveVectorSourcesAsync(loader, ids, mode == "budget" ? 1 : 1024 * 1024));
        Assert.True(error is ArgumentException or InvalidOperationException or NotSupportedException);
        Assert.Equal(0, handler.Count);
    }

    /// <summary>One immutable remote manifest is charged once for aliases; distinct results cannot exceed residency.</summary>
    /// <returns>Exact charge comparison, rejected partial result and reusable borrowed loader.</returns>
    [Fact]
    public async Task MetadataBudgetAsync()
    {
        var document = MapLibreStyleDocument.Parse(AliasStyle, _styleUri, _policy);
        using var handler = new Script((_, _) => Task.FromResult(Ok(Manifest)));
        using var client = new HttpClient(handler);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(_policy, client, true, 4096);
        MapLibreResolvedVectorSources one = await document.ResolveVectorSourcesAsync(loader, ["a"], 1024 * 1024);
        long budget = one.RetainedMetadataBytes + 516;
        MapLibreResolvedVectorSources aliases = await document.ResolveVectorSourcesAsync(loader, ["a", "b"], budget);
        Assert.Equal(budget, aliases.RetainedMetadataBytes);
        string distinct = AliasStyle.Replace("\"b\":{\"type\":\"vector\",\"url\":\"source.json\"}", "\"b\":{\"type\":\"vector\",\"url\":\"other.json\"}", StringComparison.Ordinal);
        var changed = MapLibreStyleDocument.Parse(distinct, _styleUri, _policy);
        await Assert.ThrowsAsync<InvalidOperationException>(() => changed.ResolveVectorSourcesAsync(loader, ["a", "b"], budget));
        Assert.Single((await document.ResolveVectorSourcesAsync(loader, ["a"], 1024 * 1024)).Manifests);
        Assert.Equal(5, handler.Count);
        var schema = MapLibreTileJson.Parse(Manifest.Replace("\"tiles\"", "\"vector_layers\":[{\"id\":\"roads\",\"fields\":{\"name\":\"String\"},\"description\":\"Road schema\"}],\"tiles\"", StringComparison.Ordinal), new(_scope, "source.json"), _policy);
        Assert.True(schema.RetainedMetadataBytes > one.Manifests["a"].RetainedMetadataBytes);
    }

    /// <summary>Caller or loader stop aborts a sequential batch before later sources and never disposes the borrowed loader.</summary>
    /// <param name="ownerStops">Stop the loader instead of the caller token.</param>
    /// <returns>No third request or partial snapshot, with owner-controlled recovery.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationAsync(bool ownerStops)
    {
        string json = AliasStyle.Replace("\"b\":{\"type\":\"vector\",\"url\":\"source.json\"}", "\"b\":{\"type\":\"vector\",\"url\":\"second.json\"},\"c\":{\"type\":\"vector\",\"url\":\"third.json\"}", StringComparison.Ordinal);
        var document = MapLibreStyleDocument.Parse(json, _styleUri, _policy);
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new Script(async (request, token) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("second.json", StringComparison.Ordinal))
            {
                arrived.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return Ok(Manifest);
        });
        using var client = new HttpClient(handler);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(_policy, client, true, 4096);
        using var stop = new CancellationTokenSource();
        Task<MapLibreResolvedVectorSources> pending = document.ResolveVectorSourcesAsync(loader, ["a", "b", "c"], 1024 * 1024, stop.Token);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (ownerStops)
        {
            await loader.DisposeAsync();
        }
        else
        {
            stop.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(2, handler.Count);
        if (!ownerStops)
        {
            Assert.Single((await document.ResolveVectorSourcesAsync(loader, ["a"], 1024 * 1024)).Manifests);
        }
    }

    /// <summary>A broad loader cannot widen the original style resource scope through a remote manifest.</summary>
    /// <returns>Template rejection before metadata publication.</returns>
    [Fact]
    public async Task OriginalScopeRemainsAuthoritativeAsync()
    {
        var narrow = new HttpMvtPolicy(new Uri(_scope, "narrow/"), "public", maxInFlight: 1);
        var document = MapLibreStyleDocument.Parse(AliasStyle, new(_scope, "narrow/style.json"), narrow);
        using var handler = new Script((_, _) => Task.FromResult(Ok(Manifest.Replace("tiles/", "../outside/", StringComparison.Ordinal))));
        using var client = new HttpClient(handler);
        await using var loader = HttpTileJsonLoader.BorrowTrustedClient(_policy, client, true, 4096);
        await Assert.ThrowsAsync<InvalidOperationException>(() => document.ResolveVectorSourcesAsync(loader, ["a"], 1024 * 1024));
        Assert.Equal(1, handler.Count);
    }

    private static HttpResponseMessage Ok(string json) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(json)) };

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
