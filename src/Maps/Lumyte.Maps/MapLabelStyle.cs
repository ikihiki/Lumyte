using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>An immutable, bounded catalog of shaped point, line and area labels.</summary>
public sealed partial class MapLabelStyle
{
    private static readonly MapTileFeature _translationFeature = new(0, MapGeometryType.Point, [], []);
    private readonly Dictionary<string, TextLayout2D> _layouts;
    private readonly Dictionary<string, long> _charges;
    private Dictionary<string, (TextLayout2D Layout, long Charge)>? _icons;
    private MapStyleExpression? _iconSelector;
    private Vector2 _iconAnchor;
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
    /// <param name="maxAngle">Maximum bend in degrees between prepared glyph outlines, from zero to 180.</param>
    /// <param name="pointScale">Nonnegative finite point or curved-line uniform scale.</param>
    /// <param name="pointRotation">Finite clockwise point-symbol rotation in degrees.</param>
    /// <param name="ignorePlacement">Whether accepted labels leave later collision placement unblocked.</param>
    /// <param name="screenTranslation">Logical-pixel translation after placement, scale and rotation.</param>
    /// <param name="screenTranslationExpression">Optional zoom-only translation pair expression.</param>
    /// <param name="pointRotationExpression">Optional feature/zoom point rotation in degrees.</param>
    /// <param name="pointScaleExpression">Optional feature/zoom point or curved-line scale; halo width remains in logical pixels.</param>
    /// <param name="colorExpression">Optional feature/zoom solid fill override.</param>
    /// <param name="colorOpacity">Opacity multiplied into fill and halo color overrides.</param>
    /// <param name="haloColorExpression">Optional feature/zoom halo color override.</param>
    /// <param name="opacityExpression">Optional feature/zoom opacity multiplier; requires a fill override.</param>
    /// <param name="haloWidthExpression">Optional feature/zoom logical halo stroke width (feature values at most 512), point or curved-line placement.</param>
    public MapLabelStyle(IReadOnlyDictionary<string, TextLayout2D> layouts, string attributeName = "name", Vector2 offset = default, int maxLayouts = 4096, MapLabelPlacement placement = MapLabelPlacement.Point, bool avoidCollisions = false, float collisionPadding = 2, float haloWidth = 0, SRgba<float>? haloColor = null, float repeatDistance = 0, bool keepUpright = true, float maxAngle = 45, float pointScale = 1, float pointRotation = 0, bool ignorePlacement = false, Vector2 screenTranslation = default, MapStyleExpression? screenTranslationExpression = null, MapStyleExpression? pointRotationExpression = null, MapStyleExpression? pointScaleExpression = null, MapStyleExpression? colorExpression = null, float colorOpacity = 1, MapStyleExpression? haloColorExpression = null, MapStyleExpression? opacityExpression = null, MapStyleExpression? haloWidthExpression = null)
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

