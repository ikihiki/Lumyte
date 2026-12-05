using System.Buffers.Binary;
using System.Net;
using System.Text;
using Lumyte.Maps.Http;

namespace Lumyte.Maps.Images.Stb;

/// <summary>Scoped native atlas JSON/PNG acquisition and decoding with nonqueued admission and drained shutdown.</summary>
public sealed class HttpSpriteAtlasLoader : IAsyncDisposable
{
    private readonly HttpMvtPolicy _policy;
    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly int _jsonCap;
    private readonly int _pngCap;
    private readonly int _rgbaCap;
    private readonly int _slots;
    private readonly long _working;
    private readonly object _sync = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _active;
    private bool _stopped;
    private Task? _disposeTask;

    /// <summary>Initializes a new instance of the <see cref="HttpSpriteAtlasLoader"/> class with strict native transport.</summary>
    /// <param name="policy">Scope, total deadline and aggregate working capacity.</param>
    /// <param name="maxJsonBytes">Metadata body cap, at most4Mi.</param>
    /// <param name="maxPngBytes">PNG body cap, at most16Mi.</param>
    /// <param name="maxRgbaBytes">Decoded RGBA capacity per atlas.</param>
    /// <param name="maxOperations">Nonqueued concurrent complete preparations, bounded by policy admission.</param>
    public HttpSpriteAtlasLoader(HttpMvtPolicy policy, int maxJsonBytes = 262144, int maxPngBytes = 4194304, int maxRgbaBytes = 4194304, int maxOperations = 1)
        : this(policy, maxJsonBytes, maxPngBytes, maxRgbaBytes, maxOperations, null)
    {
    }

