using Lumyte.Maps.Mvt;

namespace Lumyte.Maps.Http;

/// <summary>Native counted glyph range acquisition and bounded PBF decoding outside recording.</summary>
public sealed class HttpMapLibreGlyphLoader : IAsyncDisposable
{
    private readonly MapTileLoadProfile _profile;
    private readonly HttpMvtPolicy _policy;
    private readonly HttpMapDocumentReader _reader;
    private volatile bool _stopped;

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
        _policy = policy;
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

    /// <summary>Prepares a finite plan sequentially, returning no partial batch on failure or cancellation.</summary>
    /// <param name="plan">Copied Unicode demand; all request scopes are validated before acquisition.</param>
    /// <param name="maxPreparedBytes">Aggregate CPU budget including retained results and one full decoder reservation; transport remains independently counted.</param>
    /// <param name="cancellationToken">Caller stop signal checked before and after every range.</param>
    /// <returns>Immutable independently owned CPU results; no implicit cache or upload is introduced.</returns>
    public Task<MapLibreGlyphBatch> LoadPlanAsync(MapLibreGlyphPlan plan, long maxPreparedBytes, CancellationToken cancellationToken = default)
        => LoadPlanAsync(plan, maxPreparedBytes, null, cancellationToken);

    /// <summary>Reuses explicitly host-authorized CPU cache entries while acquiring misses through the strict reader.</summary>
    /// <param name="plan">Finite demand; every scope is validated even on cache hits.</param>
    /// <param name="maxPreparedBytes">Batch references plus retained ranges and one miss decoder reservation.</param>
    /// <param name="cache">Optional borrowed CPU cache; no automatic insertion or server cache-policy override.</param>
    /// <param name="cancellationToken">Caller stop signal.</param>
    /// <returns>Immutable full batch; misses are never automatically retained in the cache.</returns>
    public async Task<MapLibreGlyphBatch> LoadPlanAsync(MapLibreGlyphPlan plan, long maxPreparedBytes, MapLibreGlyphCache? cache, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ObjectDisposedException.ThrowIf(_stopped, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (maxPreparedBytes <= 0 || plan.Requests.Count > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPreparedBytes));
        }

        long retained = checked(plan.RetainedMetadataBytes + 256 + (plan.Requests.Count * 8L));
        foreach (MapLibreGlyphRequest request in plan.Requests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            request.ValidatePolicy(_policy);
        }

        if (retained > maxPreparedBytes)
        {
            throw new InvalidOperationException("Glyph plan preparation budget exceeded.");
        }

        var ranges = new MapLibreGlyphRange[plan.Requests.Count];
        for (int index = 0; index < ranges.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(_stopped, this);
            MapLibreGlyphRange range;
            if (cache is not null && cache.TryGet(plan.Requests[index], out MapLibreGlyphRange? cached))
            {
                range = cached!;
            }
            else
            {
                if (_profile.MaxReservationBytesPerTile > maxPreparedBytes - retained)
                {
                    throw new InvalidOperationException("Glyph plan decode reservation exceeded.");
                }

                range = await LoadAsync(plan.Requests[index], cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            retained = checked(retained + range.RetainedBytes);
            if (retained > maxPreparedBytes)
            {
                throw new InvalidOperationException("Glyph plan retained capacity exceeded.");
            }

            ranges[index] = range;
        }

        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_stopped, this);
        return new(ranges, retained);
    }

    /// <summary>Acquires and packs a complete finite plan with disjoint decode and atlas reservations.</summary>
    /// <param name="plan">Scoped finite demand limited to one atlas font stack.</param>
    /// <param name="width">Atlas width from4 to4096 texels.</param>
    /// <param name="height">Atlas height from4 to4096 texels.</param>
    /// <param name="encoding">Explicit application-verified SDF encoding.</param>
    /// <param name="maxCombinedBytes">Total batch and packing preparation cap, excluding independently counted transport.</param>
    /// <param name="atlasPreparationBytes">Reserved packing capacity unavailable to acquisition.</param>
    /// <param name="cache">Optional borrowed cache, never implicitly modified.</param>
    /// <param name="pixelRatio">Finite positive texels per logical pixel, at most8.</param>
    /// <param name="cancellationToken">Caller stop signal through acquisition and packing.</param>
    /// <returns>Independent immutable CPU atlas only after complete success; no GPU or transport owner is retained.</returns>
    public async Task<MapLibreGlyphAtlas> LoadAtlasAsync(MapLibreGlyphPlan plan, int width, int height, MapSpriteSdfEncoding encoding, long maxCombinedBytes, long atlasPreparationBytes, MapLibreGlyphCache? cache = null, float pixelRatio = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(encoding);
        ObjectDisposedException.ThrowIf(_stopped, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (width is < 4 or > 4096 || height is < 4 or > 4096 || !float.IsFinite(pixelRatio) || pixelRatio <= 0 || pixelRatio > 8 || encoding.HaloPadding > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (atlasPreparationBytes < 8192L + (width * height * 4L) || maxCombinedBytes <= atlasPreparationBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(atlasPreparationBytes));
        }

        if (plan.Requests.Count is < 1 or > 16 || plan.Requests.Any(request => request.FontStack != plan.Requests[0].FontStack))
        {
            throw new ArgumentException("One atlas requires one font stack and one to16 ranges.", nameof(plan));
        }

        MapLibreGlyphBatch batch = await LoadPlanAsync(plan, maxCombinedBytes - atlasPreparationBytes, cache, cancellationToken).ConfigureAwait(false);
        MapLibreGlyphAtlas atlas = batch.PrepareAtlas(width, height, encoding, checked(batch.RetainedBytes + atlasPreparationBytes), pixelRatio, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_stopped, this);
        return atlas;
    }

    /// <summary>Stops admission and cancels/drains all admitted reads and decoding before releasing owned transport.</summary>
    /// <returns>Shared completion after every active response/body/parser has released.</returns>
    public ValueTask DisposeAsync()
    {
        _stopped = true;
        return _reader.DisposeAsync();
    }
}
