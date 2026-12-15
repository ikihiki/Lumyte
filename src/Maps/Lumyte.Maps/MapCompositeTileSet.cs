using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lumyte.Resources;

namespace Lumyte.Maps;

/// <summary>Finite source dependency graph with optional bounded ancestor projection for one map session.</summary>
public sealed class MapCompositeTileSet : MapTileSet
{
    private readonly Dictionary<MapTileId, ResourceKey<MapTileContent>> _keys;
    private readonly Dictionary<ResourceAddress, Dependency[]> _dependencies;

    private MapCompositeTileSet(string id, string version, string schema, int minimum, int maximum, string attribution, MapTileLoadProfile profile, MapLibreSourceComposition composition, Dictionary<MapTileId, ResourceKey<MapTileContent>> keys, Dictionary<ResourceAddress, Dependency[]> dependencies)
        : base(id, version, schema, minimum, maximum, attribution, profile)
    {
        Composition = composition;
        _keys = keys;
        _dependencies = dependencies;
        TileIds = Array.AsReadOnly(keys.Keys.ToArray());
    }

    /// <summary>Gets copied explicit composite session demand.</summary>
    public IReadOnlyList<MapTileId> TileIds { get; }

    /// <summary>Gets matching source namespaces for style preparation.</summary>
    public MapLibreSourceComposition Composition { get; }

    /// <summary>Prepares a bounded all-required same-XYZ dependency graph without acquiring resources.</summary>
    /// <param name="id">Composite dataset identity, at most256 characters.</param>
    /// <param name="version">Application version, at most256 characters.</param>
    /// <param name="schema">Composite schema identity.</param>
    /// <param name="sources">One to16 named source tile sets with explicit zoom and geographic coverage.</param>
    /// <param name="candidates">At most256 composite identities; each must be registered by every covering source.</param>
    /// <param name="profile">Aggregate source limits plus8Mi wrapper/64Ki scratch and optional per-source projection allowances.</param>
    /// <param name="attribution">Application-composed attribution for all sources.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <param name="maxOverzoom">Optional maximum ancestor projection depth, from0 to8; default disables it.</param>
    /// <returns>An immutable finite composite tile set.</returns>
    public static MapCompositeTileSet Create(string id, string version, string schema, IReadOnlyDictionary<string, MapTileSet> sources, IEnumerable<MapTileId> candidates, MapTileLoadProfile profile, string attribution, CancellationToken cancellationToken = default, int maxOverzoom = 0)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        cancellationToken.ThrowIfCancellationRequested();
        if (maxOverzoom is < 0 or > 8 || sources.Count is < 1 or > 16 || id.Length > 256 || version.Length > 256)
        {
            throw new ArgumentException("Composite source metadata capacity exceeded.");
        }

        KeyValuePair<string, MapTileSet>[] copied = sources.ToArray();
        var composition = new MapLibreSourceComposition(copied.Select(pair => pair.Key));
        int minimum = 22;
        int maximum = 0;
        long decoded = 8 * 1024 * 1024;
        long peak = decoded + 65536;
        long features = 0;
        long vertices = 0;
        var identity = new StringBuilder(version);
        identity.Append("|overzoom:").Append(maxOverzoom.ToString(CultureInfo.InvariantCulture));
        foreach ((string name, MapTileSet source) in copied)
        {
            ArgumentNullException.ThrowIfNull(source);
            if (source.Id.Length > 256 || source.ContentVersion.Length > 256 || source.SchemaId.Length > 256)
            {
                throw new ArgumentException("Source identity capacity exceeded.");
            }

            minimum = Math.Min(minimum, source.MinZoom);
            maximum = Math.Max(maximum, Math.Min(22, source.MaxZoom + maxOverzoom));
            decoded = checked(decoded + source.LoadProfile.MaxDecodedBytes);
            peak = checked(peak + source.LoadProfile.MaxReservationBytesPerTile);
            if (maxOverzoom > 0)
            {
                long projection = ProjectionAllowance(source.LoadProfile);
                decoded = checked(decoded + projection);
                peak = checked(peak + projection + 4096);
            }

            features += source.LoadProfile.MaxFeatures;
            vertices += source.LoadProfile.MaxVertices;
            identity.Append('|').Append(name.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(name)
                .Append('|').Append(source.Id.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(source.Id)
                .Append('|').Append(source.ContentVersion.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(source.ContentVersion)
                .Append('|').Append(source.SchemaId.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(source.SchemaId)
                .Append('|').Append(source.LoadProfile.Fingerprint)
                .Append('|').Append(source.MinZoom.ToString(CultureInfo.InvariantCulture)).Append(':').Append(source.MaxZoom.ToString(CultureInfo.InvariantCulture));
        }

        if (minimum > maximum || decoded > profile.MaxDecodedBytes || peak > profile.MaxReservationBytesPerTile || features > profile.MaxFeatures || vertices > profile.MaxVertices)
        {
            throw new ArgumentException("Composite zoom range or aggregate source reservation is invalid.");
        }

        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));
        var keys = new Dictionary<MapTileId, ResourceKey<MapTileContent>>();
        var dependencies = new Dictionary<ResourceAddress, Dependency[]>();
        foreach (MapTileId candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (keys.Count >= 256)
            {
                throw new ArgumentException("Composite tile capacity exceeded.");
            }

            MapTileId tile = candidate.Normalize();
            if (tile.Zoom < minimum || tile.Zoom > maximum)
            {
                throw new ArgumentOutOfRangeException(nameof(candidates));
            }

            Dependency[] required = copied.Select(pair => PrepareDependency(pair.Value, tile, maxOverzoom)).ToArray();
            string routes = string.Concat(required.Select(value => value.Key is { } key
                ? string.Create(CultureInfo.InvariantCulture, $"{key.Address.Id.Value!.Length}:{key.Address.Id.Value}{key.Address.Subresource.Length}:{key.Address.Subresource}{key.Address.Variant.Length}:{key.Address.Variant}")
                : "-"));
            string routeFingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(routes)));
            string path = string.Create(CultureInfo.InvariantCulture, $"map-composite/{Uri.EscapeDataString(id)}/{fingerprint}/{routeFingerprint}/{tile.Zoom}/{tile.X}/{tile.Y}");
            var key = new ResourceKey<MapTileContent>(path, variant: profile.Fingerprint);
            keys.Add(tile, key);
            dependencies.Add(key.Address, required);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(id, fingerprint, schema, minimum, maximum, attribution, profile, composition, keys, dependencies);
    }

