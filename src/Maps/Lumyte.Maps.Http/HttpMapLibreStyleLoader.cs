namespace Lumyte.Maps.Http;

/// <summary>Native counted style-document acquisition outside rendering, sharing strict transport and drained stop.</summary>
public sealed class HttpMapLibreStyleLoader : IAsyncDisposable
{
    private readonly HttpMvtPolicy _policy;
    private readonly HttpMapDocumentReader _reader;

    /// <summary>Initializes a new instance of the <see cref="HttpMapLibreStyleLoader"/> class.</summary>
    /// <param name="policy">Explicit scope, counted wire/resident/admission limits and total deadline.</param>
    /// <param name="maxStyleBytes">Positive UTF8 body limit at most4Mi; default512Ki fits default policy scratch reservation.</param>
    public HttpMapLibreStyleLoader(HttpMvtPolicy policy, int maxStyleBytes = 524288)
        : this(policy, maxStyleBytes, null)
    {
    }

    private HttpMapLibreStyleLoader(HttpMvtPolicy policy, int maxBytes, HttpClient? client)
    {
        _policy = policy;
        _reader = new(policy, maxBytes, 4 * 1024 * 1024, client);
    }

    /// <summary>Borrows a client under the explicit unverified strict-handler contract.</summary>
    /// <param name="policy">Immutable resource scope and limits.</param>
    /// <param name="client">Client with redirects/decompression/cookies/credentials/proxy/draining disabled and empty default headers.</param>
    /// <param name="trustHandlerContract">Acknowledgement that handler behavior cannot be inspected.</param>
    /// <param name="maxStyleBytes">Counted style body cap and parse scratch reservation basis.</param>
    /// <returns>A loader that does not own or dispose the borrowed client.</returns>
    public static HttpMapLibreStyleLoader BorrowTrustedClient(HttpMvtPolicy policy, HttpClient client, bool trustHandlerContract, int maxStyleBytes = 524288)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!trustHandlerContract || client.DefaultRequestHeaders.Any())
        {
            throw new ArgumentException("An acknowledged trusted handler and empty default headers are required.");
        }

        return new(policy, maxStyleBytes, client);
    }

    /// <summary>Acquires a structurally checked style without redirects, retries, decompression or hidden caching.</summary>
    /// <param name="uri">Exact policy-scoped style URI.</param>
    /// <param name="cancellationToken">Caller stop signal, linked with loader stop and total deadline through parsing.</param>
    /// <returns>Immutable document independent of loader/response lifetime; caller owns retained snapshot memory.</returns>
    public Task<MapLibreStyleDocument> LoadAsync(Uri uri, CancellationToken cancellationToken = default)
        => _reader.LoadAsync(uri, (json, address, token) => MapLibreStyleDocument.Parse(json, address, _policy, token), cancellationToken);

    /// <summary>Stops admission and cancels/drains all admitted transport and parsing work.</summary>
    /// <returns>Shared completion after owned response/body/client resources are released.</returns>
    public ValueTask DisposeAsync() => _reader.DisposeAsync();
}
