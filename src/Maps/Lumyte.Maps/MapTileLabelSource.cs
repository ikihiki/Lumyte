using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Shapes a bounded set of names independently for each drawing tile.</summary>
/// <remarks>Share the source between placement passes to shape each name once per source layer and tile.
/// The callback runs on the preparation worker and must support all callers sharing the style.</remarks>
public sealed class MapTileLabelSource
{
    private readonly Func<string, string, TextLayout2D> _shape;
    private readonly int _maxNameLength;

    /// <summary>Initializes a new instance of the <see cref="MapTileLabelSource"/> class.</summary>
    /// <param name="shape">Returns a layout for an exact source layer and attribute value.</param>
    /// <param name="attributeName">String attribute containing the name.</param>
    /// <param name="maxNames">Maximum number of distinct layer and name pairs in one tile.</param>
    /// <param name="maxNameLength">Maximum length of a single-line name in UTF-16 code units.</param>
    public MapTileLabelSource(Func<string, string, TextLayout2D> shape, string attributeName = "name", int maxNames = 4096, int maxNameLength = 64)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxNames);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxNameLength);
        _shape = shape;
        AttributeName = attributeName;
        MaxNames = maxNames;
        _maxNameLength = maxNameLength;
    }

    internal string AttributeName { get; }

    internal int MaxNames { get; }

    internal void Prepare(MapTileContent tile, MapStyleLayer[] layers, CancellationToken cancellationToken)
    {
        var catalogs = new Dictionary<string, Dictionary<string, (TextLayout2D Layout, long GeometryBytes)>>(StringComparer.Ordinal);
        foreach (MapStyleLayer layer in layers)
        {
            if (layer.Label?.TileSource == this && !catalogs.ContainsKey(layer.SourceLayer))
            {
                catalogs.Add(layer.SourceLayer, new(StringComparer.Ordinal));
            }
        }

        int remaining = MaxNames;
        foreach (MapTileLayer layer in tile.Layers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (remaining == 0)
            {
                break;
            }

            if (!catalogs.TryGetValue(layer.Name, out Dictionary<string, (TextLayout2D Layout, long GeometryBytes)>? names))
            {
                continue;
            }

            foreach (MapTileFeature feature in layer.Features)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? name = null;
                foreach (MapTileAttribute attribute in feature.Attributes)
                {
                    if (attribute.Name == AttributeName)
                    {
                        name = attribute.Value as string;
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(name) || name.Length > _maxNameLength || name.Contains('\n') || names.ContainsKey(name))
                {
                    continue;
                }

                TextLayout2D layout = _shape(layer.Name, name);
                ArgumentNullException.ThrowIfNull(layout);
                if (name != layout.Text)
                {
                    throw new ArgumentException("Catalog keys must match layout text.", nameof(tile));
                }

                names.Add(name, (layout, MapLabelStyle.GeometryBytes(layout)));
                if (--remaining == 0)
                {
                    break;
                }
            }
        }

        for (int index = 0; index < layers.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MapStyleLayer layer = layers[index];
            if (layer.Label is { } label && label.TileSource == this)
            {
                var prepared = new MapLabelStyle(label, catalogs[layer.SourceLayer]);
                layers[index] = MapStyleLayer.Labels(layer.SourceLayer, prepared, layer.Rule);
            }
        }
    }
}
