using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>An immutable ordered paint layer for a named MVT layer.</summary>
public sealed partial class MapStyleLayer
{
    private static readonly MapTileFeature _translationFeature = new(0, MapGeometryType.Point, [], []);

    /// <summary>Initializes a new instance of the <see cref="MapStyleLayer"/> class.</summary>
    /// <param name="sourceLayer">Schema layer name.</param>
    /// <param name="color">Straight-alpha sRGB paint.</param>
    /// <param name="stroke">Stroke settings; null fills polygons.</param>
    /// <param name="pointRadius">Point circle radius in logical pixels; null selects paths.</param>
    /// <param name="rule">Optional typed attribute, geometry and zoom selection.</param>
    /// <param name="dash">Optional logical-pixel dash pattern; requires a stroke.</param>
    /// <param name="paint">Optional shared 2D paint graph, otherwise the solid color is used.</param>
    /// <param name="outlineColor">Optional one-logical-pixel polygon outline, drawn after the fill.</param>
    /// <param name="circleStrokeWidth">Nonnegative outward point-circle stroke width in logical pixels.</param>
    /// <param name="circleStrokeColor">Circle stroke color; defaults to opaque black.</param>
    /// <param name="translation">Geometry translation in logical pixels, independent of zoom and DPI.</param>
    /// <param name="translationExpression">Optional feature-independent logical-pixel pair expression, evaluated at camera zoom.</param>
    /// <param name="lineOffset">Signed lateral logical-pixel offset, bounded to 512; requires stroke.</param>
    /// <param name="lineOffsetExpression">Optional feature/zoom signed lateral offset, bounded to 512.</param>
    /// <param name="lineGapWidth">Nonnegative center gap, bounded to 512 logical pixels.</param>
    /// <param name="lineGapWidthExpression">Optional feature/zoom center gap expression.</param>
    public MapStyleLayer(string sourceLayer, SRgba<float> color, StrokeStyle2D? stroke = null, float? pointRadius = null, MapStyleRule? rule = null, MapDashStyle? dash = null, PaintGraph2D? paint = null, SRgba<float>? outlineColor = null, float circleStrokeWidth = 0, SRgba<float>? circleStrokeColor = null, Vector2 translation = default, MapStyleExpression? translationExpression = null, float lineOffset = 0, MapStyleExpression? lineOffsetExpression = null, float lineGapWidth = 0, MapStyleExpression? lineGapWidthExpression = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceLayer);
        _ = PaintGraph2D.Solid(color);
        if (stroke is not null && (!float.IsFinite(stroke.Width) || stroke.Width <= 0
            || !float.IsFinite(stroke.MiterLimit) || stroke.MiterLimit < 1 || !float.IsFinite(stroke.RoundLimit) || stroke.RoundLimit < 0
            || !float.IsFinite(stroke.EdgeSoftness) || stroke.EdgeSoftness < 0 || stroke.EdgeSoftness > 64 || !float.IsFinite(stroke.Width + (2 * stroke.EdgeSoftness))
            || !Enum.IsDefined(stroke.Cap) || !Enum.IsDefined(stroke.Join) || !Enum.IsDefined(stroke.MetricSpace)))
        {
            throw new ArgumentOutOfRangeException(nameof(stroke));
        }

        if (pointRadius is { } radius && (!float.IsFinite(radius) || radius < 0 || (radius == 0 && circleStrokeWidth == 0) || !float.IsFinite(radius * 2)))
        {
            throw new ArgumentOutOfRangeException(nameof(pointRadius));
        }

        if (pointRadius is not null && stroke is not null)
        {
            throw new ArgumentException("Point circles cannot also specify a path stroke.", nameof(stroke));
        }

        if (dash is not null && stroke is null)
        {
            throw new ArgumentException("Dashes require a path stroke.", nameof(dash));
        }

        if (!float.IsFinite(circleStrokeWidth) || circleStrokeWidth < 0
            || (circleStrokeWidth > 0 && pointRadius is null)
            || (pointRadius is { } r && !float.IsFinite((r + circleStrokeWidth) * 2)))
        {
            throw new ArgumentOutOfRangeException(nameof(circleStrokeWidth));
        }

