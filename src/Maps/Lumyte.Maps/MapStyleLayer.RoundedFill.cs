namespace Lumyte.Maps;

/// <summary>Bounded ground-meter polygon corner trimming in the flat Mercator renderer.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets the static ground-meter trim distance, default zero.</summary>
    public double FillRoundedCornerDistance { get; private set; }

    /// <summary>Gets the optional camera-only ground-meter distance expression.</summary>
    public MapStyleExpression? FillRoundedCornerExpression { get; private set; }

    /// <summary>Copies a fill with quadratic rounded corners, trimmed along adjacent edges.</summary>
    /// <param name="meters">Ground meters in [0,40075017]; each corner clamps to half adjacent edge lengths.</param>
    /// <returns>An immutable fill snapshot; not an exact circular fillet.</returns>
    public MapStyleLayer WithFillRoundedCornerDistance(double meters)
    {
        ValidateFillAntialiasTarget();
        if (!double.IsFinite(meters) || meters < 0 || meters > 40075017)
        {
            throw new ArgumentOutOfRangeException(nameof(meters));
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.FillRoundedCornerDistance = meters;
        clone.FillRoundedCornerExpression = null;
        return clone;
    }

    /// <summary>Copies a fill with a strict camera-only meter-distance expression.</summary>
    /// <param name="expression">Feature-independent numeric expression.</param>
    /// <returns>A snapshot validated before canvas mutation.</returns>
    public MapStyleLayer WithFillRoundedCornerDistance(MapStyleExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ValidateFillAntialiasTarget();
        if (!expression.IsFeatureConstant)
        {
            throw new NotSupportedException("Rounded fill distance requires a camera-only expression.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.FillRoundedCornerExpression = expression;
        return clone;
    }

    /// <summary>Resolves a finite bounded ground-meter corner distance.</summary>
    /// <param name="zoom">Camera zoom.</param>
    /// <returns>Nonnegative ground meters.</returns>
    public double ResolveFillRoundedCornerDistance(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        double result = FillRoundedCornerExpression is null ? FillRoundedCornerDistance
            : MapStyleNumber.TryGet(FillRoundedCornerExpression.Evaluate(_translationFeature, zoom), out double value) ? value : double.NaN;
        return double.IsFinite(result) && result >= 0 && result <= 40075017 ? result
            : throw new InvalidOperationException("Rounded fill distance must produce ground meters in [0,40075017].");
    }
}
