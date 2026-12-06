namespace Lumyte.Maps;

/// <summary>Immutable camera-only symbol painter ordering without placement history.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets the literal painter policy; hand-written layers preserve source ordering by default.</summary>
    public MapSymbolZOrder SymbolZOrder { get; private set; } = MapSymbolZOrder.Source;

    /// <summary>Gets the optional camera-only auto/viewport-y/source expression.</summary>
    public MapStyleExpression? SymbolZOrderExpression { get; private set; }

    /// <summary>Copies a symbol layer with a literal painter policy, clearing its expression.</summary>
    /// <param name="mode">Defined ordering policy.</param>
    /// <returns>An immutable layer sharing prepared resources.</returns>
    public MapStyleLayer WithSymbolZOrder(MapSymbolZOrder mode)
    {
        if (Label is null || !Enum.IsDefined(mode))
        {
            throw new ArgumentException("Symbol ordering requires a symbol layer and a defined policy.", nameof(mode));
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.SymbolZOrder = mode;
        clone.SymbolZOrderExpression = null;
        return clone;
    }

    /// <summary>Copies a symbol layer with a strict feature-independent ordering expression.</summary>
    /// <param name="mode">Camera-only auto/viewport-y/source result.</param>
    /// <returns>An immutable layer validated before recording.</returns>
    public MapStyleLayer WithSymbolZOrder(MapStyleExpression mode)
    {
        ArgumentNullException.ThrowIfNull(mode);
        if (Label is null || !mode.IsFeatureConstant)
        {
            throw new NotSupportedException("Symbol ordering expressions require a symbol layer and camera-only dependencies.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.SymbolZOrderExpression = mode;
        return clone;
    }

    /// <summary>Resolves the strict enum at one camera state.</summary>
    /// <param name="zoom">Finite camera zoom.</param>
    /// <returns>The configured policy, not an implicit collision priority.</returns>
    public MapSymbolZOrder ResolveSymbolZOrder(double zoom)
    {
        if (!double.IsFinite(zoom))
        {
            throw new ArgumentOutOfRangeException(nameof(zoom));
        }

        return SymbolZOrderExpression is null ? SymbolZOrder : SymbolZOrderExpression.Evaluate(_translationFeature, zoom) switch
        {
            "auto" => MapSymbolZOrder.Auto,
            "viewport-y" => MapSymbolZOrder.ViewportY,
            "source" => MapSymbolZOrder.Source,
            _ => throw new InvalidOperationException("Symbol ordering must produce auto/viewport-y/source."),
        };
    }

    internal bool UsesViewportY(double zoom)
    {
        MapSymbolZOrder mode = ResolveSymbolZOrder(zoom);
        if (Label is null || mode == MapSymbolZOrder.Source || (mode == MapSymbolZOrder.Auto && Rule?.SortKeyExpression is not null))
        {
            return false;
        }

        bool CanOverlap(MapLabelStyle style) => style.ResolveOverlap(zoom) != MapSymbolOverlap.Never || style.ResolveIgnorePlacement(zoom);
        return CanOverlap(Label) || (CompanionLabel is not null && CanOverlap(CompanionLabel));
    }
}
