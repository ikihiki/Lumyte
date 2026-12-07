using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>An immutable, bounded catalog of shaped point, line and area labels.</summary>
public sealed class MapLabelStyle
{
    private readonly Dictionary<string, TextLayout2D> _layouts;
    private readonly Dictionary<string, long> _charges;
    private readonly HashSet<TextLayout2D> _layoutIdentities = new(ReferenceEqualityComparer.Instance);
    private TextLayout2D? _symbol;
    private long _symbolCharge;
    private double _visibilityMargin;

    /// <summary>Initializes a new instance of the <see cref="MapLabelStyle"/> class.</summary>
    /// <param name="layouts">Exact ordinal strings mapped to CPU text snapshots. Shape these outside Record.</param>
    /// <param name="attributeName">String feature attribute to display.</param>
    /// <param name="offset">Logical-pixel offset from the point to the layout origin.</param>
    /// <param name="maxLayouts">Catalog entry limit, checked before copying.</param>
    /// <param name="placement">Point, line or polygon anchor strategy.</param>
    /// <param name="avoidCollisions">Whether earlier accepted symbols/labels block this pass.</param>
    /// <param name="collisionPadding">Nonnegative logical-pixel padding around ink and halo.</param>
    /// <param name="haloWidth">Nonnegative outline stroke width; zero disables halos.</param>
    /// <param name="haloColor">Halo color, default white.</param>
    /// <param name="repeatDistance">Line label spacing in logical pixels; zero places one centered label.</param>
    /// <param name="keepUpright">Normalize line text direction; false preserves directional symbol orientation.</param>
    public MapLabelStyle(IReadOnlyDictionary<string, TextLayout2D> layouts, string attributeName = "name", Vector2 offset = default, int maxLayouts = 4096, MapLabelPlacement placement = MapLabelPlacement.Point, bool avoidCollisions = false, float collisionPadding = 2, float haloWidth = 0, SRgba<float>? haloColor = null, float repeatDistance = 0, bool keepUpright = true)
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

        if (!Enum.IsDefined(placement) || !float.IsFinite(collisionPadding) || collisionPadding < 0 || !float.IsFinite(haloWidth) || haloWidth < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(placement));
        }

        if (!float.IsFinite(repeatDistance) || repeatDistance < 0 || (repeatDistance > 0 && placement is not MapLabelPlacement.LineCenter and not MapLabelPlacement.AlongLine))
        {
            throw new ArgumentOutOfRangeException(nameof(repeatDistance));
        }

        KeepUpright = keepUpright;
        RepeatDistance = repeatDistance;
        Placement = placement;
        AvoidCollisions = avoidCollisions;
        CollisionPadding = collisionPadding;
        HaloWidth = haloWidth;
        HaloColor = haloColor ?? new SRgba<float>(1, 1, 1, 1);
        _ = PaintGraph2D.Solid(HaloColor);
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

            if (placement == MapLabelPlacement.AlongLine && layout.LineCount > 1)
            {
                throw new ArgumentException("Line-following labels require a single shaped line.", nameof(layouts));
            }

            _visibilityMargin = Math.Max(_visibilityMargin, MeasureVisibilityMargin(layout, offset, haloWidth, collisionPadding));
            long charge = Charge(layout, haloWidth);
            _layouts.Add(text, layout);
            _layoutIdentities.Add(layout);
            _charges.Add(text, charge);
        }

        AttributeName = attributeName;
        Offset = offset;
    }

    /// <summary>Gets the exact string attribute name.</summary>
    public string AttributeName { get; }

    /// <summary>Gets the logical-pixel offset from the anchor to the layout origin.</summary>
    public Vector2 Offset { get; }

    /// <summary>Gets the anchor strategy.</summary>
    public MapLabelPlacement Placement { get; }

    /// <summary>Gets a value indicating whether earlier accepted labels block this pass.</summary>
    public bool AvoidCollisions { get; }

    /// <summary>Gets the nonnegative logical-pixel collision margin.</summary>
    public float CollisionPadding { get; }

    /// <summary>Gets the outline stroke width, or zero to disable halos.</summary>
    public float HaloWidth { get; }

    /// <summary>Gets the halo color.</summary>
    public SRgba<float> HaloColor { get; }

    /// <summary>Gets the line label spacing, or zero for one centered label.</summary>
    public float RepeatDistance { get; }

    /// <summary>Gets a value indicating whether line text is kept upright instead of following source direction.</summary>
    public bool KeepUpright { get; }

    internal double VisibilityMargin => _visibilityMargin;

    internal static MapLabelStyle ForSymbol(TextLayout2D symbol, Vector2 offset, bool avoidCollisions)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        var style = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), offset: offset, avoidCollisions: avoidCollisions);
        style._symbolCharge = Charge(symbol, 0);
        style._symbol = symbol;
        style._visibilityMargin = MeasureVisibilityMargin(symbol, offset, 0, style.CollisionPadding);
        return style;
    }

    internal bool ContainsLayout(TextLayout2D layout) => ReferenceEquals(_symbol, layout) || _layoutIdentities.Contains(layout);

    internal bool TryGet(MapTileFeature feature, out TextLayout2D? layout, out long charge)
    {
        if (_symbol is not null)
        {
            layout = _symbol;
            charge = _symbolCharge;
            return true;
        }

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

    private static double MeasureVisibilityMargin(TextLayout2D layout, Vector2 offset, float haloWidth, float padding)
    {
        Rect2D bounds = layout.Bounds;
        double x = Math.Max(Math.Abs((double)bounds.X), Math.Abs((double)bounds.X + bounds.Width));
        double y = Math.Max(Math.Abs((double)bounds.Y), Math.Abs((double)bounds.Y + bounds.Height));

        // Curved glyphs can extend beyond a centered layout's corner radius along an arc.
        double radius = Math.Max(Math.Sqrt((x * x) + (y * y)), (double)bounds.Width + bounds.Height);
        return radius + Math.Sqrt(((double)offset.X * offset.X) + ((double)offset.Y * offset.Y)) + ((double)haloWidth / 2) + padding;
    }

    private static long Charge(TextLayout2D layout, float haloWidth)
    {
        long charge = 2048;
        foreach (TextDrawing2D drawing in layout.Drawings)
        {
            if (drawing is not TextGeometry2D geometry || geometry.Path is null || geometry.Paint is null)
            {
                throw new ArgumentException("Map labels and symbols require vector outline snapshots.", nameof(layout));
            }

            charge = checked(charge + ((1024 + (192L * geometry.Path.Segments.Count)) * (haloWidth > 0 ? 2 : 1)));
        }

        return charge;
    }
}
