using System.Net;
using System.Text;

namespace Lumyte.Maps.Http;

/// <summary>Native bounded TileJSON acquisition outside recording, with finite admission and drained shutdown.</summary>
public sealed class HttpTileJsonLoader : IAsyncDisposable
{
    private readonly HttpMvtPolicy _policy;
    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly int _maxBytes;
    private readonly object _sync = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _admitted;
    private bool _stopped;
    private Task? _disposeTask;

    /// <summary>Initializes a new instance of the <see cref="HttpTileJsonLoader"/> class with strict native handler controls.</summary>
    /// <param name="policy">Immutable scope, deadline, capacity and admission policy.</param>
    /// <param name="maxManifestBytes">Positive UTF8 body limit, at most 262144 and the wire limit.</param>
    public HttpTileJsonLoader(HttpMvtPolicy policy, int maxManifestBytes = 262144)
        : this(policy, maxManifestBytes, null)
    {
    }

    private HttpTileJsonLoader(HttpMvtPolicy policy, int maxBytes, HttpClient? client)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("Strict native TileJSON handler controls are unavailable in Browser fetch.");
        }

        if (maxBytes is <= 0 or > 262144 || maxBytes > policy.MaxWireBytes || maxBytes > policy.MaxExpandedBytes || 16L * (maxBytes + 1) * policy.MaxInFlight > policy.MaxResidentBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        }

        _policy = policy;
        _maxBytes = maxBytes;
        _ownsClient = client is null;
        _client = client ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false,
            UseProxy = false,
            MaxResponseDrainSize = 0,
            MaxResponseHeadersLength = 16,
            MaxConnectionsPerServer = policy.MaxInFlight,
            ConnectTimeout = policy.Deadline,
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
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
    public async Task<MapLibreTileJson> LoadAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uri);
        _policy.Validate(uri);
        if (uri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Manifest URI capacity exceeded.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_stopped, this);
            if (_admitted >= _policy.MaxInFlight)
            {
                throw new InvalidOperationException("TileJSON admission capacity exceeded; requests are not queued.");
            }

            _admitted++;
        }

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
            linked.CancelAfter(_policy.Deadline);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentEncoding.Count != 0 || response.Content.Headers.ContentLength > _maxBytes)
            {
                throw new InvalidDataException("TileJSON compression or declared body size is unsupported.");
            }

            byte[] bytes = new byte[_maxBytes + 1];
            using Stream body = await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
            int count = 0;
            while (count < bytes.Length)
            {
                int read = await body.ReadAsync(bytes.AsMemory(count), linked.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                count += read;
            }

            if (count > _maxBytes)
            {
                throw new InvalidDataException("TileJSON counted body capacity exceeded.");
            }

            linked.Token.ThrowIfCancellationRequested();
            int bom = count >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 ? 3 : 0;
            string json = new UTF8Encoding(false, true).GetString(bytes, bom, count - bom);
            var result = MapLibreTileJson.Parse(json, uri, _policy);
            linked.Token.ThrowIfCancellationRequested();
            return result;
        }
        finally
        {
            lock (_sync)
            {
                _admitted--;
                if (_stopped && _admitted == 0)
                {
                    _drained.TrySetResult();
                }
            }
        }
    }

    /// <summary>Stops admission, cancels active work and drains all admitted reads; repeated disposal shares completion.</summary>
    /// <returns>Completion after active operations release response/body resources.</returns>
    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            return new(_disposeTask ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        _stopped = true;
        if (_admitted == 0)
        {
            _drained.TrySetResult();
        }

        try
        {
            await _stop.CancelAsync().ConfigureAwait(false);
        }
        finally
        {
            await _drained.Task.ConfigureAwait(false);
            if (_ownsClient)
            {
                _client.Dispose();
            }

            _stop.Dispose();
        }
    }
}
