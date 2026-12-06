using Lumyte.Maps.Mvt;
using Lumyte.Resources;

namespace Lumyte.Maps.Http;

/// <summary>Finite caller-budgeted HTTP source routing; each owned source retains its transport and drained-stop contracts.</summary>
public sealed class HttpMvtSourceGroup : IResourceSource, IAsyncDisposable
{
    private readonly Dictionary<ResourceId, HttpMvtSource> _routes = [];
    private readonly HttpMvtSource[] _sources;
    private readonly object _sync = new();
    private Task? _disposeTask;

    /// <summary>Initializes a new instance of the <see cref="HttpMvtSourceGroup"/> class without starting requests.</summary>
    /// <param name="registrations">One to16 distinct finite source registrations.</param>
    /// <param name="maxResidentBytes">Aggregate transport budget, at least the sum of source policies.</param>
    /// <param name="maxInFlight">Aggregate admission limit, at least the sum of source limits.</param>
    public HttpMvtSourceGroup(IEnumerable<HttpMvtRegistration> registrations, long maxResidentBytes, int maxInFlight)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        var copied = new List<HttpMvtRegistration>();
        long resident = 0;
        long admission = 0;
        int entries = 0;
        foreach (HttpMvtRegistration registration in registrations)
        {
            ArgumentNullException.ThrowIfNull(registration);
            if (copied.Count >= 16)
            {
                throw new ArgumentException("At most16 sources may be grouped.");
            }

            resident = checked(resident + registration.Policy.MaxResidentBytes);
            admission += registration.Policy.MaxInFlight;
            entries += registration.TileIds.Count;
            if (resident > maxResidentBytes || admission > maxInFlight || entries > 4096)
            {
                throw new ArgumentException("Aggregate source resource budget exceeded.");
            }

            copied.Add(registration);
        }

        Stage = MvtResourceStage.FromRegistrations(copied.Select(registration => registration.Mvt));
        _sources = new HttpMvtSource[copied.Count];
        int created = 0;
        try
        {
            for (int i = 0; i < copied.Count; i++)
            {
                var source = new HttpMvtSource(copied[i]);
                _sources[i] = source;
                created++;
                foreach (MapTileId tile in copied[i].TileIds)
                {
                    _routes.Add(copied[i].GetKey(tile).Address.Id, source);
                }
            }
        }
        catch
        {
            // No requests can start before construction publishes the group.
            for (int i = 0; i < created; i++)
            {
                _sources[i].DisposeAsync().GetAwaiter().GetResult();
            }

            throw;
        }
    }

    /// <summary>Gets the single exact-registration decoder stage for the shared manager.</summary>
    public MvtResourceStage Stage { get; }

    /// <inheritdoc />
    public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default)
        => Route(id).GetRevisionAsync(id, cancellationToken);

    /// <inheritdoc />
    public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default)
        => Route(id).OpenSnapshotAsync(id, cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            return new(_disposeTask ??= Task.WhenAll(_sources.Select(source => source.DisposeAsync().AsTask())));
        }
    }

    private HttpMvtSource Route(ResourceId id)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposeTask is not null, this);
            return _routes.TryGetValue(id, out HttpMvtSource? source) ? source : throw new FileNotFoundException("Unknown grouped source tile.");
        }
    }
}
