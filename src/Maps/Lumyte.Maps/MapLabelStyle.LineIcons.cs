namespace Lumyte.Maps;

/// <summary>Rigid prepared line symbols retaining point anchor, offset, paint and resource snapshots.</summary>
public sealed partial class MapLabelStyle
{
    private bool _iconOrientation;

    /// <summary>Gets a value indicating whether a line candidate is one rigid icon, not independently placed glyphs.</summary>
    public bool IsRigidLineSymbol { get; private set; }

    /// <summary>Copies a prepared point icon style into rigid line-center or repeated-line placement.</summary>
    /// <param name="repeatDistance">Logical-pixel spacing, zero selects one centered candidate.</param>
    /// <param name="keepUpright">Normalize map-aligned line direction before additional icon rotation.</param>
    /// <returns>An immutable snapshot sharing exact vector/raster/SDF bindings and original local anchors.</returns>
    public MapLabelStyle WithRigidLinePlacement(float repeatDistance = 0, bool keepUpright = false)
    {
        if (Placement != MapLabelPlacement.Point || VariableAnchors.Count != 0 || !float.IsFinite(repeatDistance) || repeatDistance < 0)
        {
            throw new ArgumentException("Rigid line icons require fixed point anchors and finite nonnegative spacing.", nameof(repeatDistance));
        }

        var clone = (MapLabelStyle)MemberwiseClone();
        clone.Placement = MapLabelPlacement.AlongLine;
        clone.RepeatDistance = repeatDistance;
        clone.KeepUpright = keepUpright;
        clone.IsRigidLineSymbol = true;
        clone._iconOrientation = true;
        return clone;
    }

    internal MapLabelStyle AsIconOrientation()
    {
        var clone = (MapLabelStyle)MemberwiseClone();
        clone._iconOrientation = true;
        return clone;
    }
}
