namespace Lumyte.Maps;

/// <summary>Camera-only legacy symbol flags sharing strict collision-policy preflight.</summary>
public sealed partial class MapLabelStyle
{
    /// <summary>Gets the optional legacy allow-overlap boolean expression.</summary>
    public MapStyleExpression? AllowOverlapExpression { get; private set; }

    /// <summary>Gets the optional ignore-placement boolean expression.</summary>
    public MapStyleExpression? IgnorePlacementExpression { get; private set; }

    /// <summary>Copies a legacy allow-overlap flag into the equivalent explicit collision mode.</summary>
    /// <param name="allow">Whether this symbol ignores previous collision boxes.</param>
    /// <returns>An immutable policy clone.</returns>
    public MapLabelStyle WithAllowOverlap(bool allow) => WithOverlap(allow ? MapSymbolOverlap.Always : MapSymbolOverlap.Never);

    /// <summary>Copies a camera-only legacy boolean policy; strings and numbers are not coerced.</summary>
    /// <param name="allow">Bounded feature-independent boolean expression.</param>
    /// <returns>A prepared style sharing the original resource snapshots.</returns>
    public MapLabelStyle WithAllowOverlap(MapStyleExpression allow)
    {
        ArgumentNullException.ThrowIfNull(allow);
        if (!allow.IsFeatureConstant)
        {
            throw new NotSupportedException("Allow-overlap expressions must be camera-only.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.Overlap = MapSymbolOverlap.Never;
        clone.OverlapExpression = null;
        clone.AllowOverlapExpression = allow;
        return clone;
    }

    /// <summary>Copies a static ignore-placement flag without changing visibility of this symbol.</summary>
    /// <param name="ignore">Whether subsequent symbols disregard this symbol's box.</param>
    /// <returns>An immutable policy clone with any ignore expression reset.</returns>
    public MapLabelStyle WithIgnorePlacement(bool ignore)
    {
        var clone = (MapLabelStyle)MemberwiseClone();
        clone.IgnorePlacement = ignore;
        clone.IgnorePlacementExpression = null;
        return clone;
    }

    /// <summary>Copies a camera-only ignore-placement expression.</summary>
    /// <param name="ignore">Bounded feature-independent boolean expression.</param>
    /// <returns>An immutable prepared configuration.</returns>
    public MapLabelStyle WithIgnorePlacement(MapStyleExpression ignore)
    {
        ArgumentNullException.ThrowIfNull(ignore);
        if (!ignore.IsFeatureConstant)
        {
            throw new NotSupportedException("Ignore-placement expressions must be camera-only.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.IgnorePlacementExpression = ignore;
        return clone;
    }

    /// <summary>Resolves whether the accepted box is ignored by later symbols.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>A strict boolean placement flag.</returns>
    public bool ResolveIgnorePlacement(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        return IgnorePlacementExpression is null ? IgnorePlacement
            : IgnorePlacementExpression.Evaluate(_translationFeature, zoom) is bool ignore ? ignore
            : throw new InvalidOperationException("Ignore-placement must produce a boolean.");
    }
}
