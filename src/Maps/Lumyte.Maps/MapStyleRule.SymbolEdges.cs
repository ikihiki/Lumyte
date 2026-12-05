namespace Lumyte.Maps;

/// <summary>Strict camera-only source-edge placement policy snapshots.</summary>
public sealed partial class MapStyleRule
{
    /// <summary>Gets the optional camera-only avoid-source-edge expression.</summary>
    public MapStyleExpression? AvoidSymbolEdgesExpression { get; private set; }

    /// <summary>Copies the source-edge flag and clears any camera expression.</summary>
    /// <param name="avoid">Whether complete padded symbol boxes must remain in source bounds.</param>
    /// <returns>An immutable rule sharing its existing filters.</returns>
    public MapStyleRule WithAvoidSymbolEdges(bool avoid)
    {
        var clone = (MapStyleRule)MemberwiseClone();
        clone.AvoidSymbolEdges = avoid;
        clone.AvoidSymbolEdgesExpression = null;
        return clone;
    }

    /// <summary>Copies a camera boolean controlling source-edge avoidance.</summary>
    /// <param name="expression">Feature-independent strict boolean expression.</param>
    /// <returns>A rule snapshot whose flag is validated before recording.</returns>
    public MapStyleRule WithAvoidSymbolEdges(MapStyleExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (!expression.IsFeatureConstant)
        {
            throw new NotSupportedException("Source-edge avoidance must be camera-only.");
        }

        var clone = (MapStyleRule)MemberwiseClone();
        clone.AvoidSymbolEdgesExpression = expression;
        return clone;
    }

    /// <summary>Resolves source-edge policy without boolean coercion.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>Whether source-edge crossing should reject symbol placement.</returns>
    public bool ResolveAvoidSymbolEdges(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        return AvoidSymbolEdgesExpression is null ? AvoidSymbolEdges : AvoidSymbolEdgesExpression.Evaluate(_visibilityFeature, zoom) is bool value ? value
            : throw new InvalidOperationException("Source-edge avoidance must produce a boolean.");
    }
}
