using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>Immutable schema-bound painter order.</summary>
public sealed class MapStyle
{
    private readonly MapTileLabelSource[] _tileLabelSources;

    /// <summary>Initializes a new instance of the <see cref="MapStyle"/> class.</summary>
    /// <param name="schemaId">Exact schema identifier.</param>
    /// <param name="version">Immutable style version.</param>
    /// <param name="background">Background paint.</param>
    /// <param name="layers">Ordered paint layers.</param>
    public MapStyle(string schemaId, string version, SRgba<float> background, IReadOnlyList<MapStyleLayer> layers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(layers);
        _ = PaintGraph2D.Solid(background);
        MapStyleLayer[] snapshot = layers.ToArray();
        if (snapshot.Any(layer => layer is null))
        {
            throw new ArgumentException("Layers cannot contain null.", nameof(layers));
        }

        SchemaId = schemaId;
        Version = version;
        Background = background;
        Layers = Array.AsReadOnly(snapshot);
        _tileLabelSources = snapshot.Select(layer => layer.Label?.TileSource).OfType<MapTileLabelSource>().Distinct().ToArray();
    }

    private MapStyle(MapStyle template, MapStyleLayer[] prepared)
    {
        SchemaId = template.SchemaId;
        Version = template.Version;
        Background = template.Background;
        Layers = Array.AsReadOnly(prepared);
        _tileLabelSources = [];
    }

    /// <summary>Gets the schema.</summary>
    public string SchemaId { get; }

    /// <summary>Gets the immutable version.</summary>
    public string Version { get; }

    /// <summary>Gets the background.</summary>
    public SRgba<float> Background { get; }

    /// <summary>Gets painter order, including separate road casing and interior passes.</summary>
    public IReadOnlyList<MapStyleLayer> Layers { get; }

    internal MapStyle PrepareTile(MapTileContent tile, CancellationToken cancellationToken)
    {
        if (_tileLabelSources.Length == 0)
        {
            return this;
        }

        MapStyleLayer[] layers = Layers.ToArray();
        foreach (MapTileLabelSource source in _tileLabelSources)
        {
            source.Prepare(tile, layers, cancellationToken);
        }

        return new(this, layers);
    }
}
