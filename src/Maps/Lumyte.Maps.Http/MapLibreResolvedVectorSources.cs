using System.Collections.ObjectModel;

namespace Lumyte.Maps.Http;

/// <summary>Finite immutable vector metadata preparation with explicit residency charge and no transport ownership.</summary>
public sealed class MapLibreResolvedVectorSources
{
    private MapLibreResolvedVectorSources(string[] ids, Dictionary<string, MapLibreTileJson> manifests, long bytes)
    {
        SourceIds = Array.AsReadOnly(ids);
        Manifests = new ReadOnlyDictionary<string, MapLibreTileJson>(manifests);
        RetainedMetadataBytes = bytes;
    }

    /// <summary>Gets copied selected ids in preparation order, independent of document/dictionary order.</summary>
    public IReadOnlyList<string> SourceIds { get; }

    /// <summary>Gets prepared scoped metadata; aliases of one remote URL share the same immutable manifest.</summary>
    public IReadOnlyDictionary<string, MapLibreTileJson> Manifests { get; }

    /// <summary>Gets conservative managed result metadata charge, counting each manifest object once.</summary>
    public long RetainedMetadataBytes { get; }

    /// <summary>Prevalidates all selected identities and URI scopes before fetching sequentially with finite admission.</summary>
    /// <param name="document">Copied style metadata; no style or tile acquisition occurs implicitly.</param>
    /// <param name="loader">Borrowed manifest loader whose deadline/admission/stop policy remains authoritative.</param>
    /// <param name="sourceIds">One to16 unique bounded vector source identities.</param>
    /// <param name="maxRetainedMetadataBytes">Positive returned metadata limit, separate from parser/transport working memory.</param>
    /// <param name="cancellationToken">Caller stop signal through final immutable publication.</param>
    /// <returns>All selected manifests or an exception; no partial result, retained global cache or owned loader.</returns>
    public static async Task<MapLibreResolvedVectorSources> ResolveAsync(MapLibreStyleDocument document, HttpTileJsonLoader loader, IEnumerable<string> sourceIds, long maxRetainedMetadataBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(loader);
        ArgumentNullException.ThrowIfNull(sourceIds);
        cancellationToken.ThrowIfCancellationRequested();
        if (maxRetainedMetadataBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetainedMetadataBytes));
        }

        var ids = new List<string>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 2048;
        foreach (string id in sourceIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            if (ids.Count >= 16 || id.Length > 256 || !names.Add(id))
            {
                throw new ArgumentException("Vector source selection must contain at most16 unique bounded identities.");
            }

            bytes = checked(bytes + 512 + (4L * id.Length));
            if (bytes > maxRetainedMetadataBytes)
            {
                throw new InvalidOperationException("Selected vector metadata residency budget exceeded.");
            }

            ids.Add(id);
        }

        if (ids.Count == 0)
        {
            throw new ArgumentException("At least one vector source must be selected.");
        }

        var selected = new List<MapLibreVectorSource>();
        var charged = new HashSet<MapLibreTileJson>(ReferenceEqualityComparer.Instance);
        foreach (string id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MapLibreVectorSource source = document.SelectVectorSource(id);
            if (source.ManifestUri is { } uri)
            {
                loader.ValidateManifestUri(uri);
            }
            else
            {
                document.ValidateResolvedManifest(source.InlineManifest!);
                Charge(source.InlineManifest!);
            }

            selected.Add(source);
        }

        var remote = new Dictionary<Uri, MapLibreTileJson>();
        var result = new Dictionary<string, MapLibreTileJson>(StringComparer.Ordinal);
        foreach (MapLibreVectorSource source in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MapLibreTileJson manifest;
            if (source.InlineManifest is { } inline)
            {
                manifest = inline;
            }
            else if (!remote.TryGetValue(source.ManifestUri!, out manifest!))
            {
                manifest = await source.ResolveAsync(loader, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                document.ValidateResolvedManifest(manifest);
                Charge(manifest);
                remote.Add(source.ManifestUri!, manifest);
            }

            result.Add(source.Id, manifest);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(ids.ToArray(), result, bytes);

        void Charge(MapLibreTileJson manifest)
        {
            if (charged.Add(manifest))
            {
                bytes = checked(bytes + manifest.RetainedMetadataBytes);
                if (bytes > maxRetainedMetadataBytes)
                {
                    throw new InvalidOperationException("Resolved vector metadata residency budget exceeded.");
                }
            }
        }
    }

    /// <summary>Prepares finite leaf routes and optional overzoom ancestors without acquiring tiles.</summary>
    /// <param name="bindings">Exact selected source ids mapped to distinct explicit application identities/profiles.</param>
    /// <param name="candidates">At most256 examined root identities, copied and normalized.</param>
    /// <param name="maxOverzoom">Explicit ancestor projection allowance, from0 to8.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>Immutable registrations ready for an explicitly budgeted composite graph and source owner.</returns>
    public MapLibrePreparedVectorSources Prepare(IReadOnlyDictionary<string, MapLibreVectorSourceBinding> bindings, IEnumerable<MapTileId> candidates, int maxOverzoom = 0, CancellationToken cancellationToken = default)
        => MapLibrePreparedVectorSources.Create(this, bindings, candidates, maxOverzoom, cancellationToken);
}