        if (!float.IsFinite(maxAngle) || maxAngle < 0 || maxAngle > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAngle));
        }

        if (!float.IsFinite(pointScale) || pointScale < 0 || !float.IsFinite(pointRotation)
            || ((placement is not MapLabelPlacement.Point and not MapLabelPlacement.AlongLine && pointScale != 1) || (placement is not MapLabelPlacement.Point and not MapLabelPlacement.AlongLine && pointRotation != 0)))
        {
            throw new ArgumentOutOfRangeException(nameof(pointScale));
        }

        if (!float.IsFinite(screenTranslation.X) || !float.IsFinite(screenTranslation.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(screenTranslation));
        }

        if (screenTranslationExpression is { IsFeatureConstant: false })
        {
            throw new ArgumentException("Symbol translation cannot depend on feature data.", nameof(screenTranslationExpression));
        }

        if (pointRotationExpression is not null && placement is not MapLabelPlacement.Point and not MapLabelPlacement.AlongLine)
        {
            throw new ArgumentException("Rotation expressions require point or curved-line placement.", nameof(pointRotationExpression));
        }

        if (pointScaleExpression is not null && placement is not MapLabelPlacement.Point and not MapLabelPlacement.AlongLine)
        {
            throw new ArgumentException("Scale expressions require point or curved-line placement.", nameof(pointScaleExpression));
        }

        if (!float.IsFinite(colorOpacity) || colorOpacity < 0 || colorOpacity > 1)
        {
            throw new ArgumentException("Fill overrides require bounded opacity.", nameof(colorExpression));
        }

        if (opacityExpression is not null && colorExpression is null)
        {
            throw new ArgumentException("Opacity expressions require a fill override.", nameof(opacityExpression));
        }

        if (haloWidthExpression is not null && placement is not MapLabelPlacement.Point and not MapLabelPlacement.AlongLine)
        {
            throw new ArgumentException("Halo width expressions require point or curved-line placement.", nameof(haloWidthExpression));
        }

        HaloWidthExpression = haloWidthExpression;
        OpacityExpression = opacityExpression;
        HaloColorExpression = haloColorExpression;
        ColorExpression = colorExpression;
        ColorOpacity = colorOpacity;
        PointScaleExpression = pointScaleExpression;
        PointRotationExpression = pointRotationExpression;
        ScreenTranslationExpression = screenTranslationExpression;
        ScreenTranslation = screenTranslation;
        PointScale = pointScale;
        PointRotation = pointRotation % 360;
        MaxAngle = maxAngle;
        KeepUpright = keepUpright;
        RepeatDistance = repeatDistance;
        Placement = placement;
        Overlap = avoidCollisions ? MapSymbolOverlap.Never : MapSymbolOverlap.Always;
        IgnorePlacement = ignorePlacement;
        CollisionPadding = collisionPadding;
        HaloWidth = haloWidth;
        HaloColor = haloColor ?? new SRgba<float>(1, 1, 1, 1);
        _ = PaintGraph2D.Solid(HaloColor);
        Effect = new() { HaloWidth = HaloWidth, HaloColor = HaloColor };
        HaloStroke = haloWidth > 0 ? new() { Width = haloWidth, Join = LineJoin2D.Round } : null;
        _layouts = new(layouts.Count, StringComparer.Ordinal);
        _charges = new(layouts.Count, StringComparer.Ordinal);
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

            _visibilityMargin = Math.Max(_visibilityMargin, MeasureVisibilityMargin(layout, offset, haloWidth, collisionPadding, pointScaleExpression is null ? pointScale : 1));
            long charge = Charge(layout, haloWidthExpression is null ? haloWidth : 1);
            _layouts.Add(text, layout);
            _charges.Add(text, charge);
        }

        AttributeName = attributeName;
        Offset = offset;
    }

    // Each placement pass borrows the same completed, tile-owned name catalog. The template
    // already validated the paint and placement settings. Tile labels never extend demand.
    internal MapLabelStyle(MapLabelStyle template, Dictionary<string, (TextLayout2D Layout, long GeometryBytes)> layouts)
        : this(layouts.ToDictionary(pair => pair.Key, pair => pair.Value.Layout, StringComparer.Ordinal), template.AttributeName, template.Offset, placement: template.Placement, avoidCollisions: template.AvoidCollisions, collisionPadding: template.CollisionPadding, haloWidth: template.HaloWidth, haloColor: template.HaloColor, repeatDistance: template.RepeatDistance, keepUpright: template.KeepUpright, maxAngle: template.MaxAngle, pointScale: template.PointScale, pointRotation: template.PointRotation, ignorePlacement: template.IgnorePlacement, screenTranslation: template.ScreenTranslation, screenTranslationExpression: template.ScreenTranslationExpression, pointRotationExpression: template.PointRotationExpression, pointScaleExpression: template.PointScaleExpression, colorExpression: template.ColorExpression, colorOpacity: template.ColorOpacity, haloColorExpression: template.HaloColorExpression, opacityExpression: template.OpacityExpression, haloWidthExpression: template.HaloWidthExpression)
    {
        Overlap = template.Overlap;
    }

    /// <summary>Gets the exact string attribute name.</summary>
    public string AttributeName { get; }

    /// <summary>Gets the logical-pixel offset from the anchor to the layout origin.</summary>
    public Vector2 Offset { get; }

    /// <summary>Gets the logical-pixel translation applied after symbol placement and transforms.</summary>
    public Vector2 ScreenTranslation { get; }

    /// <summary>Gets the anchor strategy.</summary>
    public MapLabelPlacement Placement { get; private set; }

    /// <summary>Gets a value indicating whether the static collision policy tests earlier symbols; resolve camera policies with ResolveOverlap.</summary>
    public bool AvoidCollisions => Overlap != MapSymbolOverlap.Always;

    /// <summary>Gets a value indicating whether this label does not block later collision placement.</summary>
    public bool IgnorePlacement { get; private set; }

    /// <summary>Gets the original scalar collision margin; ResolveCollisionPadding returns configured directional or dynamic insets.</summary>
    public float CollisionPadding { get; }

    /// <summary>Gets the outline stroke width, or zero to disable halos.</summary>
    public float HaloWidth { get; }

    /// <summary>Gets the halo color.</summary>
    public SRgba<float> HaloColor { get; }

    /// <summary>Gets the line label spacing, or zero for one centered label.</summary>
    public float RepeatDistance { get; private set; }

    /// <summary>Gets a value indicating whether line text is kept upright instead of following source direction.</summary>
    public bool KeepUpright { get; private set; }

    /// <summary>Gets the maximum bend in degrees between prepared glyph outlines.</summary>
    public float MaxAngle { get; }

    /// <summary>Gets the nonnegative uniform scale of point or curved-line geometry and offsets.</summary>
    public float PointScale { get; }

    /// <summary>Gets additional clockwise point-symbol or along-line glyph rotation in degrees.</summary>
    public float PointRotation { get; }

    /// <summary>Gets the optional bounded local point offset expression.</summary>
    public MapStyleExpression? PointOffsetExpression { get; private set; }

    /// <summary>Gets the optional zoom-only translation expression.</summary>
    public MapStyleExpression? ScreenTranslationExpression { get; }

    /// <summary>Gets the optional feature/zoom point or along-line glyph rotation expression.</summary>
    public MapStyleExpression? PointRotationExpression { get; }

    /// <summary>Gets the optional feature/zoom point scale expression (feature results at most 64).</summary>
    public MapStyleExpression? PointScaleExpression { get; }

    /// <summary>Gets the optional feature/zoom solid fill override.</summary>
    public MapStyleExpression? ColorExpression { get; private set; }

    /// <summary>Gets the opacity multiplier of the fill override.</summary>
    public float ColorOpacity { get; }

    /// <summary>Gets the optional feature/zoom halo color expression.</summary>
    public MapStyleExpression? HaloColorExpression { get; private set; }

    /// <summary>Gets the optional feature/zoom opacity multiplier expression.</summary>
    public MapStyleExpression? OpacityExpression { get; }

    /// <summary>Gets the optional feature/zoom logical halo stroke width expression.</summary>
    public MapStyleExpression? HaloWidthExpression { get; private set; }

    /// <summary>Gets the bounded point-anchor retry sequence, or an empty list for the fixed anchor.</summary>
    public IReadOnlyList<Vector2> VariableAnchors { get; private set; } = Array.Empty<Vector2>();

    internal GlyphRunStyle2D Effect { get; }

    internal StrokeStyle2D? HaloStroke { get; }

    internal MapTileLabelSource? TileSource { get; private init; }

    internal bool HasImageAvailability => _iconSelector?.HasImageExpressions == true;

    private IReadOnlyList<Vector2>? VariableAnchorOffsets { get; set; }

    private float PointOffsetMultiplier { get; set; } = 1;

    private bool RadialPointOffset { get; set; }

    /// <summary>Creates a deferred label pass resolved during drawing tile preparation.</summary>
    /// <param name="source">Tile-local shaping and name selection policy.</param>
    /// <param name="offset">Logical-pixel offset from the anchor.</param>
    /// <param name="placement">Anchor strategy.</param>
    /// <param name="avoidCollisions">Whether earlier labels and symbols block this pass.</param>
    /// <param name="collisionPadding">Logical-pixel padding around ink and halo.</param>
    /// <param name="haloWidth">Outline stroke width.</param>
    /// <param name="haloColor">Halo color, default white.</param>
    /// <param name="repeatDistance">Logical-pixel line label spacing.</param>
    /// <param name="keepUpright">Whether to normalize line text direction.</param>
    /// <returns>A pass with no global layouts or cross-tile visibility margin.</returns>
    public static MapLabelStyle ForTile(MapTileLabelSource source, Vector2 offset = default, MapLabelPlacement placement = MapLabelPlacement.Point, bool avoidCollisions = false, float collisionPadding = 2, float haloWidth = 0, SRgba<float>? haloColor = null, float repeatDistance = 0, bool keepUpright = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new(new Dictionary<string, TextLayout2D>(), source.AttributeName, offset, source.MaxNames, placement, avoidCollisions, collisionPadding, haloWidth, haloColor, repeatDistance, keepUpright) { TileSource = source };
    }

    /// <summary>Creates a bounded prepared vector icon catalog with a feature/zoom expression selector.</summary>
    /// <param name="icons">Named immutable vector snapshots; copied before returning.</param>
    /// <param name="selector">Expression producing an icon name. Missing names omit the icon.</param>
    /// <param name="offset">Logical-pixel offset.</param>
    /// <param name="anchor">Normalized bounds anchor, default center.</param>
    /// <param name="avoidCollisions">Whether earlier placements block this icon.</param>
    /// <param name="collisionPadding">Nonnegative collision margin.</param>
    /// <returns>An immutable prepared icon style; no loading or shaping occurs during selection.</returns>
    /// <param name="haloWidth">Logical-pixel outline stroke width; zero disables halos.</param>
    /// <param name="haloColor">Independent halo color.</param>
    /// <param name="placement">Point or line placement for the prepared snapshots.</param>
    /// <param name="repeatDistance">Positive logical-pixel line spacing, or zero for one centered label.</param>
    /// <param name="keepUpright">Whether line text is kept upright.</param>
    /// <param name="maxAngle">Maximum bend between prepared glyph outlines in degrees.</param>
    /// <param name="pointScale">Nonnegative finite point or curved-line uniform scale.</param>
    /// <param name="pointRotation">Clockwise point-symbol rotation in degrees.</param>
    /// <param name="ignorePlacement">Whether accepted labels leave later collision placement unblocked.</param>
    /// <param name="screenTranslation">Logical-pixel translation after placement, scale and rotation.</param>
    /// <param name="screenTranslationExpression">Optional zoom-only translation pair expression.</param>
    /// <param name="pointRotationExpression">Optional feature/zoom point rotation in degrees.</param>
    /// <param name="pointScaleExpression">Optional feature/zoom point or curved-line scale; halo width remains in logical pixels.</param>
    /// <param name="colorExpression">Optional feature/zoom solid fill override.</param>
    /// <param name="colorOpacity">Opacity multiplied into fill and halo color overrides.</param>
    /// <param name="haloColorExpression">Optional feature/zoom halo color override.</param>
    /// <param name="opacityExpression">Optional feature/zoom opacity multiplier; requires a fill override.</param>
    /// <param name="haloWidthExpression">Optional feature/zoom logical halo stroke width (feature values at most 512), point or curved-line placement.</param>
    public static MapLabelStyle Icons(IReadOnlyDictionary<string, TextLayout2D> icons, MapStyleExpression selector, Vector2 offset = default, Vector2? anchor = null, bool avoidCollisions = true, float collisionPadding = 2, float haloWidth = 0, SRgba<float>? haloColor = null, MapLabelPlacement placement = MapLabelPlacement.Point, float repeatDistance = 0, bool keepUpright = true, float maxAngle = 45, float pointScale = 1, float pointRotation = 0, bool ignorePlacement = false, Vector2 screenTranslation = default, MapStyleExpression? screenTranslationExpression = null, MapStyleExpression? pointRotationExpression = null, MapStyleExpression? pointScaleExpression = null, MapStyleExpression? colorExpression = null, float colorOpacity = 1, MapStyleExpression? haloColorExpression = null, MapStyleExpression? opacityExpression = null, MapStyleExpression? haloWidthExpression = null)
    {
        ArgumentNullException.ThrowIfNull(icons);
        ArgumentNullException.ThrowIfNull(selector);
        if (icons.Count > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(icons));
        }

        Vector2 selectedAnchor = anchor ?? new Vector2(0.5f, 0.5f);
        if (!float.IsFinite(selectedAnchor.X) || !float.IsFinite(selectedAnchor.Y) || selectedAnchor.X < 0 || selectedAnchor.X > 1 || selectedAnchor.Y < 0 || selectedAnchor.Y > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(anchor));
        }

        var style = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), offset: offset, avoidCollisions: avoidCollisions, collisionPadding: collisionPadding, haloWidth: haloWidth, haloColor: haloColor, placement: placement, repeatDistance: repeatDistance, keepUpright: keepUpright, maxAngle: maxAngle, pointScale: pointScale, pointRotation: pointRotation, ignorePlacement: ignorePlacement, screenTranslation: screenTranslation, screenTranslationExpression: screenTranslationExpression, pointRotationExpression: pointRotationExpression, pointScaleExpression: pointScaleExpression, colorExpression: colorExpression, colorOpacity: colorOpacity, haloColorExpression: haloColorExpression, opacityExpression: opacityExpression, haloWidthExpression: haloWidthExpression)
        {
            _icons = new(StringComparer.Ordinal),
            _iconSelector = selector,
            _iconAnchor = selectedAnchor,
        };
        foreach ((string name, TextLayout2D layout) in icons)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(layout);
            if (placement == MapLabelPlacement.AlongLine && layout.LineCount > 1)
            {
                throw new ArgumentException("Line-following labels require single-line snapshots.", nameof(icons));
            }

            Vector2 origin = style.PointOffset(layout);
            if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
            {
                throw new ArgumentException("Icon anchor origin must be finite.", nameof(icons));
            }

            style._icons.Add(name, (layout, Charge(layout, haloWidthExpression is null ? haloWidth : 1)));
            style._visibilityMargin = Math.Max(style._visibilityMargin, MeasureVisibilityMargin(layout, origin, haloWidth, collisionPadding, pointScaleExpression is null ? pointScale : 1));
        }

        style._iconSelector = selector.WithAvailableImages(style._icons.Keys);
        return style;
    }

    /// <summary>Copies this point catalog style with up to nine ordered anchor retries.</summary>
    /// <param name="anchors">Normalized anchor pairs in [0,1].</param>
    /// <param name="offsets">Optional local logical-pixel offset for each anchor, bounded to 512 per axis.</param>
    /// <returns>An independent configuration sharing immutable prepared snapshots.</returns>
    public MapLabelStyle WithVariableAnchors(IReadOnlyList<Vector2> anchors, IReadOnlyList<Vector2>? offsets = null)
    {
        ArgumentNullException.ThrowIfNull(anchors);
        if (Placement != MapLabelPlacement.Point || _icons is null || anchors.Count is < 1 or > 9 || (offsets is not null && offsets.Count != anchors.Count))
        {
            throw new ArgumentException("Variable anchors require a point catalog and one to nine paired entries.");
        }

        foreach (Vector2 anchor in anchors)
        {
            if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Y) || anchor.X < 0 || anchor.X > 1 || anchor.Y < 0 || anchor.Y > 1)
            {
                throw new ArgumentException("Variable anchors must be finite normalized pairs.");
            }
        }

        if (offsets is not null && offsets.Any(offset => !float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || Math.Abs(offset.X) > 512 || Math.Abs(offset.Y) > 512))
        {
            throw new ArgumentException("Variable anchor offsets exceed local bounds.");
        }

        var copy = (MapLabelStyle)MemberwiseClone();
        copy.VariableAnchors = Array.AsReadOnly(anchors.ToArray());
        copy.VariableAnchorOffsets = offsets is null ? null : Array.AsReadOnly(offsets.ToArray());
        double margin = _icons.Values.Select(entry => (double)entry.Layout.Bounds.Width + entry.Layout.Bounds.Height).DefaultIfEmpty(0).Max();
        copy._visibilityMargin += (margin + (offsets is null ? 0 : 725)) * (PointScaleExpression is null ? PointScale : 1);
        return copy;
    }

    /// <summary>Copies this immutable prepared style with a bounded local point offset expression.</summary>
    /// <param name="expression">Pair expression, or scalar radial distance when radial is true.</param>
    /// <param name="multiplier">Positive conversion from expression units to local logical pixels.</param>
    /// <param name="radial">Resolve scalar distance along the prepared icon/text anchor direction.</param>
    /// <returns>An independent style configuration sharing immutable prepared resources.</returns>
    public MapLabelStyle WithPointOffsetExpression(MapStyleExpression expression, float multiplier = 1, bool radial = false)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (Placement != MapLabelPlacement.Point || (radial && _icons is null) || !float.IsFinite(multiplier) || multiplier <= 0)
        {
            throw new ArgumentException("Offset expressions require point placement and a finite positive unit multiplier.");
        }

        var copy = (MapLabelStyle)MemberwiseClone();
        copy.PointOffsetExpression = expression;
        copy.PointOffsetMultiplier = multiplier;
        copy.RadialPointOffset = radial;
        copy._visibilityMargin += 725 * (PointScaleExpression is null ? PointScale : 1);
        return copy;
    }

    /// <summary>Resolves camera-only local point offset without feature attributes.</summary>
    /// <param name="zoom">Camera zoom.</param>
    /// <returns>The resolved local point offset.</returns>
    public Vector2 ResolvePointOffset(double zoom) => ResolvePointOffset(_translationFeature, zoom);

    /// <summary>Resolves local point offset before scaling and rotation, bounded to 512 per axis.</summary>
    /// <param name="feature">Immutable feature attributes.</param>
    /// <param name="zoom">Camera zoom.</param>
    /// <returns>The local point offset.</returns>
    public Vector2 ResolvePointOffset(MapTileFeature feature, double zoom) => ResolvePointOffset(feature, zoom, _iconAnchor);

    /// <summary>Resolves the finite screen translation at the current camera zoom.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The logical-pixel pair.</returns>
    public Vector2 ResolveScreenTranslation(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (ScreenTranslationExpression is null)
        {
            return ScreenTranslation;
        }

        if (ScreenTranslationExpression.Evaluate(_translationFeature, zoom) is not IReadOnlyList<object?> values ||
            values.Count != 2 || !MapStyleNumber.TryGet(values[0], out double x) || !MapStyleNumber.TryGet(values[1], out double y) ||
            !float.IsFinite((float)x) || !float.IsFinite((float)y))
        {
            throw new InvalidOperationException("Symbol translation must produce two finite numbers.");
        }

        return new((float)x, (float)y);
    }

    /// <summary>Resolves finite additional point or along-line glyph rotation in degrees at camera zoom.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Normalized clockwise rotation.</returns>
    public float ResolvePointRotation(double zoom) => ResolvePointRotation(_translationFeature, zoom);

    /// <summary>Resolves additional point or along-line glyph rotation against feature attributes and camera zoom.</summary>
    /// <param name="feature">The source feature.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Normalized clockwise rotation.</returns>
    public float ResolvePointRotation(MapTileFeature feature, double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (PointRotationExpression is null)
        {
            return PointRotation;
        }

        if (!MapStyleNumber.TryGet(PointRotationExpression.Evaluate(feature, zoom), out double value) || !float.IsFinite((float)value))
        {
            throw new InvalidOperationException("Point rotation must produce a finite number.");
        }

        return (float)(value % 360);
    }

    /// <summary>Resolves nonnegative finite point scale at camera zoom.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The point scale.</returns>
    public float ResolvePointScale(double zoom) => ResolvePointScale(_translationFeature, zoom);

    /// <summary>Resolves point scale; feature-dependent results are bounded to 64 for visibility planning.</summary>
    /// <param name="feature">Immutable source feature.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Nonnegative finite point scale.</returns>
    public float ResolvePointScale(MapTileFeature feature, double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (PointScaleExpression is null)
        {
            return PointScale;
        }

        if (!MapStyleNumber.TryGet(PointScaleExpression.Evaluate(feature, zoom), out double value) || value < 0 || !float.IsFinite((float)value) || (!PointScaleExpression.IsFeatureConstant && value > 64))
        {
            throw new InvalidOperationException("Point scale must produce a nonnegative finite number.");
        }

        return (float)value;
    }

    /// <summary>Resolves local stroke width, compensating camera scaling to retain logical halo width.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Finite local stroke width, or zero for a hidden point.</returns>
    public float ResolveHaloWidth(double zoom) => ResolveHaloWidth(_translationFeature, zoom);

    /// <summary>Resolves compensated local halo width; feature-dependent logical widths are bounded to 512.</summary>
    /// <param name="feature">Immutable source feature.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Finite local stroke width, or zero for hidden points.</returns>
    public float ResolveHaloWidth(MapTileFeature feature, double zoom)
    {
        float scale = ResolvePointScale(feature, zoom);
        float logicalWidth = HaloWidth;
        if (HaloWidthExpression is not null)
        {
            if (!MapStyleNumber.TryGet(HaloWidthExpression.Evaluate(feature, zoom), out double value) || value < 0 || !float.IsFinite((float)value) || (!HaloWidthExpression.IsFeatureConstant && value > 512))
            {
                throw new InvalidOperationException("Halo width must produce a nonnegative finite number.");
            }

            logicalWidth = (float)value;
        }
        else if (PointScaleExpression is null)
        {
            return HaloWidth;
        }

        float width = scale > 0 ? logicalWidth / scale : 0;
        if (!float.IsFinite(width))
        {
            throw new InvalidOperationException("Scaled halo width exceeds the finite recording range.");
        }

        return width;
    }

    /// <summary>Resolves the optional solid fill at camera zoom before recording.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>A solid color override, or null to preserve prepared paint.</returns>
    public SRgba<float>? ResolveColor(double zoom) => ResolveColor(_translationFeature, zoom);

    /// <summary>Resolves a solid fill override for a feature and camera zoom.</summary>
    /// <param name="feature">Immutable feature attributes.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The optional color override.</returns>
    public SRgba<float>? ResolveColor(MapTileFeature feature, double zoom)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (ColorExpression is null)
        {
            return null;
        }

        object? value = ColorExpression.Evaluate(feature, zoom);
        SRgba<float> color = value is SRgba<float> rgba ? rgba
            : value is string text && MapStyleColor.TryParse(text, out SRgba<float> parsed) ? parsed
            : throw new InvalidOperationException("Symbol fill must produce a color.");
        color = new(color.R, color.G, color.B, color.A * ResolveColorOpacity(feature, zoom));
        _ = PaintGraph2D.Solid(color);
        return color;
    }

    /// <summary>Resolves the halo color while preserving prepared glyph paints.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The halo color.</returns>
    public SRgba<float> ResolveHaloColor(double zoom) => ResolveHaloColor(_translationFeature, zoom);

    /// <summary>Resolves the halo color for a feature and camera zoom.</summary>
    /// <param name="feature">Immutable feature attributes.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The resolved halo color.</returns>
    public SRgba<float> ResolveHaloColor(MapTileFeature feature, double zoom)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (HaloColorExpression is null)
        {
            return HaloColor;
        }

        object? value = HaloColorExpression.Evaluate(feature, zoom);
        SRgba<float> color = value is SRgba<float> rgba ? rgba
            : value is string text && MapStyleColor.TryParse(text, out SRgba<float> parsed) ? parsed
            : throw new InvalidOperationException("Symbol halo must produce a color.");
        color = new(color.R, color.G, color.B, color.A * ResolveColorOpacity(feature, zoom));
        _ = PaintGraph2D.Solid(color);
        return color;
    }

    /// <summary>Resolves the bounded opacity multiplier before recording.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Opacity in the closed interval zero to one.</returns>
    public float ResolveColorOpacity(double zoom) => ResolveColorOpacity(_translationFeature, zoom);

    /// <summary>Resolves the opacity multiplier for a feature and camera zoom.</summary>
    /// <param name="feature">Immutable feature attributes.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The resolved opacity multiplier.</returns>
    public float ResolveColorOpacity(MapTileFeature feature, double zoom)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (OpacityExpression is null)
        {
            return ColorOpacity;
        }

        if (!MapStyleNumber.TryGet(OpacityExpression.Evaluate(feature, zoom), out double value) || !double.IsFinite(value) || value < 0 || value > 1)
        {
            throw new InvalidOperationException("Symbol opacity must produce a number in [0,1].");
        }

        return (float)value * ColorOpacity;
    }

    internal static long GeometryBytes(TextLayout2D layout)
    {
        long charge = 0;
        for (int index = 0; index < layout.Drawings.Count; index++)
        {
            TextDrawing2D drawing = layout.Drawings[index];
            if (drawing is not TextGeometry2D geometry || geometry.Path is null || geometry.Paint is null)
            {
                throw new ArgumentException("Map labels and symbols require vector outline snapshots.", nameof(layout));
            }

            charge = checked(charge + 1056 + (192L * geometry.Path.Segments.Count));
        }

        return charge;
    }

    internal static MapLabelStyle ForSymbol(TextLayout2D symbol, Vector2 offset, bool avoidCollisions, float collisionPadding, float pointScale, float pointRotation, bool ignorePlacement, Vector2 screenTranslation, MapStyleExpression? screenTranslationExpression, MapStyleExpression? pointRotationExpression, MapStyleExpression? pointScaleExpression)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        var style = new MapLabelStyle(new Dictionary<string, TextLayout2D>(), offset: offset, avoidCollisions: avoidCollisions, collisionPadding: collisionPadding, pointScale: pointScale, pointRotation: pointRotation, ignorePlacement: ignorePlacement, screenTranslation: screenTranslation, screenTranslationExpression: screenTranslationExpression, pointRotationExpression: pointRotationExpression, pointScaleExpression: pointScaleExpression);
        style._symbolCharge = Charge(symbol, 0);
        style._symbol = symbol;
        style._visibilityMargin = MeasureVisibilityMargin(symbol, offset, 0, style.CollisionPadding, pointScaleExpression is null ? pointScale : 1);
        return style;
    }

    internal double VisibilityMarginAt(double zoom)
    {
        Vector2 translation = ResolveScreenTranslation(zoom);
        double scale = PointScaleExpression is { IsFeatureConstant: false } ? 64 : ResolvePointScale(zoom);
        double lineOffsetMargin = LineOffsetExpression is null ? Math.Abs((double)LineOffset.X) + Math.Abs((double)LineOffset.Y) : 1024;
        double haloMargin = HaloWidthExpression is { IsFeatureConstant: false } ? 256
            : HaloWidthExpression is null ? 0 : LogicalHaloWidth(zoom) / 2;
        double blurMargin = SdfHaloBlurExpression is { IsFeatureConstant: false } ? 512 : LogicalSdfBlur(_translationFeature, zoom);
        return CollisionPaddingMargin(zoom) + (lineOffsetMargin * scale) + blurMargin + haloMargin + (_visibilityMargin * (PointScaleExpression is null ? 1 : Math.Max(1, scale))) + Math.Max(Math.Abs((double)translation.X), Math.Abs((double)translation.Y));
    }

    internal bool ContainsLayout(TextLayout2D layout)
        => ReferenceEquals(_symbol, layout) || (_layouts.TryGetValue(layout.Text, out TextLayout2D? entry) && ReferenceEquals(layout, entry));

    internal bool TryGet(MapTileFeature feature, out TextLayout2D? layout, out long charge) => TryGet(feature, 0, out layout, out charge);

    internal bool TryGet(MapTileFeature feature, double zoom, out TextLayout2D? layout, out long charge)
    {
        _ = ResolveCollisionPadding(feature, zoom);
        _ = ResolveLineOffset(feature, zoom);
        _ = ResolvePointOffset(feature, zoom);
        _ = ResolveHaloWidth(feature, zoom);
        _ = ResolveSdfHaloBlur(feature, zoom);
        _ = ResolvePointRotation(feature, zoom);
        _ = ResolveColorOpacity(feature, zoom);
        _ = ResolveColor(feature, zoom);
        _ = ResolveHaloColor(feature, zoom);
        if (Placement is MapLabelPlacement.Point or MapLabelPlacement.AlongLine && ResolvePointScale(feature, zoom) == 0)
        {
            layout = null;
            charge = 0;
            return false;
        }

        if (_icons is not null)
        {
            string name = _iconSelector!.ResolveImageName(feature, zoom);

            if (_icons.TryGetValue(name, out (TextLayout2D Layout, long Charge) icon))
            {
                ValidateSdfHalo(icon.Layout, feature, zoom);
                layout = icon.Layout;
                charge = icon.Charge;
                return true;
            }

            layout = null;
            charge = 0;
            return false;
        }

        if (_symbol is not null)
        {
            layout = _symbol;
            charge = _symbolCharge;
            return true;
        }

        foreach (MapTileAttribute attribute in feature.Attributes)
        {
            if (attribute.Name == AttributeName && attribute.Value is string text && _layouts.TryGetValue(text, out TextLayout2D? entry))
            {
                layout = entry;
                charge = _charges[text];
                return true;
            }
        }

        layout = null;
        charge = 0;
        return false;
    }

    internal Vector2 PointOffset(TextLayout2D layout)
        => _icons is null ? Offset : Offset - new Vector2(layout.Bounds.X + (layout.Bounds.Width * _iconAnchor.X), layout.Bounds.Y + (layout.Bounds.Height * _iconAnchor.Y));

    internal Vector2 PointOffset(TextLayout2D layout, MapTileFeature feature, double zoom)
        => _icons is null ? ResolvePointOffset(feature, zoom) : ResolvePointOffset(feature, zoom) - new Vector2(layout.Bounds.X + (layout.Bounds.Width * _iconAnchor.X), layout.Bounds.Y + (layout.Bounds.Height * _iconAnchor.Y));

    internal Vector2 VariablePointOffset(TextLayout2D layout, MapTileFeature feature, double zoom, int index)
    {
        Vector2 anchor = VariableAnchors[index];
        Vector2 offset = VariableAnchorOffsets is null ? ResolvePointOffset(feature, zoom, anchor) : VariableAnchorOffsets[index];
        return offset - new Vector2(layout.Bounds.X + (layout.Bounds.Width * anchor.X), layout.Bounds.Y + (layout.Bounds.Height * anchor.Y));
    }

    private static double MeasureVisibilityMargin(TextLayout2D layout, Vector2 offset, float haloWidth, float padding, float scale = 1)
    {
        Rect2D bounds = layout.Bounds;
        double x = Math.Max(Math.Abs((double)bounds.X), Math.Abs((double)bounds.X + bounds.Width));
        double y = Math.Max(Math.Abs((double)bounds.Y), Math.Abs((double)bounds.Y + bounds.Height));

        // Curved glyphs can extend beyond a centered layout's corner radius along an arc.
        double radius = Math.Max(Math.Sqrt((x * x) + (y * y)), (double)bounds.Width + bounds.Height);
        return ((radius + Math.Sqrt(((double)offset.X * offset.X) + ((double)offset.Y * offset.Y)) + ((double)haloWidth / 2)) * scale) + padding;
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

            charge = checked(charge + ((1056 + (192L * geometry.Path.Segments.Count)) * (haloWidth > 0 ? 2 : 1)));
        }

        return charge;
    }

    private double LogicalHaloWidth(double zoom)
    {
        if (!MapStyleNumber.TryGet(HaloWidthExpression!.Evaluate(_translationFeature, zoom), out double value) || value < 0 || !float.IsFinite((float)value))
        {
            throw new InvalidOperationException("Halo width must produce a nonnegative finite number.");
        }

        return value;
    }

    private Vector2 ResolvePointOffset(MapTileFeature feature, double zoom, Vector2 anchor)
    {
        if (PointOffsetExpression is null)
        {
            return Offset;
        }

        object? value = PointOffsetExpression.Evaluate(feature, zoom);
        Vector2 result;
        if (RadialPointOffset)
        {
            if (!MapStyleNumber.TryGet(value, out double distance) || !double.IsFinite(distance) || Math.Abs(distance * PointOffsetMultiplier) > 512)
            {
                throw new InvalidOperationException("Radial point offset must be a finite bounded number.");
            }

            Vector2 direction = new(0.5f - anchor.X, 0.5f - anchor.Y);
            result = direction == Vector2.Zero ? Vector2.Zero : Vector2.Normalize(direction) * (float)(distance * PointOffsetMultiplier);
        }
        else
        {
            if (value is not IReadOnlyList<object?> pair || pair.Count != 2 || !MapStyleNumber.TryGet(pair[0], out double x) || !MapStyleNumber.TryGet(pair[1], out double y)
                || !double.IsFinite(x) || !double.IsFinite(y) || Math.Abs(x * PointOffsetMultiplier) > 512 || Math.Abs(y * PointOffsetMultiplier) > 512)
            {
                throw new InvalidOperationException("Point offset must produce a pair bounded to 512 logical pixels per axis.");
            }

            result = new((float)(x * PointOffsetMultiplier), (float)(y * PointOffsetMultiplier));
        }

        return result;
    }
}