        if (!float.IsFinite(translation.X) || !float.IsFinite(translation.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(translation));
        }

        if (translationExpression is { IsFeatureConstant: false })
        {
            throw new ArgumentException("Translation expressions cannot depend on feature data.", nameof(translationExpression));
        }

        if (!float.IsFinite(lineOffset) || Math.Abs(lineOffset) > 512 || (stroke is null && (lineOffset != 0 || lineOffsetExpression is not null)))
        {
            throw new ArgumentOutOfRangeException(nameof(lineOffset));
        }

        if (!float.IsFinite(lineGapWidth) || lineGapWidth < 0 || lineGapWidth > 512 || (stroke is null && (lineGapWidth != 0 || lineGapWidthExpression is not null)))
        {
            throw new ArgumentOutOfRangeException(nameof(lineGapWidth));
        }

        LineGapWidth = lineGapWidth;
        LineGapWidthExpression = lineGapWidthExpression;
        LineOffset = lineOffset;
        LineOffsetExpression = lineOffsetExpression;
        TranslationExpression = translationExpression;
        Translation = translation;
        CircleStrokeWidth = circleStrokeWidth;
        CircleStrokeColor = circleStrokeColor ?? new(0, 0, 0, 1);
        CircleStrokePaint = PaintGraph2D.Solid(CircleStrokeColor);

        if (outlineColor is { } outline)
        {
            _ = PaintGraph2D.Solid(outline);
            if (stroke is not null || pointRadius is not null)
            {
                throw new ArgumentException("Polygon outlines require a polygon fill.", nameof(outlineColor));
            }

            OutlinePaint = PaintGraph2D.Solid(outline);
        }

