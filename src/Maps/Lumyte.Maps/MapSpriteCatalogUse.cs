using System.Collections.ObjectModel;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Maps;

/// <summary>Bounded namespaced sprite catalog pinning each distinct adopted atlas once for one submission.</summary>
public sealed class MapSpriteCatalogUse : IDisposable
{
    private readonly MapSpriteAtlasUse[] _uses;
    private readonly IReadOnlyDictionary<string, MapPreparedSprite> _sprites;
    private readonly object _sync = new();
    private IGraphicsSubmission? _submission;
    private int _retiredUses;
    private bool _retiring;
    private bool _retired;

    private MapSpriteCatalogUse(MapSpriteAtlasUse[] uses, Dictionary<string, MapPreparedSprite> sprites)
    {
        _uses = uses;
        _sprites = new ReadOnlyDictionary<string, MapPreparedSprite>(sprites);
    }

    /// <summary>Gets immutable borrowed image names only while the catalog use is live.</summary>
    public IReadOnlyDictionary<string, MapPreparedSprite> Sprites
    {
        get
        {
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_retiring || _retired, this);
                return _sprites;
            }
        }
    }

    /// <summary>Acquires all atlas uses atomically before recording, rolling back unsubmitted uses on failure.</summary>
    /// <param name="atlases">One to16 ordinal namespace/owner pairs; default names are unprefixed, others use id:name.</param>
    /// <param name="maxEntries">Aggregate flattened image count, at most4096.</param>
    /// <param name="maxMetadataBytes">Conservative flattened-name/descriptor-reference capacity, excluding borrowed GPU storage.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>A catalog for one consuming submission; original owners remain independently owned.</returns>
    public static MapSpriteCatalogUse Acquire(IReadOnlyDictionary<string, MapSpriteAtlasOwner> atlases, int maxEntries = 4096, long maxMetadataBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
        => AcquireCore(atlases, false, maxEntries, maxMetadataBytes, cancellationToken);

    /// <summary>Pins physical color/SDF partitions while preserving their original unqualified sprite names.</summary>
    /// <param name="atlases">One to16 separately owned homogeneous atlas partitions.</param>
    /// <param name="maxEntries">Aggregate image capacity, at most4096; duplicate names reject atomically.</param>
    /// <param name="maxMetadataBytes">Flattened catalog metadata charge cap.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>One submission use across all partitions; original owners remain caller-owned.</returns>
    public static MapSpriteCatalogUse AcquireUnqualified(IReadOnlyList<MapSpriteAtlasOwner> atlases, int maxEntries = 4096, long maxMetadataBytes = 8 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(atlases);
        if (atlases.Count is < 1 or > 16)
        {
            throw new ArgumentException("Sprite partition count is invalid.", nameof(atlases));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return AcquireCore(atlases.Select(owner => new KeyValuePair<string, MapSpriteAtlasOwner>("default", owner)).ToArray(), true, maxEntries, maxMetadataBytes, cancellationToken);
    }

    /// <summary>Attaches the same consuming submission to all member uses; keep the handle until retirement.</summary>
    /// <param name="submission">One live submission using this catalog.</param>
    public void AttachSubmission(IGraphicsSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_retiring || _retired, this);
            if (_submission is not null || submission.Status == SubmissionStatus.Disposed)
            {
                throw new InvalidOperationException("Sprite catalog requires one live submission.");
            }

            _submission = submission;
            foreach (MapSpriteAtlasUse use in _uses)
            {
                use.AttachSubmission(submission);
            }
        }
    }

    /// <summary>Retires unsubmitted or confirmed-completed catalog use, never dropping pending member atlases.</summary>
    public void Retire()
    {
        lock (_sync)
        {
            if (_retired)
            {
                return;
            }

            if (_submission is { Status: not SubmissionStatus.Completed })
            {
                throw new InvalidOperationException("Catalog submission completion is unconfirmed.");
            }

            _retiring = true;
            while (_retiredUses < _uses.Length)
            {
                _uses[_retiredUses].Retire();
                _retiredUses++;
            }

            _retired = true;
        }
    }

    /// <summary>Retires this catalog; pending/failed/unconfirmed submission uses remain pinned.</summary>
    public void Dispose() => Retire();

    private static MapSpriteCatalogUse AcquireCore(IReadOnlyCollection<KeyValuePair<string, MapSpriteAtlasOwner>> atlases, bool repeatedNamespace, int maxEntries, long maxMetadataBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(atlases);
        cancellationToken.ThrowIfCancellationRequested();
        if (atlases.Count is < 1 or > 16 || maxEntries is < 1 or > 4096 || maxMetadataBytes < 512)
        {
            throw new ArgumentException("Sprite catalog namespace/entry/metadata capacity is invalid.");
        }

        var uses = new Dictionary<MapSpriteAtlasOwner, MapSpriteAtlasUse>(ReferenceEqualityComparer.Instance);
        var namespaces = new HashSet<string>(StringComparer.Ordinal);
        var sprites = new Dictionary<string, MapPreparedSprite>(StringComparer.Ordinal);
        long charge = 512;
        try
        {
            foreach ((string id, MapSpriteAtlasOwner owner) in atlases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentException.ThrowIfNullOrWhiteSpace(id);
                ArgumentNullException.ThrowIfNull(owner);
                if (id.Length > 256 || namespaces.Count >= 16 || (!namespaces.Add(id) && !repeatedNamespace))
                {
                    throw new ArgumentException("Duplicate or excessive sprite namespace.");
                }

                if (!uses.TryGetValue(owner, out MapSpriteAtlasUse? use))
                {
                    use = owner.BeginUse();
                    uses.Add(owner, use);
                }

                foreach ((string name, MapPreparedSprite sprite) in use.Sprites)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string qualified = id == "default" ? name : id + ":" + name;
                    charge = checked(charge + 1024 + (2L * qualified.Length));
                    if (qualified.Length > 513 || sprites.Count >= maxEntries || charge > maxMetadataBytes)
                    {
                        throw new InvalidOperationException("Flattened sprite catalog capacity exceeded.");
                    }

                    if (!sprites.TryAdd(qualified, sprite))
                    {
                        throw new ArgumentException("Duplicate qualified sprite image identity.");
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new(uses.Values.ToArray(), sprites);
        }
        catch
        {
            foreach (MapSpriteAtlasUse use in uses.Values)
            {
                use.Retire();
            }

            throw;
        }
    }
}
