namespace Lumyte.Maps;

/// <summary>Clones label policy snapshots without mutating prepared geometry or style painter order.</summary>
public sealed partial class MapStyleLayer
{
    internal MapStyleLayer WithLabelPolicies(MapLabelStyle? label, MapLabelStyle? companion)
    {
        var clone = (MapStyleLayer)MemberwiseClone();
        clone.Label = label;
        clone.CompanionLabel = companion;
        return clone;
    }
}
