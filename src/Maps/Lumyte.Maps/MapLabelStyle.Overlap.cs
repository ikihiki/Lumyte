namespace Lumyte.Maps;

/// <summary>Immutable collision policy without resource acquisition or placement history outside Record.</summary>
public sealed partial class MapLabelStyle
{
    /// <summary>Gets the static collision mode, including the legacy avoid-collisions mapping.</summary>
    public MapSymbolOverlap Overlap { get; private set; }

    /// <summary>Gets the optional camera-only mode expression.</summary>
    public MapStyleExpression? OverlapExpression { get; private set; }

    /// <summary>Clones a prepared style with a static collision mode.</summary>
    /// <param name="mode">A defined collision policy.</param>
    /// <returns>An immutable configuration sharing prepared geometry and resources.</returns>
    public MapLabelStyle WithOverlap(MapSymbolOverlap mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.AllowOverlapExpression = null;
        clone.Overlap = mode;
        clone.OverlapExpression = null;
        return clone;
    }

    /// <summary>Clones a style with camera-only never/always/cooperative selection.</summary>
    /// <param name="mode">Bounded feature-independent string expression.</param>
    /// <returns>An immutable configuration; expression result validation precedes canvas writes.</returns>
    public MapLabelStyle WithOverlap(MapStyleExpression mode)
    {
        ArgumentNullException.ThrowIfNull(mode);
        if (!mode.IsFeatureConstant)
        {
            throw new NotSupportedException("Symbol overlap expressions must be camera-only.");
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.AllowOverlapExpression = null;
        clone.OverlapExpression = mode;
        return clone;
    }

    /// <summary>Resolves the policy for one camera state.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>A defined collision policy.</returns>
    public MapSymbolOverlap ResolveOverlap(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        if (AllowOverlapExpression is not null)
        {
            return AllowOverlapExpression.Evaluate(_translationFeature, zoom) is bool allow ? allow ? MapSymbolOverlap.Always : MapSymbolOverlap.Never
                : throw new InvalidOperationException("Allow-overlap must produce a boolean.");
        }

        return OverlapExpression is null ? Overlap : OverlapExpression.Evaluate(_translationFeature, zoom) switch
        {
            "never" => MapSymbolOverlap.Never,
            "always" => MapSymbolOverlap.Always,
            "cooperative" => MapSymbolOverlap.Cooperative,
            _ => throw new InvalidOperationException("Symbol overlap must produce never/always/cooperative."),
        };
    }
}