        OutlineColor = outlineColor;
        Paint = paint ?? PaintGraph2D.Solid(color);
        Rule = rule;
        Dash = dash;
        PointRadius = pointRadius;
        SourceLayer = sourceLayer;
        Color = color;
        Stroke = stroke;
    }

    /// <summary>Gets a value indicating whether this pass covers the viewport independently of tile availability.</summary>
    public bool IsBackground { get; private init; }

    /// <summary>Gets the signed lateral logical-pixel line offset.</summary>
    public float LineOffset { get; }

    /// <summary>Gets the optional bounded feature/zoom lateral offset expression.</summary>
    public MapStyleExpression? LineOffsetExpression { get; }

    /// <summary>Gets the nonnegative logical-pixel center gap.</summary>
    public float LineGapWidth { get; }

    /// <summary>Gets the optional feature/zoom center gap expression.</summary>
    public MapStyleExpression? LineGapWidthExpression { get; }

    /// <summary>Gets the immutable shared 2D paint, in logical-pixel coordinates.</summary>
    public PaintGraph2D Paint { get; private set; }

    /// <summary>Gets the immutable selection rule.</summary>
    public MapStyleRule? Rule { get; }

    /// <summary>Gets the optional logical-pixel dash pattern.</summary>
    public MapDashStyle? Dash { get; }

    /// <summary>Gets the prepared label style, or null for geometry passes.</summary>
    public MapLabelStyle? Label { get; private set; }

    /// <summary>Gets the required companion text label for an atomic paired point symbol.</summary>
    public MapLabelStyle? CompanionLabel { get; private set; }

    /// <summary>Gets a value indicating whether the literal policy permits paired text without its icon; use ResolveIconOptional for camera state.</summary>
    public bool IconOptional { get; private set; }

    /// <summary>Gets a value indicating whether the literal policy permits a paired icon without text; use ResolveTextOptional for camera state.</summary>
    public bool TextOptional { get; private set; }

    /// <summary>Gets the point circle radius in logical pixels, or null for path rendering.</summary>
    public float? PointRadius { get; }

    /// <summary>Gets the source layer name.</summary>
    public string SourceLayer { get; }

    /// <summary>Gets the paint.</summary>
    public SRgba<float> Color { get; }

    /// <summary>Gets the immutable stroke, or null for fills.</summary>
    public StrokeStyle2D? Stroke { get; }

    /// <summary>Gets the optional one-logical-pixel polygon outline color.</summary>
    public SRgba<float>? OutlineColor { get; }

    /// <summary>Gets the prepared polygon outline paint.</summary>
    public PaintGraph2D? OutlinePaint { get; }

    /// <summary>Gets the outward point-circle stroke width.</summary>
    public float CircleStrokeWidth { get; }

    /// <summary>Gets the independent point-circle stroke color.</summary>
    public SRgba<float> CircleStrokeColor { get; }

    /// <summary>Gets the prepared circle stroke paint.</summary>
    public PaintGraph2D CircleStrokePaint { get; }

    /// <summary>Gets the geometry translation in logical pixels.</summary>
    public Vector2 Translation { get; }

    /// <summary>Gets the optional zoom-only translation expression.</summary>
    public MapStyleExpression? TranslationExpression { get; }

    internal Func<MapTileFeature, double, MapStyleLayer?>? ResolvePaint { get; set; }

    private MapStyleExpression? BackgroundColorExpression { get; init; }

    private MapStyleExpression? BackgroundOpacityExpression { get; init; }

    /// <summary>Creates an ordered horizontal point-label pass using prepared outline paints.</summary>
    /// <param name="sourceLayer">Point source layer, normally poi.</param>
    /// <param name="labels">Immutable prepared label catalog.</param>
    /// <param name="rule">Optional typed feature and zoom selection.</param>
    /// <returns>A label-only style pass.</returns>
    public static MapStyleLayer Labels(string sourceLayer, MapLabelStyle labels, MapStyleRule? rule = null)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return new MapStyleLayer(sourceLayer, default, rule: rule) { Label = labels };
    }

    /// <summary>Creates a point or rigid-line icon/text pair with atomic required members and optional-member fallback.</summary>
    /// <param name="sourceLayer">Point source layer.</param>
    /// <param name="icon">Required prepared icon style.</param>
    /// <param name="text">Required prepared text style.</param>
    /// <param name="rule">Shared feature, zoom and sort selection.</param>
    /// <returns>A paired pass respecting required and optional member placement.</returns>
    /// <param name="iconOptional">Permit text without a missing or blocked icon.</param>
    /// <param name="textOptional">Permit an icon without missing or blocked text.</param>
    public static MapStyleLayer PairedSymbols(string sourceLayer, MapLabelStyle icon, MapLabelStyle text, MapStyleRule? rule = null, bool iconOptional = false, bool textOptional = false)
    {
        ArgumentNullException.ThrowIfNull(icon);
        ArgumentNullException.ThrowIfNull(text);
        bool pointPair = icon.Placement == MapLabelPlacement.Point && text.Placement == MapLabelPlacement.Point;
        bool linePair = icon.IsRigidLineSymbol && text.Placement == MapLabelPlacement.AlongLine && !text.IsRigidLineSymbol && text.VariableAnchors.Count == 0;
        if ((!pointPair && !linePair) || icon.VariableAnchors.Count != 0)
        {
            throw new NotSupportedException("Pairs require fixed point icons or rigid line icons with along-line text.");
        }

        return new(sourceLayer, new(0, 0, 0, 0), rule: rule) { Label = icon, CompanionLabel = text, IconOptional = iconOptional, TextOptional = textOptional };
    }

    /// <summary>Creates a point-symbol pass using immutable vector outlines, independent of a font or atlas.</summary>
    /// <param name="sourceLayer">Point source layer.</param>
    /// <param name="symbol">Prepared vector snapshot representing the symbol.</param>
    /// <param name="offset">Logical-pixel symbol origin offset.</param>
    /// <param name="avoidCollisions">Whether earlier accepted labels block this symbol.</param>
    /// <param name="rule">Optional typed feature and zoom selection.</param>
    /// <returns>A bounded vector-symbol pass.</returns>
    /// <param name="collisionPadding">Nonnegative logical-pixel collision padding.</param>
    /// <param name="scale">Nonnegative finite point-symbol scale.</param>
    /// <param name="rotation">Clockwise point-symbol rotation in degrees.</param>
    /// <param name="ignorePlacement">Whether the symbol leaves later collision placement unblocked.</param>
    /// <param name="screenTranslation">Logical-pixel translation after placement, scale and rotation.</param>
    /// <param name="screenTranslationExpression">Optional zoom-only translation pair expression.</param>
    /// <param name="pointRotationExpression">Optional feature/zoom point rotation in degrees.</param>
    /// <param name="pointScaleExpression">Optional zoom-only point scale; halo width remains in logical pixels.</param>
    public static MapStyleLayer Symbols(string sourceLayer, TextLayout2D symbol, Vector2 offset = default, bool avoidCollisions = false, MapStyleRule? rule = null, float collisionPadding = 2, float scale = 1, float rotation = 0, bool ignorePlacement = false, Vector2 screenTranslation = default, MapStyleExpression? screenTranslationExpression = null, MapStyleExpression? pointRotationExpression = null, MapStyleExpression? pointScaleExpression = null)
        => Labels(sourceLayer, MapLabelStyle.ForSymbol(symbol, offset, avoidCollisions, collisionPadding, scale, rotation, ignorePlacement, screenTranslation, screenTranslationExpression, pointRotationExpression, pointScaleExpression), rule);

    /// <summary>Creates an ordered viewport pass with camera-only color and opacity expressions.</summary>
    /// <param name="color">Literal straight-alpha background color.</param>
    /// <param name="rule">Optional zoom interval.</param>
    /// <param name="colorExpression">Optional feature-independent color.</param>
    /// <param name="opacityExpression">Optional feature-independent opacity, multiplied with color alpha.</param>
    /// <returns>An immutable tile-independent paint pass.</returns>
    public static MapStyleLayer BackgroundPass(SRgba<float> color, MapStyleRule? rule = null, MapStyleExpression? colorExpression = null, MapStyleExpression? opacityExpression = null)
    {
        if (colorExpression is { IsFeatureConstant: false } || opacityExpression is { IsFeatureConstant: false })
        {
            throw new ArgumentException("Background paint cannot depend on feature data.");
        }

        if (rule is not null && (rule.AvoidSymbolEdges || rule.Attributes.Count != 0 || rule.ExcludedAttributes.Count != 0 || rule.GeometryType is not null || rule.FeaturePredicate is not null || rule.SortKeyExpression is not null))
        {
            throw new ArgumentException("Background rules may only constrain zoom.", nameof(rule));
        }

        return new("$background", color, rule: rule)
        {
            IsBackground = true,
            BackgroundColorExpression = colorExpression,
            BackgroundOpacityExpression = opacityExpression,
        };
    }

    /// <summary>Resolves a finite logical-pixel offset without feature data.</summary>
    /// <param name="zoom">Finite continuous camera zoom.</param>
    /// <returns>The literal offset or the evaluated expression pair.</returns>
    public Vector2 ResolveTranslation(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (TranslationExpression is null)
        {
            return Translation;
        }

        if (TranslationExpression.Evaluate(_translationFeature, zoom) is not IReadOnlyList<object?> values ||
            values.Count != 2 || !MapStyleNumber.TryGet(values[0], out double x) || !MapStyleNumber.TryGet(values[1], out double y) ||
            !float.IsFinite((float)x) || !float.IsFinite((float)y))
        {
            throw new InvalidOperationException("Translation expression must produce two finite numbers.");
        }

        return new((float)x, (float)y);
    }

    /// <summary>Resolves an active background pass, validating all paint values before recording.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The viewport color, or null outside the zoom interval.</returns>
    public SRgba<float>? ResolveBackgroundColor(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (!IsBackground || (Rule is not null && !Rule.IsVisible(zoom)))
        {
            return null;
        }

        object? result = BackgroundColorExpression is null ? Color : BackgroundColorExpression.Evaluate(_translationFeature, zoom);
        SRgba<float> color = result is SRgba<float> direct ? direct
            : result is string text && MapStyleColor.TryParse(text, out SRgba<float> parsed) ? parsed
            : throw new InvalidOperationException("Background color must produce a color.");
        double opacity = BackgroundOpacityExpression is null ? 1
            : MapStyleNumber.TryGet(BackgroundOpacityExpression.Evaluate(_translationFeature, zoom), out double value) ? value
            : throw new InvalidOperationException("Background opacity must produce a number.");
        if (!double.IsFinite(opacity) || opacity < 0 || opacity > 1)
        {
            throw new InvalidOperationException("Background opacity must be in [0,1].");
        }

        return new(color.R, color.G, color.B, color.A * (float)opacity);
    }

    /// <summary>Resolves a bounded signed line offset without numeric coercion.</summary>
    /// <param name="feature">Immutable source feature.</param>
    /// <param name="zoom">Camera zoom.</param>
    /// <returns>A signed logical-pixel displacement at most 512 in magnitude.</returns>
    public float ResolveLineOffset(MapTileFeature feature, double zoom)
    {
        if (LineOffsetExpression is null)
        {
            return LineOffset;
        }

        if (!MapStyleNumber.TryGet(LineOffsetExpression.Evaluate(feature, zoom), out double value) || !double.IsFinite(value) || Math.Abs(value) > 512)
        {
            throw new InvalidOperationException("Line offset must produce a finite number in [-512,512].");
        }

        return (float)value;
    }

    /// <summary>Resolves a bounded center gap and validates the offset stroke envelope.</summary>
    /// <param name="feature">Immutable source feature.</param>
    /// <param name="zoom">Camera zoom.</param>
    /// <returns>A center gap in [0,512] logical pixels.</returns>
    public float ResolveLineGapWidth(MapTileFeature feature, double zoom)
    {
        double gap = LineGapWidthExpression is null ? LineGapWidth
            : MapStyleNumber.TryGet(LineGapWidthExpression.Evaluate(feature, zoom), out double value) ? value
            : throw new InvalidOperationException("Line gap must produce a number.");
        if (!double.IsFinite(gap) || gap < 0 || gap > 512)
        {
            throw new InvalidOperationException("Line gap must be in [0,512].");
        }

        if (gap > 0 && (Stroke is null || Math.Abs(ResolveLineOffset(feature, zoom)) + ((gap + Stroke.Width) / 2) + ((Stroke.Width + (2 * Stroke.EdgeSoftness)) * Math.Max(Math.Max(Stroke.MiterLimit, Stroke.Join == LineJoin2D.Round ? Stroke.RoundLimit : 0), 1.414214f) / 2) > 1024))
        {
            throw new InvalidOperationException("Gapped line offset envelope exceeds 1024 logical pixels.");
        }

        return (float)gap;
    }

    internal MapStyleLayer? Resolve(MapTileFeature feature, double zoom)
    {
        MapStyleLayer? active = ResolvePaint?.Invoke(feature, zoom) ?? (ResolvePaint is null ? this : null);
        if (active is null)
        {
            return null;
        }

        if (HasLinePattern)
        {
            active = CopyLinePattern(active);
        }

        if (LayerBlend != CompositeMode2D.SrcOver)
        {
            active = active.CopyLayerBlend(LayerBlend);
        }

        if (LayerOpacityExpression is not null)
        {
            active = active.WithLayerOpacity(LayerOpacityExpression);
        }

        if (LineGradient is not null)
        {
            active = active.WithLineGradient(LineGradient, LineGradientOpacity);
        }

        if (FillRoundedCornerExpression is not null || FillRoundedCornerDistance > 0)
        {
            active = active.WithFillRoundedCornerDistance(ResolveFillRoundedCornerDistance(zoom));
        }

        if (FillAntialiasExpression is not null || !FillAntialias)
        {
            active = active.WithFillAntialias(ResolveFillAntialias(zoom));
        }

        if (IconTextFitExpression is not null || IconTextFitPaddingExpression is not null)
        {
            (MapIconTextFit mode, Vector4 padding) = ResolveIconTextFit(zoom);
            active = active.WithIconTextFit(mode, padding);
        }

        if (CircleBlurExpression is not null)
        {
            if (!MapStyleNumber.TryGet(CircleBlurExpression.Evaluate(feature, zoom), out double value) || !double.IsFinite(value) || value < 0 || value > 64)
            {
                throw new InvalidOperationException("Circle blur must produce a finite number in[0,64].");
            }

            return active.WithCircleBlur((float)value);
        }

        return !ReferenceEquals(active, this) && CircleBlur > 0 ? active.WithCircleBlur(CircleBlur) : active;
    }
}
