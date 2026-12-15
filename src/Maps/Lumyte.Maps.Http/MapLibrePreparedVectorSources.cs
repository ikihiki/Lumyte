using System.Collections.ObjectModel;

namespace Lumyte.Maps.Http;

/// <summary>Finite source registrations and root demand, prepared without opening clients or starting requests.</summary>
public sealed class MapLibrePreparedVectorSources
{
    private MapLibrePreparedVectorSources(Dictionary<string, MapLibreHttpTileSet> sources, MapTileId[] candidates, int maxOverzoom)
    {
        Sources = new ReadOnlyDictionary<string, MapLibreHttpTileSet>(sources);
        SourceIds = Array.AsReadOnly(sources.Keys.ToArray());
        Registrations = Array.AsReadOnly(sources.Values.Select(source => source.Registration).ToArray());
        Candidates = Array.AsReadOnly(candidates);
        MaxOverzoom = maxOverzoom;
        TransportResidentBytes = Registrations.Sum(registration => registration.Policy.MaxResidentBytes);
        TransportMaxInFlight = Registrations.Sum(registration => registration.Policy.MaxInFlight);
    }

    /// <summary>Gets selected source identities in resolved metadata order.</summary>
    public IReadOnlyList<string> SourceIds { get; }

    /// <summary>Gets immutable source tile sets sharing exact HTTP/decoder registration identities.</summary>
    public IReadOnlyDictionary<string, MapLibreHttpTileSet> Sources { get; }

    /// <summary>Gets finite registrations in selected order, without owning any native HTTP lifetime.</summary>
    public IReadOnlyList<HttpMvtRegistration> Registrations { get; }

    /// <summary>Gets copied normalized/deduplicated root demand, stably sorted by zoom/X/Y.</summary>
    public IReadOnlyList<MapTileId> Candidates { get; }

    /// <summary>Gets explicit ancestor projection allowance, from0 to8.</summary>
    public int MaxOverzoom { get; }

    /// <summary>Gets minimum aggregate source transport residency for a new source group owner.</summary>
    public long TransportResidentBytes { get; }

    /// <summary>Gets minimum aggregate source admission for a new source group owner.</summary>
    public int TransportMaxInFlight { get; }

    /// <summary>Prepares all selected leaf routes and explicit overzoom ancestors without acquiring tiles.</summary>
    /// <param name="resolved">Immutable all-required metadata snapshot.</param>
    /// <param name="bindings">Exactly one ordinal selected id mapped to a distinct explicit dataset binding.</param>
    /// <param name="candidates">One to256 examined root identities, including duplicates; X wraps and Y validates.</param>
    /// <param name="maxOverzoom">Explicit nearest-source ancestor allowance, from0 to8; default disables projection.</param>
    /// <param name="cancellationToken">Preparation stop signal checked before enumeration and between sources/tiles.</param>
    /// <returns>All registrations or an exception, with no partial owner or request side effects.</returns>
    public static MapLibrePreparedVectorSources Create(MapLibreResolvedVectorSources resolved, IReadOnlyDictionary<string, MapLibreVectorSourceBinding> bindings, IEnumerable<MapTileId> candidates, int maxOverzoom = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(candidates);
        cancellationToken.ThrowIfCancellationRequested();
        if (bindings.Count != resolved.SourceIds.Count || maxOverzoom is < 0 or > 8)
        {
            throw new ArgumentException("Exact selected bindings and bounded overzoom are required.");
        }

        var datasets = new HashSet<string>(StringComparer.Ordinal);
        var bindingSnapshot = new Dictionary<string, MapLibreVectorSourceBinding>(StringComparer.Ordinal);
        int bindingCount = 0;
        foreach ((string name, MapLibreVectorSourceBinding binding) in bindings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(binding);
            if (++bindingCount > 16 || !resolved.SourceIds.Contains(name, StringComparer.Ordinal) || !datasets.Add(binding.DataSetId) || !bindingSnapshot.TryAdd(name, binding))
            {
                throw new ArgumentException("Source bindings must match selected ids and have distinct dataset identities.");
            }
        }

        if (bindingSnapshot.Count != resolved.SourceIds.Count)
        {
            throw new ArgumentException("Every selected source requires one exact binding.");
        }

        int minimum = resolved.Manifests.Values.Min(manifest => manifest.MinZoom);
        int maximum = resolved.Manifests.Values.Max(manifest => Math.Min(22, manifest.MaxZoom + maxOverzoom));
        var roots = new HashSet<MapTileId>();
        int examined = 0;
        foreach (MapTileId candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++examined > 256)
            {
                throw new ArgumentException("Root candidate enumeration exceeds256 identities.");
            }

            MapTileId normalized = candidate.Normalize();
            if (normalized.Zoom < minimum || normalized.Zoom > maximum)
            {
                throw new ArgumentOutOfRangeException(nameof(candidates));
            }

            roots.Add(normalized);
        }

