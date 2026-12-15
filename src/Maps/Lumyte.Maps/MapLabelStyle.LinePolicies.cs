namespace Lumyte.Maps;

/// <summary>Camera-resolved line layout controls sharing immutable prepared geometry.</summary>
public sealed partial class MapLabelStyle
{
    /// <summary>Gets the optional camera-only repeat spacing expression.</summary>
    public MapStyleExpression? RepeatDistanceExpression { get; private set; }

    /// <summary>Gets the optional camera-only upright selection expression.</summary>
    public MapStyleExpression? KeepUprightExpression { get; private set; }

    /// <summary>Gets the optional camera-only bend limit expression.</summary>
    public MapStyleExpression? MaxAngleExpression { get; private set; }

    /// <summary>Clones a line style with camera-only logical-pixel repeat spacing.</summary>
    /// <param name="spacing">Finite numeric expression producing at least one pixel.</param>
    /// <returns>A snapshot whose spacing is validated before candidate reservation.</returns>
    public MapLabelStyle WithRepeatDistance(MapStyleExpression spacing)
    {
        ValidateLinePolicy(spacing);
        var clone = (MapLabelStyle)MemberwiseClone();
        clone.RepeatDistanceExpression = spacing;
        return clone;
    }

    /// <summary>Clones a line style with camera-only direction normalization.</summary>
    /// <param name="upright">Strict boolean camera expression.</param>
    /// <returns>A snapshot sharing prepared geometry without placement history.</returns>
    public MapLabelStyle WithKeepUpright(MapStyleExpression upright)
    {
        ValidateLinePolicy(upright);
        var clone = (MapLabelStyle)MemberwiseClone();
        clone.KeepUprightExpression = upright;
        return clone;
    }

    /// <summary>Clones a line style with a camera-only inter-outline bend limit.</summary>
    /// <param name="angle">Finite numeric degrees in[0,180].</param>
    /// <returns>A snapshot retaining all resource and candidate limits.</returns>
    public MapLabelStyle WithMaxAngle(MapStyleExpression angle)
    {
        ValidateLinePolicy(angle);
        var clone = (MapLabelStyle)MemberwiseClone();
        clone.MaxAngleExpression = angle;
        return clone;
    }

    /// <summary>Resolves line repeat spacing before both reservation and placement.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Logical-pixel spacing, or static zero for centered placement.</returns>
    public float ResolveRepeatDistance(double zoom) => ResolveLineNumber(RepeatDistanceExpression, RepeatDistance, zoom, 1, float.MaxValue);

    /// <summary>Resolves the maximum permitted inter-outline bend.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Degrees in[0,180].</returns>
    public float ResolveMaxAngle(double zoom) => ResolveLineNumber(MaxAngleExpression, MaxAngle, zoom, 0, 180);

    /// <summary>Resolves direction normalization without boolean coercion.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Whether reversed lines should retain upright text.</returns>
    public bool ResolveKeepUpright(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        return KeepUprightExpression is null ? KeepUpright : KeepUprightExpression.Evaluate(_translationFeature, zoom) is bool value ? value
            : throw new InvalidOperationException("Line upright selection must produce a boolean.");
    }

    private static float ResolveLineNumber(MapStyleExpression? expression, float fallback, double zoom, double minimum, double maximum)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (expression is null)
        {
            return fallback;
        }

        return MapStyleNumber.TryGet(expression.Evaluate(_translationFeature, zoom), out double value) && double.IsFinite(value) && value >= minimum && value <= maximum
            ? (float)value : throw new InvalidOperationException("Line layout expression exceeds its finite numeric range.");
    }

    private void ValidateLinePolicy(MapStyleExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (Placement is not MapLabelPlacement.AlongLine and not MapLabelPlacement.LineCenter || !expression.IsFeatureConstant)
        {
            throw new NotSupportedException("Line layout policies require line placement and camera-only expressions.");
        }
    }
}
