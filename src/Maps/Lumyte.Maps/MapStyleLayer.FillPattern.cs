using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Prepared image patterns clipped by polygon winding without a separate raster map engine.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets a value indicating whether polygon fills select a prepared repeated image.</summary>
    public bool HasFillPattern => FillSprites is not null;

    private IReadOnlyDictionary<string, MapPreparedSprite>? FillSprites { get; init; }

    private MapStyleExpression? FillPatternExpression { get; init; }

    private MapStyleExpression? FillOpacityExpression { get; init; }

    /// <summary>Creates a polygon pass with feature/camera image selection and independent opacity.</summary>
    /// <param name="sourceLayer">Named polygon source layer.</param>
    /// <param name="sprites">Copied bounded catalog; borrowed views require live owners through GPU completion.</param>
    /// <param name="selector">Image name expression; absent names omit the fill.</param>
    /// <param name="rule">Optional geometry/filter/zoom selection.</param>
    /// <param name="opacity">Optional finite numeric opacity expression in [0,1].</param>
    /// <param name="translation">Geometry and pattern translation in logical pixels.</param>
    /// <param name="translationExpression">Optional camera-only translation.</param>
    /// <returns>An immutable repeated polygon fill. Pattern outlines, crossfades and SDF are unsupported.</returns>
    public static MapStyleLayer FillPatternPass(
        string sourceLayer,
        IReadOnlyDictionary<string, MapPreparedSprite> sprites,
        MapStyleExpression selector,
        MapStyleRule? rule = null,
        MapStyleExpression? opacity = null,
        Vector2 translation = default,
        MapStyleExpression? translationExpression = null)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(selector);
        return new(sourceLayer, new(1, 1, 1, 1), rule: rule, translation: translation, translationExpression: translationExpression)
        {
            FillSprites = CopySprites(sprites),
            FillPatternExpression = selector,
            FillOpacityExpression = opacity,
        };
    }

    /// <summary>Resolves feature paint before recording; no matching image means no fill.</summary>
    /// <param name="feature">Immutable source feature.</param>
    /// <param name="camera">Finite normalized rotation-free camera.</param>
    /// <param name="viewport">Finite logical viewport.</param>
    /// <returns>A world-aligned repeated image paint, or null for an absent image.</returns>
    public PaintGraph2D? ResolveFillPattern(MapTileFeature feature, MapCamera camera, Vector2 viewport)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (!double.IsFinite(camera.Longitude) || !double.IsFinite(camera.Latitude) ||
            !double.IsFinite(camera.Zoom) || camera.Zoom is < 0 or > 22 ||
            !float.IsFinite(viewport.X) || !float.IsFinite(viewport.Y) || viewport.X < 0 || viewport.Y < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(camera));
        }

        if (!HasFillPattern)
        {
            return null;
        }

        if (FillPatternExpression!.Evaluate(feature, Math.Floor(camera.Zoom)) is not string name)
        {
            throw new InvalidOperationException("Fill pattern must produce an image name.");
        }

        double opacity = FillOpacityExpression is null ? 1
            : MapStyleNumber.TryGet(FillOpacityExpression.Evaluate(feature, camera.Zoom), out double value) ? value
            : throw new InvalidOperationException("Fill pattern opacity must produce a number.");
        if (!double.IsFinite(opacity) || opacity is < 0 or > 1)
        {
            throw new InvalidOperationException("Fill pattern opacity must be in [0,1].");
        }

        Vector2 translation = ResolveTranslation(camera.Zoom);
        return FillSprites!.TryGetValue(name, out MapPreparedSprite? sprite)
            ? RepeatedPattern(sprite, camera, viewport, (float)opacity, translation) : null;
    }
}
