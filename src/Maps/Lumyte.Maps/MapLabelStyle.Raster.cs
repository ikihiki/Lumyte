using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Explicit borrowed raster icon catalogs sharing bounded point placement, without changing vector snapshots.</summary>
public sealed partial class MapLabelStyle
{
    private Dictionary<TextGeometry2D, MapPreparedSprite>? _rasterSprites;
    private double _fitContentExpansion = 1;
    private bool _hasFitContent;
    private bool _hasFitStretch;

    /// <summary>Gets the optional bounded logical-pixel outward SDF halo fade expression.</summary>
    public MapStyleExpression? SdfHaloBlurExpression { get; private set; }

    internal double FitContentExpansion => _fitContentExpansion;

    internal bool HasFitContent => _hasFitContent;

    internal bool SupportsFitText => Placement == MapLabelPlacement.Point && _icons is not null;

    internal bool SupportsIconFit => _glyphBindings is null && SupportsFitText &&
        ((PointRotation == 0 && PointRotationExpression is null) || !_hasFitStretch) && VariableAnchors.Count == 0 && HaloWidth == 0 && HaloWidthExpression is null && SdfHaloBlurExpression is null;

    /// <summary>Prepares point raster symbols outside Record; all GPU resource owners must outlive consuming GPU work.</summary>
    /// <param name="icons">Up to4096 exact names mapped to explicit borrowed raster sprites; copied.</param>
    /// <param name="selector">Feature/zoom string expression selecting an icon.</param>
    /// <param name="offset">Local logical-pixel offset.</param>
    /// <param name="anchor">Normalized anchor, default center.</param>
    /// <param name="avoidCollisions">Whether existing symbols block this icon.</param>
    /// <param name="collisionPadding">Logical-pixel collision padding.</param>
    /// <param name="pointScale">Nonnegative static scale.</param>
    /// <param name="pointRotation">Static clockwise degrees.</param>
    /// <param name="ignorePlacement">Whether this icon leaves later placement unblocked.</param>
    /// <param name="screenTranslation">Post-transform logical translation.</param>
    /// <param name="screenTranslationExpression">Optional camera-only translation pair.</param>
    /// <param name="pointRotationExpression">Optional feature/zoom rotation.</param>
    /// <param name="pointScaleExpression">Optional feature/zoom scale.</param>
    /// <param name="opacity">Literal alpha multiplier in [0,1].</param>
    /// <param name="opacityExpression">Optional feature/zoom opacity multiplier.</param>
    /// <returns>Bounded image commands with shared anchors/collision/stop preflight; no texture ownership transfer.</returns>
    public static MapLabelStyle RasterIcons(IReadOnlyDictionary<string, MapPreparedSprite> icons, MapStyleExpression selector, Vector2 offset = default, Vector2? anchor = null, bool avoidCollisions = true, float collisionPadding = 2, float pointScale = 1, float pointRotation = 0, bool ignorePlacement = false, Vector2 screenTranslation = default, MapStyleExpression? screenTranslationExpression = null, MapStyleExpression? pointRotationExpression = null, MapStyleExpression? pointScaleExpression = null, float opacity = 1, MapStyleExpression? opacityExpression = null)
    {
        ArgumentNullException.ThrowIfNull(icons);
        if (icons.Count > 4096)
        {
            throw new ArgumentException("Raster icon catalog capacity exceeded.");
        }

        var layouts = new Dictionary<string, TextLayout2D>(StringComparer.Ordinal);
        var images = new Dictionary<TextGeometry2D, MapPreparedSprite>(ReferenceEqualityComparer.Instance);
        foreach ((string name, MapPreparedSprite sprite) in icons)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(sprite);
            if ((opacity != 1 || opacityExpression is not null) && !sprite.OpacitySamplingSupported)
            {
                throw new NotSupportedException("Raster opacity requires matching min/mag filters without anisotropy.");
            }

            if (name.Length > 513)
            {
                throw new ArgumentException("Raster icon namespace capacity exceeded.");
            }

            var bounds = new Rect2D(0, 0, sprite.Entry.LogicalWidth, sprite.Entry.LogicalHeight);
            var path = new PathBuilder2D();
            path.MoveTo(new(0, 0));
            path.LineTo(new(bounds.Width, 0));
            path.LineTo(new(bounds.Width, bounds.Height));
            path.LineTo(new(0, bounds.Height));
            path.Close();
            var geometry = new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(0, 0, 0, 0)));
            layouts.Add(name, TextLayout2D.FromDrawings(name, bounds, bounds, 1, [geometry]));
            images.Add(geometry, sprite);
        }

        MapLabelStyle style = Icons(layouts, selector, offset, anchor, avoidCollisions, collisionPadding, pointScale: pointScale, pointRotation: pointRotation, ignorePlacement: ignorePlacement, screenTranslation: screenTranslation, screenTranslationExpression: screenTranslationExpression, pointRotationExpression: pointRotationExpression, pointScaleExpression: pointScaleExpression, colorExpression: opacityExpression is null ? null : MapStyleExpression.Parse("\"#ffffff\""), colorOpacity: opacity, opacityExpression: opacityExpression);
        style._rasterSprites = images;
        style._hasFitStretch = images.Values.Any(sprite => sprite.Entry.StretchX.Count > 0 || sprite.Entry.StretchY.Count > 0);
        style._fitContentExpansion = images.Values.Select(sprite => sprite.FitContentExpansion).DefaultIfEmpty(1).Max();
        style._hasFitContent = images.Values.Any(sprite => sprite.Entry.Content != new Rect2D(0, 0, sprite.Entry.Region.Width, sprite.Entry.Region.Height));
        if (images.Values.Any(sprite => sprite.SdfEncoding is not null))
        {
            style = style.WithSdfColor(MapStyleExpression.Parse("\"#000000\""));
        }

        return style;
    }

    /// <summary>Clones a raster style with a feature/camera SDF tint; ordinary color sprites remain untinted.</summary>
    /// <param name="color">Finite unit-range color expression, validated before recording.</param>
    /// <returns>A clone sharing immutable prepared resources and their explicit external lifetime.</returns>
    public MapLabelStyle WithSdfColor(MapStyleExpression color)
    {
        ArgumentNullException.ThrowIfNull(color);
        if (_rasterSprites is null || !_rasterSprites.Values.Any(sprite => sprite.SdfEncoding is not null))
        {
            throw new NotSupportedException("SDF tint requires at least one explicitly prepared field.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.ColorExpression = color;
        return clone;
    }

    /// <summary>Clones a point style with halo paint for selected SDFs; selected color sprites remain single-pass.</summary>
    /// <param name="strokeWidth">Feature/camera logical stroke width: twice the desired outward halo radius.</param>
    /// <param name="color">Feature/camera halo color, multiplied by the shared icon opacity.</param>
    /// <returns>A clone with doubled geometry reservations; actual selected fields enforce their declared padding before recording.</returns>
    public MapLabelStyle WithSdfHalo(MapStyleExpression strokeWidth, MapStyleExpression color)
    {
        ArgumentNullException.ThrowIfNull(strokeWidth);
        ArgumentNullException.ThrowIfNull(color);
        if (_rasterSprites is null || _icons is null || (!_rasterSprites.Values.Any(sprite => sprite.SdfEncoding is not null) && _glyphBindings is null))
        {
            throw new NotSupportedException("SDF halos require an explicitly prepared field in the point catalog.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.HaloWidthExpression = strokeWidth;
        clone.HaloColorExpression = color;
        clone._icons = _icons.ToDictionary(entry => entry.Key, entry => (entry.Value.Layout, Charge(entry.Value.Layout, 1)), StringComparer.Ordinal);
        return clone;
    }

    /// <summary>Clones a prepared SDF halo style with an outward linear fade, not a Gaussian image filter.</summary>
    /// <param name="blur">Feature/camera logical-pixel fade width in[0,512].</param>
    /// <returns>A clone retaining the existing two-pass charges and immutable source data.</returns>
    public MapLabelStyle WithSdfHaloBlur(MapStyleExpression blur)
    {
        ArgumentNullException.ThrowIfNull(blur);
        if (_rasterSprites is null || HaloWidthExpression is null || HaloColorExpression is null || (!_rasterSprites.Values.Any(sprite => sprite.SdfEncoding is not null) && _glyphBindings is null))
        {
            throw new NotSupportedException("SDF blur requires an explicitly prepared SDF halo style.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.SdfHaloBlurExpression = blur;
        return clone;
    }

    /// <summary>Resolves camera-only outward fade width in local coordinates.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Point-scale-compensated fade width.</returns>
    public float ResolveSdfHaloBlur(double zoom) => ResolveSdfHaloBlur(_translationFeature, zoom);

    /// <summary>Resolves a bounded outward fade before recording without coercing types.</summary>
    /// <param name="feature">Immutable feature data.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Point-scale-compensated local fade width, or zero for hidden points.</returns>
    public float ResolveSdfHaloBlur(MapTileFeature feature, double zoom)
    {
        float logical = LogicalSdfBlur(feature, zoom);
        float scale = ResolvePointScale(feature, zoom);
        float local = scale > 0 ? logical / scale : 0;
        return float.IsFinite(local) ? local : throw new InvalidOperationException("SDF blur exceeds finite local coordinates.");
    }

    internal bool TryGetRasterSprite(TextGeometry2D geometry, out MapPreparedSprite? sprite)
    {
        sprite = null;
        return _rasterSprites is not null && _rasterSprites.TryGetValue(geometry, out sprite);
    }

    private void ValidateSdfHalo(TextLayout2D layout, MapTileFeature feature, double zoom)
    {
        if (_rasterSprites is null)
        {
            return;
        }

        float radius = ResolveHaloWidth(feature, zoom) / 2;
        float blur = ResolveSdfHaloBlur(feature, zoom);
        foreach (TextDrawing2D drawing in layout.Drawings)
        {
            if (drawing is TextGeometry2D geometry && _rasterSprites.TryGetValue(geometry, out MapPreparedSprite? sprite) && sprite.SdfEncoding is not null)
            {
                _ = sprite.SdfHaloContour(radius, blur);
            }
        }
    }

    private float LogicalSdfBlur(MapTileFeature feature, double zoom)
    {
        if (SdfHaloBlurExpression is null)
        {
            return 0;
        }

        if (!MapStyleNumber.TryGet(SdfHaloBlurExpression.Evaluate(feature, zoom), out double value) || !double.IsFinite(value) || value < 0 || value > 512)
        {
            throw new InvalidOperationException("SDF halo blur must produce a finite number in[0,512].");
        }

        return (float)value;
    }
}
