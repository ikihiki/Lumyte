using System.Numerics;

namespace Lumyte.Maps;

/// <summary>Bounded directional symbol collision padding independent of glyph scale and rotation.</summary>
public sealed partial class MapLabelStyle
{
    private Vector4? _collisionInsets;

    /// <summary>Gets the optional scalar or one-to-four component padding expression.</summary>
    public MapStyleExpression? CollisionPaddingExpression { get; private set; }

    /// <summary>Copies screen-axis collision insets without changing prepared ink or fitting dimensions.</summary>
    /// <param name="padding">Top/right/bottom/left logical pixels, each finite and in[0,512].</param>
    /// <returns>A snapshot with any padding expression reset.</returns>
    public MapLabelStyle WithCollisionPadding(Vector4 padding)
    {
        if (!ValidPadding(padding.X) || !ValidPadding(padding.Y) || !ValidPadding(padding.Z) || !ValidPadding(padding.W))
        {
            throw new ArgumentOutOfRangeException(nameof(padding));
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone._collisionInsets = padding;
        clone.CollisionPaddingExpression = null;
        return clone;
    }

    /// <summary>Copies scalar or CSS-order padding evaluation against camera and optional feature attributes.</summary>
    /// <param name="expression">Numeric scalar or one-to-four numeric components in[0,512].</param>
    /// <returns>A snapshot retaining candidate limits and conservative visibility planning.</returns>
    public MapLabelStyle WithCollisionPadding(MapStyleExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var clone = (MapLabelStyle)MemberwiseClone();
        clone.CollisionPaddingExpression = expression;
        return clone;
    }

    /// <summary>Resolves padding without feature attributes for camera preflight.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Screen-axis top/right/bottom/left logical pixels.</returns>
    public Vector4 ResolveCollisionPadding(double zoom) => ResolveCollisionPadding(_translationFeature, zoom);

    /// <summary>Resolves independent symbol box insets without scaling or rotating them with ink.</summary>
    /// <param name="feature">Current source feature.</param>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Top/right/bottom/left; scalar and short lists expand using CSS order.</returns>
    public Vector4 ResolveCollisionPadding(MapTileFeature feature, double zoom)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (CollisionPaddingExpression is null)
        {
            return _collisionInsets ?? new Vector4(CollisionPadding);
        }

        object? result = CollisionPaddingExpression.Evaluate(feature, zoom);
        if (MapStyleNumber.TryGet(result, out double scalar) && ValidPadding(scalar))
        {
            return new((float)scalar);
        }

        if (result is not IReadOnlyList<object?> values || values.Count is < 1 or > 4)
        {
            throw new InvalidOperationException("Symbol padding must produce a number or one to four numbers in[0,512].");
        }

        Span<float> components = stackalloc float[4];
        for (int index = 0; index < values.Count; index++)
        {
            if (!MapStyleNumber.TryGet(values[index], out double value) || !ValidPadding(value))
            {
                throw new InvalidOperationException("Symbol padding components must be finite numbers in[0,512].");
            }

            components[index] = (float)value;
        }

        return new(components[0], values.Count > 1 ? components[1] : components[0], values.Count > 2 ? components[2] : components[0], values.Count > 3 ? components[3] : values.Count > 1 ? components[1] : components[0]);
    }

    private static bool ValidPadding(double value) => double.IsFinite(value) && value >= 0 && value <= 512;

    private double CollisionPaddingMargin(double zoom)
    {
        if (CollisionPaddingExpression is { IsFeatureConstant: false })
        {
            return 512;
        }

        if (CollisionPaddingExpression is null && _collisionInsets is null)
        {
            return 0;
        }

        Vector4 padding = ResolveCollisionPadding(zoom);
        return Math.Max(Math.Max(padding.X, padding.Y), Math.Max(padding.Z, padding.W));
    }
}
