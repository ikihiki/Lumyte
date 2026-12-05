using System.Numerics;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>An immutable, bounded catalog of already shaped horizontal point labels.</summary>
public sealed class MapLabelStyle
{
    private readonly Dictionary<string, TextLayout2D> _layouts;
    private readonly Dictionary<string, long> _charges;

    /// <summary>Initializes a new instance of the <see cref="MapLabelStyle"/> class.</summary>
    /// <param name="layouts">Exact ordinal strings mapped to CPU text snapshots. Shape these outside Record.</param>
    /// <param name="attributeName">String feature attribute to display.</param>
    /// <param name="offset">Logical-pixel offset from the point to the layout origin.</param>
    /// <param name="maxLayouts">Catalog entry limit, checked before copying.</param>
    public MapLabelStyle(IReadOnlyDictionary<string, TextLayout2D> layouts, string attributeName = "name", Vector2 offset = default, int maxLayouts = 4096)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeName);
        if (maxLayouts <= 0 || layouts.Count > maxLayouts)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLayouts));
        }

        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        _layouts = new(StringComparer.Ordinal);
        _charges = new(StringComparer.Ordinal);
        foreach ((string text, TextLayout2D layout) in layouts)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(text);
            ArgumentNullException.ThrowIfNull(layout);
            if (text != layout.Text || _layouts.Count >= maxLayouts)
            {
                throw new ArgumentException("Catalog keys must match layout text within the entry limit.", nameof(layouts));
            }

            long charge = 1024;
            foreach (TextDrawing2D drawing in layout.Drawings)
            {
                if (drawing is not TextGeometry2D geometry)
                {
                    throw new ArgumentException("Initial map labels require vector outline snapshots.", nameof(layouts));
                }

                charge = checked(charge + 1024 + (192L * geometry.Path.Segments.Count));
            }

            _layouts.Add(text, layout);
            _charges.Add(text, charge);
        }

        AttributeName = attributeName;
        Offset = offset;
    }

    /// <summary>Gets the exact string attribute name.</summary>
    public string AttributeName { get; }

    /// <summary>Gets the logical-pixel offset from the anchor to the layout origin.</summary>
    public Vector2 Offset { get; }

    internal bool TryGet(MapTileFeature feature, out TextLayout2D? layout, out long charge)
    {
        foreach (MapTileAttribute attribute in feature.Attributes)
        {
            if (attribute.Name == AttributeName && attribute.Value is string text && _layouts.TryGetValue(text, out layout))
            {
                charge = _charges[text];
                return true;
            }
        }

        layout = null;
        charge = 0;
        return false;
    }
}
