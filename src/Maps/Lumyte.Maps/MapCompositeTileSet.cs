using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lumyte.Resources;

namespace Lumyte.Maps;

/// <summary>Finite same-zoom source dependency graph feeding one existing map session.</summary>
public sealed class MapCompositeTileSet : MapTileSet
{
    private readonly Dictionary<MapTileId, ResourceKey<MapTileContent>> _keys;
    private readonly Dictionary<ResourceAddress, ResourceKey<MapTileContent>?[]> _dependencies;

    private MapCompositeTileSet(string id, string version, string schema, int minimum, int maximum, string attribution, MapTileLoadProfile profile, MapLibreSourceComposition composition, Dictionary<MapTileId, ResourceKey<MapTileContent>> keys, Dictionary<ResourceAddress, ResourceKey<MapTileContent>?[]> dependencies)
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
    /// <param name="profile">Aggregate limits including all source profiles plus8Mi wrapper and64Ki scratch allowances.</param>
    /// <param name="attribution">Application-composed attribution for all sources.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>An immutable finite composite tile set.</returns>
    public static MapCompositeTileSet Create(string id, string version, string schema, IReadOnlyDictionary<string, MapTileSet> sources, IEnumerable<MapTileId> candidates, MapTileLoadProfile profile, string attribution, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        cancellationToken.ThrowIfCancellationRequested();
        if (sources.Count is < 1 or > 16 || id.Length > 256 || version.Length > 256)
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
        foreach ((string name, MapTileSet source) in copied)
        {
            ArgumentNullException.ThrowIfNull(source);
            if (source.Id.Length > 256 || source.ContentVersion.Length > 256 || source.SchemaId.Length > 256)
            {
                throw new ArgumentException("Source identity capacity exceeded.");
            }

            minimum = Math.Min(minimum, source.MinZoom);
            maximum = Math.Max(maximum, source.MaxZoom);
            decoded = checked(decoded + source.LoadProfile.MaxDecodedBytes);
            peak = checked(peak + source.LoadProfile.MaxReservationBytesPerTile);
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
        var dependencies = new Dictionary<ResourceAddress, ResourceKey<MapTileContent>?[]>();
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

            ResourceKey<MapTileContent>?[] required = copied.Select(pair => pair.Value.CoversTile(tile) ? (ResourceKey<MapTileContent>?)pair.Value.GetKey(tile) : null).ToArray();
            string routes = string.Concat(required.Select(value => value is { } key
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

    private sealed class CompositeStage(MapCompositeTileSet owner, IResourceSourceStage<MapTileContent> leaf) : IResourceSourceStage<MapTileContent>
    {
        public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (!owner._dependencies.TryGetValue(context.Address, out ResourceKey<MapTileContent>?[]? keys))
            {
                MapTileContent decoded = await leaf.BuildAsync(context, cancellationToken);
                context.RegisterCleanup(() => leaf.ReleaseAsync(decoded), ResourceDependencyLifetime.Resident);
                return decoded;
            }

            var prepared = new Dictionary<string, MapTileContent>(StringComparer.Ordinal);
            for (int i = 0; i < keys.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MapTileContent content = keys[i] is { } key
                    ? await context.RequireAsync(key, ResourceDependencyLifetime.Resident, cancellationToken)
                    : new([], "outside-source-coverage", 0, 0);
                prepared.Add(owner.Composition.SourceIds[i], content);
            }

            return owner.Composition.ComposeTile(prepared, owner.LoadProfile.MaxDecodedBytes, owner.LoadProfile.MaxReservationBytesPerTile, cancellationToken);
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
