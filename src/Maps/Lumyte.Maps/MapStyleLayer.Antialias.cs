namespace Lumyte.Maps;

/// <summary>Camera-resolved polygon shape coverage independent of image filtering and source ownership clips.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets a value indicating whether static polygon coverage is antialiased; default true.</summary>
    public bool FillAntialias { get; private set; } = true;

    /// <summary>Gets the optional strict camera-only antialias expression.</summary>
    public MapStyleExpression? FillAntialiasExpression { get; private set; }

    /// <summary>Copies a polygon pass with explicit native path shape coverage selection.</summary>
    /// <param name="enabled">False uses physical pixel-center coverage and suppresses the explicit outline.</param>
    /// <returns>A snapshot sharing existing immutable geometry/paint/resources.</returns>
    public MapStyleLayer WithFillAntialias(bool enabled)
    {
        ValidateFillAntialiasTarget();
        var clone = (MapStyleLayer)MemberwiseClone();
        clone.FillAntialias = enabled;
        clone.FillAntialiasExpression = null;
        return clone;
    }

    /// <summary>Copies a polygon pass with strict camera-only shape antialias selection.</summary>
    /// <param name="expression">Bounded feature-independent boolean expression.</param>
    /// <returns>A snapshot with pre-canvas camera validation, no resource acquisition.</returns>
    public MapStyleLayer WithFillAntialias(MapStyleExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ValidateFillAntialiasTarget();
        if (!expression.IsFeatureConstant)
        {
            throw new NotSupportedException("Fill antialias expressions must be camera-only.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.FillAntialiasExpression = expression;
        return clone;
    }

    /// <summary>Resolves finite camera boolean coverage without truthiness coercion.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Whether the path shape integrates subpixel samples.</returns>
    public bool ResolveFillAntialias(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        return FillAntialiasExpression is null ? FillAntialias : FillAntialiasExpression.Evaluate(_translationFeature, zoom) is bool value ? value
            : throw new InvalidOperationException("Fill antialias must produce a boolean.");
    }

    private void ValidateFillAntialiasTarget()
    {
        if (IsBackground || Label is not null || Stroke is not null || PointRadius is not null)
        {
            throw new NotSupportedException("Fill antialias configuration requires a polygon fill pass.");
        }
    }
}
