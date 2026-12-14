using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Chooses the generic signed-distance boundary used by a prepared image.</summary>
public enum DistanceFieldBoundary2D
{
    /// <summary>Reconstructs sharp filled corners from RGB.</summary>
    MultiChannel,

    /// <summary>Uses true distance for rounded outsets.</summary>
    TrueDistance,
}

/// <summary>Controls a prepared distance-field mask without any font information.</summary>
public sealed record DistanceFieldDrawOptions2D
{
    /// <summary>Gets the signed-distance boundary.</summary>
    public DistanceFieldBoundary2D Boundary { get; init; }

    /// <summary>Gets the finite outward offset in source texels.</summary>
    public float OutsetTexels { get; init; }

    /// <summary>Gets an optional borrowed linear sampler enabling the prepared-image path.</summary>
    public IGraphicsSampler? Sampler { get; init; }

    /// <summary>Gets a value indicating whether the sampled region and padding remain immutable through consumer retirement.</summary>
    public bool ImmutableContent { get; init; }
}
