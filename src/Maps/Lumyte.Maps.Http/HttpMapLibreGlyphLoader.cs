using Lumyte.Maps.Mvt;

namespace Lumyte.Maps.Http;

/// <summary>Native counted glyph range acquisition and bounded PBF decoding outside recording.</summary>
public sealed class HttpMapLibreGlyphLoader : IAsyncDisposable
{
    private readonly MapTileLoadProfile _profile;
    private readonly HttpMapDocumentReader _reader;

    /// <summary>Initializes a new instance of the <see cref="HttpMapLibreGlyphLoader"/> class.</summary>
    /// <param name="policy">Native transport scope, nonqueuing admission, deadline and aggregate residency.</param>
    /// <param name="profile">Explicit glyph decode reservation, summed with counted transport buffers per admitted operation.</param>
    /// <param name="maxGlyphBytes">Counted PBF input cap at most4MiB, also within profile input limits.</param>
    public HttpMapLibreGlyphLoader(HttpMvtPolicy policy, MapTileLoadProfile profile, int maxGlyphBytes = 262144)
        : this(policy, profile, maxGlyphBytes, null)
    {
    }

    private HttpMapLibreGlyphLoader(HttpMvtPolicy policy, MapTileLoadProfile profile, int maxBytes, HttpClient? client)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(profile);
        if (maxBytes <= 0 || maxBytes > profile.MaxInputBytes || profile.MaxReservationBytesPerTile > (policy.MaxResidentBytes / policy.MaxInFlight) - maxBytes - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(profile));
        }

        _profile = profile;
        _reader = new(policy, maxBytes, 4 * 1024 * 1024, client);
    }

    /// <summary>Borrows an explicitly trusted client without taking ownership or inspecting hidden handler behavior.</summary>
    /// <param name="policy">Original loader scope and capacities.</param>
    /// <param name="profile">Bounded glyph decode allocation profile.</param>
    /// <param name="client">Handler with redirects/decompression/cookies/credentials/proxy/draining disabled and empty default headers.</param>
    /// <param name="trustHandlerContract">Explicit acknowledgement of the unverified handler contract.</param>
    /// <param name="maxGlyphBytes">Counted input cap.</param>
    /// <returns>A loader that leaves the borrowed client alive.</returns>
    public static HttpMapLibreGlyphLoader BorrowTrustedClient(HttpMvtPolicy policy, MapTileLoadProfile profile, HttpClient client, bool trustHandlerContract, int maxGlyphBytes = 262144)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!trustHandlerContract || client.DefaultRequestHeaders.Any())
        {
            throw new ArgumentException("Acknowledged strict handler and empty default headers are required.");
        }

        return new(policy, profile, maxGlyphBytes, client);
    }

    /// <summary>Acquires exactly one selected range without redirects, retries, decompression or implicit cache.</summary>
    /// <param name="request">Scope-proven declaration/font/range selection; no arbitrary encoded URI is accepted.</param>
    /// <param name="cancellationToken">Caller stop signal, linked with owner stop/deadline through decoding.</param>
    /// <returns>Copied CPU bitmap/metrics independent of response and loader lifetime.</returns>
    public Task<MapLibreGlyphRange> LoadAsync(MapLibreGlyphRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _reader.LoadGlyphAsync(request, (bytes, _, token) => MapLibreGlyphDecoder.Decode(bytes, request.FontStack, request.Start, _profile, token), cancellationToken);
    }

    /// <summary>Stops admission and cancels/drains all admitted reads and decoding before releasing owned transport.</summary>
    /// <returns>Shared completion after every active response/body/parser has released.</returns>
    public ValueTask DisposeAsync() => _reader.DisposeAsync();
}
