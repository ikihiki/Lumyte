namespace Lumyte.Maps;

/// <summary>Whole-pass opacity is independent of per-feature paint alpha and requires true group compositing.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets the optional feature-constant layer-opacity expression, defaulting to one.</summary>
    public MapStyleExpression? LayerOpacityExpression { get; private set; }

    /// <summary>Copies a fill/line pass with a bounded literal/camera whole-layer opacity policy.</summary>
    /// <param name="expression">Feature-constant finite scalar policy; evaluated before canvas writes.</param>
    /// <returns>An immutable layer. No opacity is multiplied into individual features.</returns>
    public MapStyleLayer WithLayerOpacity(MapStyleExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (!expression.IsFeatureConstant || IsBackground || Label is not null || PointRadius is not null || CompanionLabel is not null)
        {
            throw new NotSupportedException("Layer opacity requires a fill/line pass and feature-constant expression.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.LayerOpacityExpression = expression;
        return clone;
    }

    /// <summary>Resolves and validates whole-layer opacity, without feature data or backend allocations.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Finite opacity in [0,1].</returns>
    public float ResolveLayerOpacity(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        double value = LayerOpacityExpression is null ? 1 : MapStyleNumber.Require(LayerOpacityExpression.Evaluate(_translationFeature, zoom));
        return double.IsFinite(value) && value is >= 0 and <= 1 ? (float)value
            : throw new InvalidOperationException("Whole-layer opacity must be finite in [0,1].");
    }
}
