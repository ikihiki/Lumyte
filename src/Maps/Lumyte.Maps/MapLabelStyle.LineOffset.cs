using System.Numerics;

namespace Lumyte.Maps;

/// <summary>Bounded tangent/normal displacement for prepared curved-line labels.</summary>
public sealed partial class MapLabelStyle
{
    /// <summary>Gets the static local along-line and perpendicular offset.</summary>
    public Vector2 LineOffset { get; private set; }

    /// <summary>Gets the optional feature/camera local line-offset pair.</summary>
    public MapStyleExpression? LineOffsetExpression { get; private set; }

    /// <summary>Gets the conversion from expression units to prepared local pixels.</summary>
    public float LineOffsetMultiplier { get; private set; } = 1;

    /// <summary>Clones curved-line layout with a finite local tangent/normal displacement.</summary>
    /// <param name="offset">Along-line X and right-normal Y, each within512 local pixels.</param>
    /// <returns>An immutable snapshot sharing prepared glyphs.</returns>
    public MapLabelStyle WithLineOffset(Vector2 offset)
    {
        if (Placement != MapLabelPlacement.AlongLine || !float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || Math.Abs(offset.X) > 512 || Math.Abs(offset.Y) > 512)
        {
            throw new ArgumentException("Line offsets require curved placement and bounded finite coordinates.", nameof(offset));
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.LineOffset = offset;
        clone.LineOffsetExpression = null;
        clone.LineOffsetMultiplier = 1;
        return clone;
    }

    /// <summary>Clones curved-line layout with bounded feature/camera tangent/normal displacement.</summary>
    /// <param name="expression">Strict numeric pair evaluated before recording.</param>
    /// <param name="multiplier">Positive finite conversion to prepared pixels, such as catalog em size.</param>
    /// <returns>A snapshot retaining source ownership and all candidate limits.</returns>
    public MapLabelStyle WithLineOffset(MapStyleExpression expression, float multiplier = 1)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (Placement != MapLabelPlacement.AlongLine || !float.IsFinite(multiplier) || multiplier <= 0)
        {
            throw new ArgumentException("Line offsets require curved placement and finite positive units.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.LineOffsetExpression = expression;
        clone.LineOffsetMultiplier = multiplier;
        return clone;
    }

    /// <summary>Resolves a camera-only local displacement and validates its scaled capacity.</summary>
    /// <param name="zoom">Finite camera state.</param>
    /// <returns>Local along-line and normal pixels, before display scale.</returns>
    public Vector2 ResolveLineOffset(double zoom) => ResolveLineOffset(_translationFeature, zoom);

    /// <summary>Resolves strict bounded local displacement, including when size0 hides the label.</summary>
    /// <param name="feature">Immutable source attributes.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>A finite pair whose scaled coordinates fit native transforms.</returns>
    public Vector2 ResolveLineOffset(MapTileFeature feature, double zoom)
    {
        Vector2 result = LineOffset;
        if (LineOffsetExpression is not null)
        {
            if (LineOffsetExpression.Evaluate(feature, zoom) is not IReadOnlyList<object?> pair || pair.Count != 2 || !MapStyleNumber.TryGet(pair[0], out double x) || !MapStyleNumber.TryGet(pair[1], out double y) ||
                !double.IsFinite(x) || !double.IsFinite(y) || Math.Abs(x * LineOffsetMultiplier) > 512 || Math.Abs(y * LineOffsetMultiplier) > 512)
            {
                throw new InvalidOperationException("Line offset must produce two finite numbers within512 local pixels.");
            }

            result = new((float)(x * LineOffsetMultiplier), (float)(y * LineOffsetMultiplier));
        }

        float scale = ResolvePointScale(feature, zoom);
        if (!float.IsFinite(result.X * scale) || !float.IsFinite(result.Y * scale))
        {
            throw new InvalidOperationException("Scaled line offset exceeds finite transform capacity.");
        }

        return result;
    }
}