        if (roots.Count == 0)
        {
            throw new ArgumentException("At least one root candidate is required.");
        }

        MapTileId[] copied = roots.OrderBy(tile => tile.Zoom).ThenBy(tile => tile.X).ThenBy(tile => tile.Y).ToArray();
        var output = new Dictionary<string, MapLibreHttpTileSet>(StringComparer.Ordinal);
        foreach (string id in resolved.SourceIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MapLibreTileJson manifest = resolved.Manifests[id];
            MapLibreVectorSourceBinding binding = bindingSnapshot[id];
            var ancestors = new HashSet<MapTileId>();
            foreach (MapTileId tile in copied)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int delta = Math.Max(0, tile.Zoom - manifest.MaxZoom);
                if (delta <= maxOverzoom)
                {
                    var source = new MapTileId(tile.Zoom - delta, tile.X >> delta, tile.Y >> delta);
                    if (manifest.CoversTile(source))
                    {
                        ancestors.Add(source);
                    }
                }
            }

            output.Add(id, MapLibreHttpTileSet.Create(manifest, binding.DataSetId, binding.ContentVersion, binding.Profile, ancestors.OrderBy(tile => tile.Zoom).ThenBy(tile => tile.X).ThenBy(tile => tile.Y), binding.FallbackAttribution, cancellationToken));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(output, copied, maxOverzoom);
    }

    /// <summary>Validates composite decode/projection budgets and builds the matching finite dependency graph.</summary>
    /// <param name="id">Application composite dataset identity.</param>
    /// <param name="version">Nonsecret composite revision.</param>
    /// <param name="schema">Composite style schema.</param>
    /// <param name="profile">Explicit aggregate decode/reservation/geometry limits.</param>
    /// <param name="attribution">Explicit complete credit for selected sources.</param>
    /// <param name="cancellationToken">Graph preparation stop signal.</param>
    /// <returns>A graph sharing exact prepared leaf keys and overzoom allowance; no clients are created.</returns>
    public MapCompositeTileSet CreateCompositeTileSet(string id, string version, string schema, MapTileLoadProfile profile, string attribution, CancellationToken cancellationToken = default)
        => MapCompositeTileSet.Create(id, version, schema, Sources.ToDictionary(pair => pair.Key, pair => (MapTileSet)pair.Value, StringComparer.Ordinal), Candidates, profile, attribution, cancellationToken, MaxOverzoom);

    /// <summary>Creates a caller-owned native transport group without starting any HTTP requests.</summary>
    /// <param name="maxResidentBytes">Explicit aggregate budget, at least TransportResidentBytes.</param>
    /// <param name="maxInFlight">Explicit aggregate admission, at least TransportMaxInFlight.</param>
    /// <returns>An owner to stop after sessions/managers; preparation itself never owns this lifetime.</returns>
    public HttpMvtSourceGroup CreateSourceGroup(long maxResidentBytes, int maxInFlight) => new(Registrations, maxResidentBytes, maxInFlight);
}
