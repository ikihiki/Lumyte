namespace Lumyte.Maps.Http;

/// <summary>Native bounded TileJSON acquisition outside recording, with finite admission and drained shutdown.</summary>
public sealed class HttpTileJsonLoader : IAsyncDisposable
{
    private readonly HttpMvtPolicy _policy;
    private readonly HttpMapDocumentReader _reader;

    /// <summary>Initializes a new instance of the <see cref="HttpTileJsonLoader"/> class with strict native handler controls.</summary>
    /// <param name="policy">Immutable scope, deadline, capacity and admission policy.</param>
    /// <param name="maxManifestBytes">Positive UTF8 body limit, at most262144 and the wire limit.</param>
    public HttpTileJsonLoader(HttpMvtPolicy policy, int maxManifestBytes = 262144)
        : this(policy, maxManifestBytes, null)
    {
    }

    private HttpTileJsonLoader(HttpMvtPolicy policy, int maxBytes, HttpClient? client)
    {
        _policy = policy;
        _reader = new(policy, maxBytes, 262144, client);
    }

    /// <summary>Borrows a client under an explicit unverified strict-handler contract, without owning its lifetime.</summary>
    /// <param name="policy">Immutable request scope and limits.</param>
    /// <param name="client">Client with redirects/decompression/cookies/credentials/proxy/draining disabled and no default headers.</param>
    /// <param name="trustHandlerContract">Explicit acknowledgement that handler behavior cannot be inspected.</param>
    /// <param name="maxManifestBytes">Counted body limit.</param>
    /// <returns>A loader that never disposes the borrowed client.</returns>
    public static HttpTileJsonLoader BorrowTrustedClient(HttpMvtPolicy policy, HttpClient client, bool trustHandlerContract, int maxManifestBytes = 262144)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!trustHandlerContract || client.DefaultRequestHeaders.Any())
        {
            throw new ArgumentException("An acknowledged trusted handler and empty default headers are required.");
        }

        return new(policy, maxManifestBytes, client);
    }

    /// <summary>Fetches and parses one manifest without redirects, retries, decompression or hidden caching.</summary>
    /// <param name="uri">Manifest URI inside the policy scope.</param>
    /// <param name="cancellationToken">Caller stop signal, linked with loader stop and total deadline.</param>
    /// <returns>Copied metadata independent of loader/response lifetimes.</returns>
    public Task<MapLibreTileJson> LoadAsync(Uri uri, CancellationToken cancellationToken = default)
        => _reader.LoadAsync(uri, (json, address, _) => MapLibreTileJson.Parse(json, address, _policy), cancellationToken);

    /// <summary>Stops admission, cancels active work and drains all admitted reads; repeated disposal shares completion.</summary>
    /// <returns>Completion after active operations release response/body resources.</returns>
    public ValueTask DisposeAsync() => _reader.DisposeAsync();

    internal void ValidateManifestUri(Uri uri) => _policy.Validate(uri);
}
