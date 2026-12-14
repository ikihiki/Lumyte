using System.Net;
using System.Text;

namespace Lumyte.Maps.Http;

/// <summary>Native bounded document acquisition outside recording, with finite admission and drained shutdown.</summary>
internal sealed class HttpMapDocumentReader : IAsyncDisposable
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

    internal HttpMapDocumentReader(HttpMvtPolicy policy, int maxBytes, int maxAllowedBytes, HttpClient? client)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("Strict native document handler controls are unavailable in Browser fetch.");
        }

        if (maxBytes <= 0 || maxBytes > maxAllowedBytes || maxBytes > policy.MaxWireBytes || maxBytes > policy.MaxExpandedBytes || 16L * (maxBytes + 1) * policy.MaxInFlight > policy.MaxResidentBytes)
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

    /// <summary>Stops admission, cancels active work and drains all admitted reads; repeated disposal shares completion.</summary>
    /// <returns>Completion after active operations release response/body resources.</returns>
    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            return new(_disposeTask ??= DisposeCoreAsync());
        }
    }

    /// <summary>Fetches and parses one document without redirects, retries, decompression or hidden caching.</summary>
    /// <typeparam name="T">Copied parsed metadata type.</typeparam>
    /// <param name="uri">Document URI inside the policy scope.</param>
    /// <param name="parse">Bounded synchronous parser executed within admission and deadline scope.</param>
    /// <param name="cancellationToken">Caller stop signal, linked with loader stop and total deadline.</param>
    /// <returns>Copied metadata independent of loader/response lifetimes.</returns>
    internal Task<T> LoadAsync<T>(Uri uri, Func<string, Uri, CancellationToken, T> parse, CancellationToken cancellationToken)
        => LoadCoreAsync(
            uri,
            _policy.Validate,
            (bytes, address, token) =>
            {
                ReadOnlySpan<byte> span = bytes.Span;
                int bom = span.Length >= 3 && span[0] == 239 && span[1] == 187 && span[2] == 191 ? 3 : 0;
                string json = new UTF8Encoding(false, true).GetString(span[bom..]);
                return parse(json, address, token);
            },
            cancellationToken);

    internal Task<T> LoadGlyphAsync<T>(MapLibreGlyphRequest request, Func<ReadOnlyMemory<byte>, Uri, CancellationToken, T> parse, CancellationToken cancellationToken)
        => LoadCoreAsync(request.Uri, _ => request.ValidatePolicy(_policy), parse, cancellationToken);

    private async Task<T> LoadCoreAsync<T>(Uri uri, Action<Uri> validate, Func<ReadOnlyMemory<byte>, Uri, CancellationToken, T> parse, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        validate(uri);
        if (uri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Document URI capacity exceeded.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_stopped, this);
            if (_admitted >= _policy.MaxInFlight)
            {
                throw new InvalidOperationException("Document admission capacity exceeded; requests are not queued.");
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
                throw new InvalidDataException("Document compression or declared body size is unsupported.");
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
                throw new InvalidDataException("Document counted body capacity exceeded.");
            }

            // CancelAsync marks the source before its linked-token callbacks run.
            _stop.Token.ThrowIfCancellationRequested();
            linked.Token.ThrowIfCancellationRequested();
            T result = parse(bytes.AsMemory(0, count), uri, linked.Token);
            _stop.Token.ThrowIfCancellationRequested();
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