    private HttpSpriteAtlasLoader(HttpMvtPolicy policy, int json, int png, int rgba, int slots, HttpClient? client)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("Strict native sprite handler controls are unavailable in Browser fetch.");
        }

        _working = checked((16L * (json + 1L)) + (2L * (png + 1L)) + (8L * rgba) + (12 * 1024 * 1024));
        if (json is <= 0 or > 4 * 1024 * 1024 || png is <= 0 or > 16 * 1024 * 1024 || rgba is <= 0 or > 64 * 1024 * 1024
            || slots <= 0 || slots > policy.MaxInFlight || Math.Max(json, png) > Math.Min(policy.MaxWireBytes, policy.MaxExpandedBytes)
            || _working > policy.MaxResidentBytes / slots)
        {
            throw new ArgumentException("Atlas transport/decode/admission capacity is invalid.");
        }

        _policy = policy;
        _jsonCap = json;
        _pngCap = png;
        _rgbaCap = rgba;
        _slots = slots;
        _ownsClient = client is null;
        _client = client ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false,
            UseProxy = false,
            MaxResponseDrainSize = 0,
            MaxResponseHeadersLength = 16,
            MaxConnectionsPerServer = slots,
            ConnectTimeout = policy.Deadline,
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    /// <summary>Borrows a client under an explicit unverified strict-handler contract; caller retains ownership.</summary>
    /// <param name="policy">Scope/deadline/capacity policy.</param>
    /// <param name="client">Client honoring cancellation with redirects/decompression/cookies/proxy/credentials/draining disabled and no default headers.</param>
    /// <param name="trustHandlerContract">Explicit acknowledgement of uninspectable handler behavior.</param>
    /// <param name="maxJsonBytes">Metadata body cap.</param>
    /// <param name="maxPngBytes">PNG body cap.</param>
    /// <param name="maxRgbaBytes">Decoded atlas cap.</param>
    /// <param name="maxOperations">Concurrent preparation cap.</param>
    /// <returns>An acquisition owner that does not dispose the client.</returns>
    public static HttpSpriteAtlasLoader BorrowTrustedClient(HttpMvtPolicy policy, HttpClient client, bool trustHandlerContract, int maxJsonBytes = 262144, int maxPngBytes = 4194304, int maxRgbaBytes = 4194304, int maxOperations = 1)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!trustHandlerContract || client.DefaultRequestHeaders.Any())
        {
            throw new ArgumentException("Acknowledged strict handler and empty default headers are required.");
        }

        return new(policy, maxJsonBytes, maxPngBytes, maxRgbaBytes, maxOperations, client);
    }

    /// <summary>Loads one copied style sprite declaration under this loader's scope and admission limits.</summary>
    /// <param name="source">Prepared1x/2x sprite URLs.</param>
    /// <param name="cancellationToken">Caller stop signal.</param>
    /// <returns>Independent caller-owned atlas; namespace remains in source.Id.</returns>
    public Task<MapLibreSpritePixels> LoadSourceAsync(MapLibreSpriteSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        return LoadAsync(source.JsonUri, source.PngUri, cancellationToken);
    }

    /// <summary>Acquires both scoped resources and returns independent owned pixels outside recording.</summary>
    /// <param name="jsonUri">Explicit metadata URI.</param>
    /// <param name="pngUri">Explicit PNG URI.</param>
    /// <param name="cancellationToken">Caller stop signal linked to total deadline and loader shutdown.</param>
    /// <returns>Caller-owned pixels; retained results are outside loader admission accounting.</returns>
    public async Task<MapLibreSpritePixels> LoadAsync(Uri jsonUri, Uri pngUri, CancellationToken cancellationToken = default)
    {
        ValidateUri(jsonUri);
        ValidateUri(pngUri);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_stopped, this);
            if (_active >= _slots)
            {
                throw new InvalidOperationException("Atlas admission capacity exceeded; work is not queued.");
            }

            _active++;
        }

        MapLibreSpritePixels? prepared = null;
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
            linked.CancelAfter(_policy.Deadline);
            (byte[] json, int jsonLength) = await ReadAsync(jsonUri, _jsonCap, "application/json", linked.Token).ConfigureAwait(false);
            (byte[] png, int pngLength) = await ReadAsync(pngUri, _pngCap, "image/png", linked.Token).ConfigureAwait(false);
            if (pngLength < 33)
            {
                throw new InvalidDataException("PNG header is truncated.");
            }

            uint width = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
            uint height = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));
            if (width is 0 or > 16384 || height is 0 or > 16384 || (long)width * height * 4 > _rgbaCap)
            {
                throw new InvalidDataException("Decoded atlas capacity exceeded.");
            }

            int bom = jsonLength >= 3 && json[0] == 239 && json[1] == 187 && json[2] == 191 ? 3 : 0;
            string metadata = new UTF8Encoding(false, true).GetString(json, bom, jsonLength - bom);
            var manifest = MapLibreSpriteManifest.Parse(metadata, (int)width, (int)height, maxImageBytes: _rgbaCap, cancellationToken: linked.Token);
            prepared = MapLibreSpritePng.Decode(manifest, png.AsSpan(0, pngLength), _working, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            return prepared;
        }
        catch
        {
            prepared?.Dispose();
            throw;
        }
        finally
        {
            lock (_sync)
            {
                _active--;
                if (_stopped && _active == 0)
                {
                    _drained.TrySetResult();
                }
            }
        }
    }

    /// <summary>Stops admission, cancels both HTTP reads/decoding and drains admitted preparations; idempotent.</summary>
    /// <returns>Completion after all response/body and decoder work ends.</returns>
    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            return new(_disposeTask ??= DisposeCoreAsync());
        }
    }

    private void ValidateUri(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        _policy.Validate(uri);
        if (uri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Atlas URI capacity exceeded.");
        }
    }

    private async Task<(byte[] Bytes, int Length)> ReadAsync(Uri uri, int cap, string mediaType, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        string? actual = response.Content.Headers.ContentType?.MediaType;
        if (response.Content.Headers.ContentEncoding.Count != 0 || response.Content.Headers.ContentLength > cap
            || (actual is not null && !string.Equals(actual, mediaType, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("Atlas response representation is unsupported or exceeds capacity.");
        }

        byte[] bytes = new byte[cap + 1];
        using Stream body = await response.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        int count = 0;
        while (count < bytes.Length)
        {
            int read = await body.ReadAsync(bytes.AsMemory(count), stop).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            count += read;
        }

        if (count > cap)
        {
            throw new InvalidDataException("Counted atlas body capacity exceeded.");
        }

        stop.ThrowIfCancellationRequested();
        return (bytes, count);
    }

    private async Task DisposeCoreAsync()
    {
        _stopped = true;
        if (_active == 0)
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
