using System.Numerics;

namespace Lumyte.Maps;

/// <summary>Bounded initial affine fit for paired centered point icons and prepared text.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets the literal affine fitting mode.</summary>
    public MapIconTextFit IconTextFit { get; private set; }

    /// <summary>Gets logical-pixel padding in top/right/bottom/left order.</summary>
    public Vector4 IconTextFitPadding { get; private set; }

    /// <summary>Clones a paired point pass with literal fit and copied value padding.</summary>
    /// <param name="mode">Affine fit mode; no nine-patch or SDF stretching is inferred.</param>
    /// <param name="padding">Finite nonnegative top/right/bottom/left logical padding, each at most512.</param>
    /// <returns>A clone retaining immutable prepared resources and existing optional-member semantics.</returns>
    public MapStyleLayer WithIconTextFit(MapIconTextFit mode, Vector4 padding = default)
    {
        if (!Enum.IsDefined(mode) || !float.IsFinite(padding.X) || !float.IsFinite(padding.Y) ||
            !float.IsFinite(padding.Z) || !float.IsFinite(padding.W) ||
            padding.X < 0 || padding.Y < 0 || padding.Z < 0 || padding.W < 0 ||
            padding.X > 512 || padding.Y > 512 || padding.Z > 512 || padding.W > 512)
        {
            throw new ArgumentOutOfRangeException(nameof(padding));
        }

        if (mode != MapIconTextFit.None &&
            (Label is null || CompanionLabel is null || !Label.SupportsIconFit || !CompanionLabel.SupportsFitText))
        {
            throw new NotSupportedException("Icon fitting requires centered, unrotated point pairs without offsets, retries, SDF, nine-patch or icon halos.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.IconTextFit = mode;
        clone.IconTextFitPadding = padding;
        return clone;
    }
}
