namespace Lumyte.Maps;

/// <summary>Prepared source-progress color, independent of ordinary line color and opacity.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets optional immutable color preparation, never sampled per feature/frame.</summary>
    public MapLineGradient? LineGradient { get; private set; }

    private MapStyleExpression? LineGradientOpacity { get; set; }

    /// <summary>Copies a solid line pass with explicit original-source gradient preparation.</summary>
    /// <param name="gradient">Cached pure color line.</param>
    /// <param name="opacity">Optional ordinary feature/camera numeric opacity.</param>
    /// <returns>An immutable pass; missing/invalid source metrics fail preflight before canvas writes.</returns>
    public MapStyleLayer WithLineGradient(MapLineGradient gradient, MapStyleExpression? opacity = null)
    {
        ArgumentNullException.ThrowIfNull(gradient);
        if (Stroke is null || Label is not null || PointRadius is not null || Dash is not null || LineOffset != 0 || LineOffsetExpression is not null || LineGapWidth != 0 || LineGapWidthExpression is not null)
        {
            throw new NotSupportedException("Prepared gradients require solid lines without dash, gap or offset.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.LineGradient = gradient;
        clone.LineGradientOpacity = opacity;
        return clone;
    }

    internal float ResolveLineGradientOpacity(MapTileFeature feature, double zoom)
    {
        double value = LineGradientOpacity is null ? 1 : MapStyleNumber.Require(LineGradientOpacity.Evaluate(feature, zoom));
        return double.IsFinite(value) && value >= 0 && value <= 1 ? (float)value
            : throw new InvalidOperationException("Line gradient opacity must be in [0,1].");
    }
}