    /// <inheritdoc />
    public override ResourceKey<MapTileContent> GetKey(MapTileId id)
        => _keys.TryGetValue(id.Normalize(), out ResourceKey<MapTileContent> key) ? key : throw new FileNotFoundException("Composite tile is not registered.");

    /// <summary>Wraps the existing leaf decoder in one manager stage with tracked composite dependencies.</summary>
    /// <param name="leafStage">Borrowed source decoder covering all constituent keys.</param>
    /// <returns>A stage dispatching composite and leaf keys without network work inside Record.</returns>
    public IResourceSourceStage<MapTileContent> CreateStage(IResourceSourceStage<MapTileContent> leafStage)
    {
        ArgumentNullException.ThrowIfNull(leafStage);
        return new CompositeStage(this, leafStage);
    }

    private static long ProjectionAllowance(MapTileLoadProfile profile)
        => checked(1024L + (4096L * 128) + (profile.MaxFeatures * 256L) + (profile.MaxVertices * 136L));

    private static Dependency PrepareDependency(MapTileSet source, MapTileId target, int maximum)
    {
        int delta = Math.Max(0, target.Zoom - source.MaxZoom);
        MapTileId ancestor = delta <= maximum ? new(target.Zoom - delta, target.X >> delta, target.Y >> delta) : target;
        if (delta > maximum || !source.CoversTile(ancestor))
        {
            return new(null, ancestor, target, null);
        }

        MapTileLoadProfile? projection = null;
        if (delta > 0)
        {
            long extra = ProjectionAllowance(source.LoadProfile);
            projection = new("composite-projection", maxDecodedBytes: checked((int)(source.LoadProfile.MaxDecodedBytes + extra)), maxFeatures: source.LoadProfile.MaxFeatures, maxVertices: source.LoadProfile.MaxVertices, maxReservationBytesPerTile: checked(source.LoadProfile.MaxReservationBytesPerTile + extra + 4096));
        }

        return new(source.GetKey(ancestor), ancestor, target, projection);
    }

    private readonly record struct Dependency(ResourceKey<MapTileContent>? Key, MapTileId Source, MapTileId Target, MapTileLoadProfile? ProjectionProfile);

    private sealed class CompositeStage(MapCompositeTileSet owner, IResourceSourceStage<MapTileContent> leaf) : IResourceSourceStage<MapTileContent>
    {
        public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (!owner._dependencies.TryGetValue(context.Address, out Dependency[]? keys))
            {
                MapTileContent decoded = await leaf.BuildAsync(context, cancellationToken);
                context.RegisterCleanup(() => leaf.ReleaseAsync(decoded), ResourceDependencyLifetime.Resident);
                return decoded;
            }

            var prepared = new Dictionary<string, MapTileContent>(StringComparer.Ordinal);
            for (int i = 0; i < keys.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Dependency dependency = keys[i];
                MapTileContent content = dependency.Key is { } key
                    ? await context.RequireAsync(key, ResourceDependencyLifetime.Resident, cancellationToken)
                    : new([], "outside-source-coverage", 0, 0);
                if (dependency.Key is not null && dependency.Source != dependency.Target)
                {
                    content = MapTileOverzoom.Project(content, dependency.Source, dependency.Target, dependency.ProjectionProfile!, cancellationToken);
                }

                prepared.Add(owner.Composition.SourceIds[i], content);
            }

            return owner.Composition.ComposeTile(prepared, owner.LoadProfile.MaxDecodedBytes, owner.LoadProfile.MaxReservationBytesPerTile, cancellationToken);
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
